using System.Data.Common;
using System.Threading.Channels;
using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool._internal.Connections;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Instances;

///<summary>A SQL instance the service lends databases on: it takes the instance's lock, and lends, takes back, empties and drops the pool's<br/>
/// databases there for as long as it holds it. When it loses the lock with the ownership connection, it lends nothing until it has taken<br/>
/// the lock again, and the requests waiting meanwhile wait for that. Each time it takes the lock, it knows nothing of the reservations made<br/>
/// before: it resets each database of the pool it finds, and lends it again once empty.</summary>
///<remarks>Everything it does with what it keeps of the pools and databases, it does one piece of work at a time, on one task: what the<br/>
/// pools ask, the outcome of each creation, check, reset and drop, the end of a request's limited wait, a tick each second, and each<br/>
/// snapshot of the instance. Creating, checking, emptying and dropping databases runs on tasks<br/>
/// of its own, beside it, so that no pool waits for a reset to reserve a database that is ready.</remarks>
sealed partial class OwnedSqlInstance : IAsyncDisposable
{
   ///<summary>How many retired databases the service drops at once. Nothing waits for a drop, and a drop can cost every test on the server:<br/>
   /// PostgreSQL's <c>DROP DATABASE</c> waits for a checkpoint of the whole cluster, which took a minute in a full test run.</summary>
   const int MostDropsAtOnce = 2;
   static readonly TimeSpan BetweenTicks = TimeSpan.FromSeconds(1);
   static readonly TimeSpan BetweenAttemptsToTakeTheLock = TimeSpan.FromSeconds(2);

   ///<summary>How long a service that starts tries to take the lock of an instance that another service holds, before it refuses to start: a<br/>
   /// service killed a moment ago holds it until its server has noticed that its connection ended.</summary>
   static readonly TimeSpan PatienceWithAnotherOwnerAtTheStart = TimeSpan.FromSeconds(10);

   ///<summary>The longest a pool's return waits for the pools that joined its databases to end: five seconds, long after the service has learned<br/>
   /// of the end of a process that ended before the return was made, but on a machine, or across a network, that stalls.</summary>
   static readonly TimeSpan LongestPatienceWithThePoolsThatJoined = TimeSpan.FromSeconds(5);

   readonly ServedSqlInstance _instance;
   readonly string _poolName;
   readonly int _maximumNumberOfDatabases;

   ///<summary>How long a request waits for the service to own the instance, and a reservation for a database to be ready, before the service<br/>
   /// refuses it: <see cref="DbPoolServiceConfiguration.HowLongAPoolWaits"/>.</summary>
   readonly TimeSpan _patienceOfARequest;

   ///<summary>How long a reservation waits for a database its process keeps connections to:<br/>
   /// <see cref="DbPoolServiceConfiguration.HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>.</summary>
   readonly TimeSpan _patienceForADatabaseItsProcessKeeps;

   ///<summary>How long a pool's return waits for the pools that joined its databases to end, before the service refuses it:<br/>
   /// <see cref="LongestPatienceWithThePoolsThatJoined"/>, or half of <see cref="_patienceOfARequest"/> where that is shorter, so that the return<br/>
   /// is still answered, and the databases it returns checked, in time.</summary>
   readonly TimeSpan _patienceWithThePoolsThatJoined;
   readonly Channel<Work> _work = Channel.CreateUnbounded<Work>(new UnboundedChannelOptions { SingleReader = true });
   readonly CancellationTokenSource _stopping = new();
   readonly Task _doingTheWork;
   readonly Task _ticking;
   readonly List<Task> _backgroundWork = [];
   readonly DateTime _createdAt = DateTime.UtcNow;
   readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);

   ///<summary>How the instance's commits wait for the disk, as the work last read it, which the service routes the pools' requests by.</summary>
   readonly IThreadShared<ServerCommitDurabilityAsLastRead> _commitDurability = IThreadShared.New(new ServerCommitDurabilityAsLastRead());

   //What follows is read and changed by the task that does the work alone.
   Ownership? _ownership;
   int _lastEpoch;
   DateTime _nextAttemptToTakeTheLock = DateTime.MinValue;
   string _whyNotOwned = "it hasn't tried to take the lock yet";
   readonly List<Request> _waiting = [];
   readonly FirstReturns _firstReturns = new();

   ///<summary>The preparations under way of the current ownership, in the order they were started.</summary>
   readonly List<DatabasePreparation> _preparationsUnderWay = [];
   readonly HashSet<long> _dropsUnderWay = [];
   readonly LendingTally _lendingTally = new();

   internal OwnedSqlInstance(ServedSqlInstance instance, DbPoolServiceConfiguration configuration)
   {
      _instance = instance;
      _poolName = configuration.PoolName;
      _maximumNumberOfDatabases = configuration.MaximumNumberOfDatabases;
      _patienceOfARequest = configuration.HowLongAPoolWaits;
      _patienceForADatabaseItsProcessKeeps = configuration.HowLongAReservationWaitsForADatabaseItsProcessKeeps;
      _patienceWithThePoolsThatJoined = TimeSpan.FromTicks(Math.Min(LongestPatienceWithThePoolsThatJoined.Ticks, _patienceOfARequest.Ticks / 2));
      _work.Writer.TryWrite(Tick.Instance);
      _doingTheWork = Task.Run(DoTheWorkUntilStoppedAsync);
      _ticking = Task.Run(TickUntilStoppedAsync);
   }

   internal SqlEngine Engine => _instance.Engine;

   ///<summary>The instance as the service's log names it: see <see cref="ServedSqlInstance.Description"/>.</summary>
   internal string Description => _instance.Description;

   ///<summary>How the instance's commits wait for the disk, as the service last read it from the server, as it took the instance's lock and<br/>
   /// each second since: null until the service has first owned the instance.</summary>
   internal ServerCommitDurability? ServerCommitDurability => _commitDurability.Locked(it => it.Value);

   ///<summary>Whether the databases of a pool that asks for <paramref name="durability"/> commit so here, as the service last read the server:<br/>
   /// see <see cref="ServerCommitDurability.Honors"/>. Not before the service has first owned the instance, unless the pool asks for<br/>
   /// <see cref="CommitDurability.Fastest"/>, which every instance honors.</summary>
   internal bool Honors(CommitDurability durability) => durability == CommitDurability.Fastest || (ServerCommitDurability?.Honors(durability) ?? false);

   ///<summary>Whether the databases of a pool that asks for <see cref="CommitDurability.Fastest"/> commit <see cref="CommitDurability.Delayed"/><br/>
   /// here, as the service last read the server: not before the service has first owned the instance.</summary>
   internal bool LendsTheFastestDelayed => ServerCommitDurability?.GivenTo(CommitDurability.Fastest) == CommitDurability.Delayed;

   ///<summary>The instance and how its commits wait for the disk, for a refusal to name.</summary>
   internal string DescribedWithItsCommitDurability() =>
      ServerCommitDurability is {} durability ? $"{Description} {durability}" : $"{Description} hasn't been owned by the service since it started, which reads how its commits wait as it owns it";

   ///<summary>The name of the lock on the instance that makes one service the owner of the pool's databases there.</summary>
   string LockName => LockNameOf(_poolName);

   ///<summary>The name of the lock on an instance that makes one service the owner of the databases of the pool <paramref name="poolName"/> there.</summary>
   internal static string LockNameOf(string poolName) => $"Compze.DbPool:{poolName}";

   ///<summary>Completes once the service owns the instance, or once it has failed to reach it, as when its server hasn't started yet: then it<br/>
   /// goes on trying in the background. Fails with <see cref="AnotherServiceOwnsTheInstanceException"/> when another service holds the<br/>
   /// instance's lock throughout <see cref="PatienceWithAnotherOwnerAtTheStart"/>.</summary>
   internal Task Started => _started.Task;

   ///<summary>Opens the pool described by <paramref name="request"/>, held open by the connection it came over.</summary>
   internal Task<PoolOpened> OpenPoolAsync(OpenPool request, ConnectionOfARequest heldOpenBy) =>
      AskAsync(new OpenPoolRequest(new Pool(request, heldOpenBy), DeadlineOfARequest()));

   ///<summary>Reserves a database for the pool <paramref name="poolId"/>, whose databases commit with <paramref name="durability"/>, under<br/>
   /// <paramref name="reservationName"/>, set up with <paramref name="schema"/>: one of <paramref name="databasesItsProcessKeepsConnectionsTo"/> first.</summary>
   internal Task<DatabaseReserved> ReserveAsync(Guid poolId, CommitDurability durability, string reservationName, Schema schema, IReadOnlySet<string> databasesItsProcessKeepsConnectionsTo) =>
      AskAsync(new ReserveRequest(poolId, durability, _instance.GetRequiredDatabaseDurability(durability), reservationName, schema, databasesItsProcessKeepsConnectionsTo, DeadlineOfARequest()));

   ///<summary>Has the pool <paramref name="poolId"/> join the database the pool <paramref name="sharingPoolId"/> holds for <paramref name="reservationName"/>.</summary>
   internal Task<DatabaseReserved> JoinAsync(Guid poolId, Guid sharingPoolId, string reservationName) => AskAsync(new JoinRequest(poolId, sharingPoolId, reservationName, DeadlineOfARequest()));

   internal Task<PoolReturned> ReturnAsync(Guid poolId) => AskAsync(new ReturnRequest(poolId, DeadlineOfARequest()));

   DateTime DeadlineOfARequest() => DateTime.UtcNow + _patienceOfARequest;

   Task<TAnswer> AskAsync<TAnswer>(Request<TAnswer> request) where TAnswer : AnswerOfTheDbPoolService
   {
      if(!_work.Writer.TryWrite(request)) request.Refuse("The DbPool service is stopping.");
      return request.Answer;
   }

   ///<summary>A snapshot of the instance, taken between two pieces of its work: see <see cref="TakingASnapshot"/>. Fails once the service is<br/>
   /// stopping.</summary>
   internal Task<SqlInstanceSnapshot> SnapshotAsync()
   {
      var taking = new TakingASnapshot();
      if(!_work.Writer.TryWrite(taking)) taking.Abandon("The DbPool service is stopping.");
      return taking.Snapshot;
   }

   SqlInstanceSnapshot Snapshot() => new()
   {
      Engine = _instance.Engine,
      Server = _instance.Description,
      Address = _instance.Address,
      ServerCommitDurability = ServerCommitDurability,
      WhyNotOwned = _ownership is null ? _whyNotOwned : null,
      Databases = _ownership?.SnapshotOfTheDatabases() ?? [],
      Pools = _ownership?.SnapshotOfThePools() ?? [],
      RequestsWaiting = _waiting.Count,
      LastMinute = _lendingTally.LastMinute
   };

   async Task DoTheWorkUntilStoppedAsync()
   {
      try
      {
         while(await _work.Reader.WaitToReadAsync(_stopping.Token).caf())
            while(_work.Reader.TryRead(out var work))
               await DoGuardedAsync(work).caf();
      }
      catch(OperationCanceledException) when(_stopping.IsCancellationRequested) //How the loop is told that the service stops.
      {
      }
      catch(DbException) when(_stopping.IsCancellationRequested) //How SqlClient tells it, when the stop cancels a statement of the work under way: "Operation cancelled by user."
      {
      }
      finally
      {
         _waiting.ForEach(request => request.Refuse("The DbPool service stopped."));
         while(_work.Reader.TryRead(out var unread)) unread.Abandon("The DbPool service stopped.");
         _started.TrySetCanceled();
      }
   }

   async Task DoGuardedAsync(Work work)
   {
      try
      {
         await DoAsync(work).caf();
      }
#pragma warning disable CA1031 // The guard around one piece of the work, which the rest must outlive: the failure is logged, and since it may have come from the ownership connection, the ownership is given up and taken anew.
      catch(Exception failure) when(!_stopping.IsCancellationRequested)
#pragma warning restore CA1031
      {
         await LoseTheOwnershipAsync(failure).caf();
      }
   }

   async Task DoAsync(Work work)
   {
      switch(work)
      {
         case Request request:
            _waiting.Add(request);
            break;
         case Tick:
            await TickAsync().caf();
            break;
         case TakingASnapshot taking:
            taking.Take(this);
            break;
         case DatabasePrepared prepared:
            TakeIn(prepared);
            break;
         case DatabaseReset reset:
            TakeIn(reset);
            break;
         case ReturnedDatabasesChecked check:
            TakeIn(check);
            break;
         case DatabaseEmptied emptied:
            TakeIn(emptied);
            break;
         case DatabaseDropped dropped:
            TakeIn(dropped);
            break;
         case TheConnectionHoldingAPoolOpenEnded ended:
            TakeIn(ended);
            break;
         case WaitEnded waitEnded:
            waitEnded.Wait.End();
            break;
      }

      ServeTheWaiting();
      StartResets();
      StartEmptyings();
   }

   async Task TickAsync()
   {
      if(_ownership == null) await TryToTakeTheLockAsync().caf();
      if(_ownership is {} ownership)
      {
         await ownership.AssertTheLockIsHeldAsync(_stopping.Token).caf();
         await ReadTheCommitDurabilityAsync().caf();
         var now = DateTime.UtcNow;
         RetireTheDatabasesWhoseReservationsEnded(ownership);
         StartDrops(ownership);
         _lendingTally.TellEachMinute(_instance.Description, now, ownership.Pools);
      }

      _firstReturns.ForgetThoseDoneWith();
      foreach(var expired in _waiting.Where(it => it.Deadline < DateTime.UtcNow).ToList())
      {
         _waiting.Remove(expired);
         var why = WhyNotServed(expired);
         ServiceLog.Warning($"The DbPool service refused {expired} on {_instance.Description}, after it had waited {_patienceOfARequest.TotalSeconds} seconds: {why}");
         expired.Refuse(why);
      }
   }

   string WhyNotServed(Request request)
   {
      if(_ownership is not {} ownership) return $"The DbPool service doesn't own {_instance.Description} under the pool name '{_poolName}': {_whyNotOwned}.";
      if(request is ReturnRequest { WaitsForTheCheck: true }) return $"The DbPool service took the pool's databases back, but its check of their tables hadn't ended within {_patienceOfARequest.TotalSeconds} seconds.";
      if(request is not ReserveRequest) return $"The DbPool service didn't get to it within {_patienceOfARequest.TotalSeconds} seconds.";
      return $"No database of {_instance.Description} was ready within {_patienceOfARequest.TotalSeconds} seconds. {ownership.DescribeDatabaseAvailability(_maximumNumberOfDatabases)} A pool that waits for a database keeps the ones it holds. When more tests hold databases at once than there are databases, run fewer at once.";
   }

   async Task TryToTakeTheLockAsync()
   {
      if(DateTime.UtcNow < _nextAttemptToTakeTheLock) return;
      _nextAttemptToTakeTheLock = DateTime.UtcNow + BetweenAttemptsToTakeTheLock;
      var ownershipConnection = _instance.NewOwnershipConnection(LockName);
      Ownership? ownership = null;
      try
      {
         await ownershipConnection.OpenReportingCancellationAsSuchAsync(_stopping.Token).caf();
         if(!await _instance.TryTakeTheLockAsync(ownershipConnection, LockName, _stopping.Token).caf())
         {
            var sessionHoldingTheLock = await _instance.DescriptionOfTheSessionHoldingTheLockAsync(ownershipConnection, LockName, _stopping.Token).caf();
            NotOwned($"another DbPool service holds the lock '{LockName}' on it: {sessionHoldingTheLock}");
            if(DateTime.UtcNow - _createdAt >= PatienceWithAnotherOwnerAtTheStart)
               _started.TrySetException(new AnotherServiceOwnsTheInstanceException(_instance.Description, LockName, sessionHoldingTheLock, PatienceWithAnotherOwnerAtTheStart));
            return;
         }

         var namesOfTheDatabases = await _instance.NamesOfDatabasesStartingWithAsync($"{_poolName}_", _stopping.Token).caf();
         await ReadTheCommitDurabilityAsync().caf();
         _lastEpoch++;
#pragma warning disable CA2000 // Kept as _ownership, which the work disposes when it loses the ownership and when the service stops.
         ownership = Ownership.TakenOver(ownershipConnection, _lastEpoch, _poolName, namesOfTheDatabases);
#pragma warning restore CA2000
         _ownership = ownership;
         _preparationsUnderWay.Clear();
         _dropsUnderWay.Clear();
         ServiceLog.Info($"The DbPool service owns {_instance.Description} under the pool name '{_poolName}'. It resets the {ownership.Databases.Count()} databases of the pool it found there, of the {_maximumNumberOfDatabases} it may have, and lends each again once empty.");
         _started.TrySetResult();
      }
#pragma warning disable CA1031 // The guard around one attempt to take the lock: whatever it failed with is why the service doesn't own the instance, which a refusal tells, and it tries again.
      catch(Exception failure) when(!_stopping.IsCancellationRequested)
#pragma warning restore CA1031
      {
         NotOwned($"{failure.GetType().Name}: {failure.Message}");
         _started.TrySetResult(); //The instance is unreachable for now, as when its server hasn't started: the service starts, and goes on trying.
      }
      finally
      {
         //Another service holds the lock, or the attempt failed, or the service's stop cut it short, perhaps with the lock taken.
         if(ownership == null) await ownershipConnection.DisposeAsync().caf();
      }
   }

   ///<summary>Reads how the instance's commits wait for the disk now, for the service to route the pools' requests by, and logs it when it<br/>
   /// changed: so that a server set up otherwise while the service runs, as MySQL's settings can be, lends no pool the durability it had.</summary>
   async Task ReadTheCommitDurabilityAsync()
   {
      var read = await _instance.CommitDurabilityAsync(_stopping.Token).caf();
      var before = _commitDurability.Locked(it => it.Replaced(read));
      if(before?.ToString() != read.ToString()) ServiceLog.Info($"{_instance.Description} {read}.");
   }

   ///<summary>Logs why the service doesn't own the instance, when the reason changes: it tries again every few seconds.</summary>
   void NotOwned(string why)
   {
      if(why != _whyNotOwned) ServiceLog.Warning($"The DbPool service doesn't own {_instance.Description} under the pool name '{_poolName}': {why}. It tries again every {BetweenAttemptsToTakeTheLock.TotalSeconds} seconds.");
      _whyNotOwned = why;
   }

   async Task LoseTheOwnershipAsync(Exception failure)
   {
      ServiceLog.Error(failure, $"The DbPool service gives up its ownership of {_instance.Description}, and takes it again, resetting the databases it lent.");
      NotOwned($"it gave the lock up after {failure.GetType().Name}: {failure.Message}");
      if(_ownership is {} ownership)
      {
         _ownership = null;
         await ownership.DisposeAsync().caf();
      }
   }

   void ServeTheWaiting()
   {
      if(_ownership is not {} ownership) return;
      foreach(var request in _waiting.ToList())
         if(request.TryServe(this, ownership))
            _waiting.Remove(request);
   }

   ///<summary>Retires each database whose reservation ended: its name is never lent again, so the pool that held it, if it still runs, can't<br/>
   /// write into the next borrower's database.</summary>
   void RetireTheDatabasesWhoseReservationsEnded(Ownership ownership)
   {
      foreach(var ended in ownership.DatabasesHeldPastTheirReservations())
      {
         ServiceLog.Warning($"The reservation of {ended} ended at {ended.ReservedUntil:O}, before its pool returned it: the database is retired.");
         _lendingTally.ReservationEnded();
         ownership.Update(ended.Retired());
      }
   }

   ///<summary>Has <paramref name="connection"/>, which holds the pool <paramref name="poolId"/> open, stay open until its client ends it: the<br/>
   /// service then takes the pool back, unless it was returned first, or opened again over another connection.</summary>
   void TakeThePoolBackOnceItsConnectionEnds(Guid poolId, ConnectionOfARequest connection) =>
      connection.HoldOpenUntilItEnds(() => _work.Writer.TryWrite(new TheConnectionHoldingAPoolOpenEnded(poolId, connection)));

   ///<summary>Takes the pool back, as its return would, unless it was returned first, or opened again over another connection: the process that<br/>
   /// held it ended, or lost the service, before returning it.</summary>
   void TakeIn(TheConnectionHoldingAPoolOpenEnded ended)
   {
      if(_ownership is not {} ownership || ownership.PoolWithId(ended.PoolId) is not {} pool || !pool.IsHeldOpenBy(ended.Connection)) return;
      LogTheEndOfTheConnectionHoldingOpen(pool, ownership);
      _lendingTally.TakenBackAsItsConnectionEnded();
      var setUpWithTables = TakeBack(pool, ownership, itsSessionsMayHoldLocks: true);
      if(setUpWithTables.Count != 0) StartChecking(forRequest: null, setUpWithTables, ownership);
   }

   ///<summary>Logs that the connection holding <paramref name="pool"/> open ended before the pool was returned, when that concerns any database.</summary>
   static void LogTheEndOfTheConnectionHoldingOpen(Pool pool, Ownership ownership)
   {
      var held = ownership.DatabasesReservedFor(pool);
      var joined = ownership.DatabasesOfOthersUsedBy(pool);
      if(held.Count == 0 && joined.Count == 0) return;
      var ofThoseHeld = held.Count == 0 ? "" : $" The service takes back the {held.Count} database(s) it held: {string.Join(", ", held)}.";
      var ofThoseJoined = joined.Count == 0 ? "" : $" It had joined {joined.Count} database(s) of other pools, which stay theirs: {string.Join(", ", joined)}.";
      ServiceLog.Warning($"The connection holding the pool {pool.Id} open ended before the pool was returned. {pool.OpenedBy?.ToString() ?? "The process that held the pool"} ended or lost the service.{ofThoseHeld}{ofThoseJoined}");
   }

   ///<summary>Takes back each database reserved for <paramref name="pool"/>, and forgets the pool: returns those set up with tables, as they were<br/>
   /// while reserved, whose tables are to be checked. One held past the end of its reservation is retired; one with no tables needs a reset.</summary>
   ///<remarks>The service looks for sessions holding locks in a database it takes back when a pool that used it may have left one: when<br/>
   /// <paramref name="itsSessionsMayHoldLocks"/>, when a pool that joined a reservation of it is still open, and when one that did ended so<br/>
   /// before. So it notes, too, in each database of another pool that the process of <paramref name="pool"/> used, that a session of its may<br/>
   /// hold locks there.</remarks>
   IReadOnlyList<PoolDatabase> TakeBack(Pool pool, Ownership ownership, bool itsSessionsMayHoldLocks)
   {
      if(itsSessionsMayHoldLocks)
         foreach(var joined in ownership.DatabasesOfOthersUsedBy(pool))
            ownership.Update(joined.LeftWithSessionsThatMayHoldLocks());

      var setUpWithTables = new List<PoolDatabase>();
      foreach(var held in ownership.DatabasesReservedFor(pool))
      {
         var reserved = itsSessionsMayHoldLocks || ownership.MayBeUsedByAnOpenPoolThatJoined(held) ? held.LeftWithSessionsThatMayHoldLocks() : held;
         var takenBack = pool.HeldPastItsReservation(reserved) ? reserved.Retired() : reserved.Returned();
         ownership.Update(takenBack);
         if(takenBack.State == PoolDatabaseState.Retired) _lendingTally.ReservationEnded();
         if(takenBack.State == PoolDatabaseState.NeedsReset) _lendingTally.ResetAsItHadNoTables();
         if(takenBack.State == PoolDatabaseState.BeingChecked) setUpWithTables.Add(reserved);
      }

      ownership.Forget(pool);
      _lendingTally.PoolsOpen(ownership.Pools);
      return setUpWithTables;
   }

   ///<summary>Has <paramref name="wait"/> end after <paramref name="patience"/>: its request, unless it was answered by then, is answered as<br/>
   /// things are.</summary>
   void EndInAWhile(LimitedWait wait, TimeSpan patience) =>
      InTheBackground(async () =>
      {
         await Task.Delay(patience, _stopping.Token).caf();
         return new WaitEnded(wait);
      }, _ => new WaitEnded(wait));

   bool IsPreparingADatabaseFor(ReserveRequest request) => _preparationsUnderWay.Any(it => it.WaitedForBy == request);

   ///<summary>Has <paramref name="request"/> take over a preparation under way that gives what it asks for, and that no reservation waits for<br/>
   /// any longer: the one started first, as it is most likely ready first. Without this, a preparation whose reservation was lent a returned<br/>
   /// database went on with nobody waiting for it, while the next reservation started one more, and on MySQL they slowed each other down:<br/>
   /// measured in src/Compze.DbPool/dev_docs/lending-databases-with-their-schemas.md.</summary>
   bool TryTakeOverAPreparation(ReserveRequest request)
   {
      if(_preparationsUnderWay.Find(it => it.GivesWhatIsAskedForBy(request) && !_waiting.Contains(it.WaitedForBy)) is not {} noLongerWaitedFor) return false;
      noLongerWaitedFor.BeTakenOverBy(request);
      _lendingTally.TookOverAPreparation();
      return true;
   }

   ///<summary>Starts preparing a database for <paramref name="request"/>, when none set up as it asks is ready: one with its schema, which it<br/>
   /// sets to the commit durability the request asks for, else an empty one it sets up, else a new one it creates and sets up, while fewer<br/>
   /// exist than it may create, else one set up otherwise, which it empties and sets up. Of those that exist, it takes one the request's<br/>
   /// process keeps connections to first. It starts nothing while it has no database for it: the request tries again after each piece of work.</summary>
   void StartPreparingADatabaseIfItCan(ReserveRequest request, Ownership ownership)
   {
      var kept = request.DatabasesItsProcessKeepsConnectionsTo;
      if((ownership.ReadyDatabaseSetUpWith(request.Schema, kept) ?? ownership.ReadyDatabaseSetUpWith(request.Schema)) is {} committingOtherwise)
      {
         _lendingTally.SetToTheDurabilityAskedFor();
         StartPreparing(committingOtherwise.BeingPrepared(), request, ownership, makingItEmpty: null);
      } else if((ownership.ReadyDatabaseSetUpWith(Schema.None, kept) ?? ownership.ReadyDatabaseSetUpWith(Schema.None)) is {} empty)
      {
         _lendingTally.SetUpOnAnEmptyDatabase();
         StartPreparing(empty.BeingPrepared(), request, ownership, makingItEmpty: null);
      } else if(ownership.NumberOfDatabasesInService < _maximumNumberOfDatabases)
      {
         _lendingTally.Created();
         StartPreparing(ownership.BeingCreated(), request, ownership, makingItEmpty: _instance.CreateEmptyDatabaseAsync);
      } else if((ownership.ReadyDatabaseReservedLast(kept) ?? ownership.ReadyDatabaseReservedLast()) is {} setUpOtherwise)
      {
         _lendingTally.ResetFromOtherTables();
         StartPreparing(setUpOtherwise.BeingPrepared(), request, ownership, makingItEmpty: _instance.ResetDatabaseAsync);
      }
   }

   ///<summary>Has <paramref name="database"/> made empty by <paramref name="makingItEmpty"/>, unless it needs no emptying, set up with the<br/>
   /// schema of <paramref name="request"/>, unless it is already, and set to the commit durability the request asks for, unless it is<br/>
   /// already, in the background.</summary>
   void StartPreparing(PoolDatabase database, ReserveRequest request, Ownership ownership, Func<string, CancellationToken, Task>? makingItEmpty)
   {
      ownership.Update(database);
      var preparation = new DatabasePreparation(database, ownership.Epoch, request);
      _preparationsUnderWay.Add(preparation);
      InTheBackground(async () =>
      {
         var setUp = database.SetUp;
         if(makingItEmpty != null)
         {
            await makingItEmpty(database.Name, _stopping.Token).caf();
            setUp = DatabaseSetUp.Empty(_instance.DurabilityOfAnEmptyDatabase);
         }

         if(!setUp.Schema.IsTheSameAs(preparation.Schema))
         {
            await _instance.SetUpAsync(database.Name, preparation.Schema.Statements, _stopping.Token).caf();
            setUp = new DatabaseSetUp(preparation.Schema, setUp.Durability, await _instance.CatalogOfAsync(database.Name, _stopping.Token).caf());
         }

         if(setUp.Durability != preparation.Durability)
         {
            await _instance.SetTheCommitDurabilityAsync(database.Name, preparation.Durability, _stopping.Token).caf();
            setUp = setUp.CommittingWith(preparation.Durability);
         }

         return new DatabasePrepared(preparation, setUp);
      }, failure => new DatabasePrepared(preparation, DatabaseSetUp.NotYetMadeEmpty, failure));
   }

   ///<summary>Starts checking the tables of <paramref name="returnedAsReserved"/>, the databases set up with tables that a pool's return took back,<br/>
   /// as they were while reserved: comparing each one's catalog with the one it had right after its set-up. <paramref name="forRequest"/> is the<br/>
   /// return whose answer waits for the check, or null when the pool was taken back as the connection holding it open ended. The service looks<br/>
   /// for sessions holding locks first in those that <see cref="PoolDatabase.MayHaveSessionsHoldingLocks"/>.</summary>
   void StartChecking(ReturnRequest? forRequest, IReadOnlyList<PoolDatabase> returnedAsReserved, Ownership ownership)
   {
      var epoch = ownership.Epoch;
      InTheBackground(async () =>
      {
         var databases = await Task.WhenAll(returnedAsReserved.Select(async database =>
         {
            if(database.MayHaveSessionsHoldingLocks) await EndTheSessionsStillHoldingLocksInAsync(database.Name, returnedBy: database.ReservationName).caf();
            var catalog = await _instance.CatalogOfAsync(database.Name, _stopping.Token).caf();
            return new TablesOfAReturnedDatabase(database, catalog.ChangesSince(database.SetUp.CatalogAfterwards ?? throw new InvalidOperationException($"{database} is checked for changes to its tables, but was set up with none.")));
         })).caf();
         return new ReturnedDatabasesChecked(forRequest, epoch, returnedAsReserved, databases);
      }, failure => new ReturnedDatabasesChecked(forRequest, epoch, returnedAsReserved, failure));
   }

   ///<summary>Starts emptying each returned database found with the tables it was set up with: the service deletes its rows and keeps its<br/>
   /// tables, to lend it again with them.</summary>
   void StartEmptyings()
   {
      if(_ownership is not {} ownership) return;
      foreach(var needsEmptying in ownership.Databases.Where(it => it.State == PoolDatabaseState.NeedsEmptying).ToList())
      {
         var beingEmptied = needsEmptying.BeingEmptied();
         ownership.Update(beingEmptied);
         var epoch = ownership.Epoch;
         InTheBackground(async () =>
         {
            await _instance.EmptyAsync(beingEmptied.Name, beingEmptied.SetUp.Durability, _stopping.Token).caf();
            return new DatabaseEmptied(beingEmptied.Id, epoch);
         }, failure => new DatabaseEmptied(beingEmptied.Id, epoch, failure));
      }
   }

   void StartResets()
   {
      if(_ownership is not {} ownership) return;
      foreach(var needsReset in ownership.Databases.Where(it => it.State == PoolDatabaseState.NeedsReset).ToList())
      {
         var beingReset = needsReset.BeingReset();
         ownership.Update(beingReset);
         var epoch = ownership.Epoch;
         InTheBackground(async () =>
         {
            if(beingReset.MayHaveSessionsHoldingLocks) await EndTheSessionsStillHoldingLocksInAsync(beingReset.Name, beingReset.ReturnedBy).caf();
            await _instance.ResetDatabaseAsync(beingReset.Name, _stopping.Token).caf();
            return new DatabaseReset(beingReset.Id, epoch);
         }, failure => new DatabaseReset(beingReset.Id, epoch, failure));
      }
   }

   ///<summary>Ends each session that still holds a lock in the database <paramref name="databaseName"/>, which the reservation<br/>
   /// <paramref name="returnedBy"/> returned, or an earlier ownership left when it is null, and logs it as a warning, naming them and the<br/>
   /// reservation: so that the service can empty the database and lend it again. The sessions' locks would keep that waiting, and their<br/>
   /// connections would go on using a database lent to another pool. A connection that sits idle in a client's pool holds none, and stays.<br/>
   /// Only for a database that a pool may have left with such sessions: <see cref="PoolDatabase.MayHaveSessionsHoldingLocks"/>. The look<br/>
   /// lists every lock of the instance, which costs SQL Server about 26 ms of processor time once the client keeps idle sessions in the database.</summary>
   ///<remarks>A failure to end them is logged, and the database's check or reset goes on, as it did before the service ended any: it may then<br/>
   /// wait for the locks, but a database is no worse for a session that couldn't be ended.</remarks>
   async Task EndTheSessionsStillHoldingLocksInAsync(string databaseName, string? returnedBy)
   {
      IReadOnlyList<string> ended;
      try
      {
         ended = await _instance.EndTheSessionsHoldingLocksInAsync(databaseName, _stopping.Token).caf();
      }
      catch(DbException failed) when(!_stopping.IsCancellationRequested) //The guard around a step its database's check or reset goes on without: the failure is logged.
      {
         ServiceLog.Error(failed, $"Ending the sessions still holding locks in {databaseName} failed. Its check or reset goes on, and may wait for their locks.");
         return;
      }

      if(ended.Count == 0) return;
      var cameBackFrom = returnedBy is null ? "came back from an earlier ownership of the instance" : $"was returned by the reservation '{returnedBy}'";
      ServiceLog.Warning($"{databaseName} {cameBackFrom} while {ended.Count} session(s) still held locks in it. The service ended them, to empty the database and lend it again: {string.Join("; ", ended)}. They are of a process that ended without returning its pool, or of one that still uses a database it returned, which is a bug.");
   }

   void StartDrops(Ownership ownership)
   {
      foreach(var retired in ownership.Databases.Where(it => it.State == PoolDatabaseState.Retired && !_dropsUnderWay.Contains(it.Id)).Take(MostDropsAtOnce - _dropsUnderWay.Count).ToList())
      {
         _dropsUnderWay.Add(retired.Id);
         var epoch = ownership.Epoch;
         InTheBackground(async () => new DatabaseDropped(retired.Id, epoch, dropped: await _instance.TryDropUnusedDatabaseAsync(retired.Name, _stopping.Token).caf()),
                         failure => new DatabaseDropped(retired.Id, epoch, dropped: false, failure));
      }
   }

   ///<summary>Lends the database prepared to the reservation that waits for it, or makes it ready for any when that was lent another meanwhile,<br/>
   /// or refused. When the preparation failed, the reservation that waits for it gets another, as it is served again.</summary>
   void TakeIn(DatabasePrepared prepared)
   {
      var preparation = prepared.Preparation;
      _preparationsUnderWay.Remove(preparation);
      if(_ownership is not {} ownership || ownership.Epoch != preparation.Epoch) return;
      if(ownership.DatabaseWithId(preparation.DatabaseId) is not { State: PoolDatabaseState.Preparing } database) return;
      if(prepared.Failure is {} failure)
      {
         ServiceLog.Error(failure, $"Preparing {database} with {preparation.Schema} failed: it is retired.");
         ownership.Update(database.Retired());
         return;
      }

      var ready = database.MadeReady(prepared.SetUp);
      var request = preparation.WaitedForBy;
      if(_waiting.Contains(request) && request.TryReserve(this, ready, ownership))
         _waiting.Remove(request);
      else
         ownership.Update(ready);
   }

   void TakeIn(DatabaseReset reset)
   {
      if(_ownership is not {} ownership || ownership.Epoch != reset.Epoch) return;
      if(ownership.DatabaseWithId(reset.DatabaseId) is not { State: PoolDatabaseState.BeingReset } database) return;
      if(reset.Failure is {} failure)
      {
         ServiceLog.Error(failure, $"Resetting {database} failed: it is retired.");
         ownership.Update(database.Retired());
      } else
      {
         ownership.Update(database.MadeReady(DatabaseSetUp.Empty(_instance.DurabilityOfAnEmptyDatabase)));
      }
   }

   void TakeIn(DatabaseEmptied emptied)
   {
      if(_ownership is not {} ownership || ownership.Epoch != emptied.Epoch) return;
      if(ownership.DatabaseWithId(emptied.DatabaseId) is not { State: PoolDatabaseState.BeingEmptied } database) return;
      if(emptied.Failure is {} failure)
      {
         ServiceLog.Error(failure, $"Emptying {database} failed: it is retired.");
         ownership.Update(database.Retired());
      } else
      {
         ownership.Update(database.MadeReady(database.SetUp));
      }
   }

   ///<summary>Has each database the check found with its tables as set up emptied, and each found changed reset, and answers the return. Under<br/>
   /// an ownership lost since, it only accepts the return: the ownership taken since resets every database it found.</summary>
   void TakeIn(ReturnedDatabasesChecked check)
   {
      var request = check.ForRequest;
      if(request != null) _waiting.Remove(request);
      if(_ownership is not {} ownership || ownership.Epoch != check.Epoch)
      {
         request?.AcceptUnchecked();
         return;
      }

      if(check.Failure is {} failure)
      {
         ServiceLog.Error(failure, "Checking the tables of the databases a pool returned failed: they are retired.");
         foreach(var asReserved in check.AsReserved)
            ownership.Update(ownership.TheDatabaseWithId(asReserved.Id).Retired());
         request?.AcceptUnchecked();
         return;
      }

      foreach(var checkedDatabase in check.Databases)
      {
         var beingChecked = ownership.TheDatabaseWithId(checkedDatabase.AsReserved.Id);
         if(!checkedDatabase.AreAsSetUp) ServiceLog.Warning($"{(request == null ? "The service took back" : "A pool returned")} {checkedDatabase}. Its schema changed, so the service {(request == null ? "" : "refused the return and ")}will reset the database.");
         if(checkedDatabase.AreAsSetUp) _lendingTally.EmptiedKeepingTheirTables();
         else _lendingTally.RefusedForChangedTables();
         ownership.Update(checkedDatabase.AreAsSetUp ? beingChecked.FoundAsItWasSetUp() : beingChecked.FoundChanged());
      }

      request?.AnswerWith(check.Databases);
   }

   void TakeIn(DatabaseDropped dropped)
   {
      if(_ownership is not {} ownership || ownership.Epoch != dropped.Epoch) return;
      _dropsUnderWay.Remove(dropped.DatabaseId);
      if(dropped.Failure != null) ServiceLog.Warning(dropped.Failure, $"Dropping the retired database with id {dropped.DatabaseId} failed. The service tries again.");
      if(dropped.Dropped && ownership.DatabaseWithId(dropped.DatabaseId) is { State: PoolDatabaseState.Retired } database) ownership.Forget(database);
   }

   ///<summary>Runs <paramref name="work"/> beside the work of the instance, and hands its outcome to that work. A failure is an outcome too,<br/>
   /// which <paramref name="outcomeOfAFailure"/> makes.</summary>
   void InTheBackground(Func<Task<Work>> work, Func<Exception, Work> outcomeOfAFailure)
   {
      var running = Task.Run(async () =>
      {
         Work outcome;
         try
         {
            outcome = await work().caf();
         }
#pragma warning disable CA1031 // The guard around one creation, reset, drop or wait: its failure is its outcome, which the work of the instance logs and acts on.
         catch(Exception failure)
#pragma warning restore CA1031
         {
            outcome = outcomeOfAFailure(failure);
         }

         _work.Writer.TryWrite(outcome);
      });
      _backgroundWork.RemoveAll(it => it.IsCompleted);
      _backgroundWork.Add(running);
   }

   async Task TickUntilStoppedAsync()
   {
      using var timer = new PeriodicTimer(BetweenTicks);
      try
      {
         while(await timer.WaitForNextTickAsync(_stopping.Token).caf()) _work.Writer.TryWrite(Tick.Instance);
      }
      catch(OperationCanceledException) when(_stopping.IsCancellationRequested) //How the loop is told that the service stops.
      {
      }
   }

   ///<summary>Stops lending, refuses the requests still waiting, waits for the creations, resets and drops under way, which it cancels,<br/>
   /// and ends the ownership connection, which releases the lock.</summary>
   public async ValueTask DisposeAsync()
   {
      if(_stopping.IsCancellationRequested) return;
      _work.Writer.TryComplete();
      await _stopping.CancelAsync().caf();
      await _ticking.caf();
      await _doingTheWork.caf();
      if(_ownership != null) await _ownership.DisposeAsync().caf(); //The work has ended, which alone reads and changes it.
      await Task.WhenAll(_backgroundWork).caf(ConfigureAwaitOptions.SuppressThrowing);
      _stopping.Dispose();
   }

   ///<summary>The <see cref="ServerCommitDurability"/> the work last read, which the requests of the pools are routed by on other threads.</summary>
   sealed class ServerCommitDurabilityAsLastRead
   {
      internal ServerCommitDurability? Value { get; private set; }

      ///<summary>Replaces the value with <paramref name="read"/>: returns the one it replaced.</summary>
      internal ServerCommitDurability? Replaced(ServerCommitDurability read)
      {
         var before = Value;
         Value = read;
         return before;
      }
   }
}
