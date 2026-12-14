using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Instances;

sealed partial class OwnedSqlInstance
{
   ///<summary>A piece of the work of an <see cref="OwnedSqlInstance"/>, which it does one at a time.</summary>
   abstract class Work
   {
      ///<summary>Tells whatever waits for this piece of work, saying <paramref name="why"/>, that it won't be done: the service stopped before<br/>
      /// it got to it. Nothing waits for most pieces.</summary>
      internal virtual void Abandon(string why) {}
   }

   ///<summary>Takes a <see cref="SqlInstanceSnapshot"/> between two pieces of the instance's work, which alone reads and changes what it shows:<br/>
   /// so that the snapshot is consistent, and taking it locks nothing the lending uses.</summary>
   sealed class TakingASnapshot : Work
   {
      readonly TaskCompletionSource<SqlInstanceSnapshot> _snapshot = new(TaskCreationOptions.RunContinuationsAsynchronously);

      internal Task<SqlInstanceSnapshot> Snapshot => _snapshot.Task;

      internal void Take(OwnedSqlInstance instance) => _snapshot.TrySetResult(instance.Snapshot());

      internal override void Abandon(string why) => _snapshot.TrySetException(new InvalidOperationException(why));
   }

   ///<summary>Each second: take the lock if the service doesn't hold it, retire the databases whose reservations ended, drop the retired<br/>
   /// ones nobody is connected to, and refuse the requests that have waited too long.</summary>
   sealed class Tick : Work
   {
      internal static readonly Tick Instance = new();
   }

   ///<summary>The outcome of preparing a database for <see cref="ForRequest"/>, under the ownership <see cref="Epoch"/>: creating it, or emptying<br/>
   /// it, and setting it up with the request's <see cref="ReserveRequest.Schema"/>.</summary>
   sealed class DatabasePreparedForARequest : Work
   {
      internal DatabasePreparedForARequest(long databaseId, int epoch, ReserveRequest forRequest, DatabaseSetUp setUp, Exception? failure = null)
      {
         DatabaseId = databaseId;
         Epoch = epoch;
         ForRequest = forRequest;
         SetUp = setUp;
         Failure = failure;
      }

      internal long DatabaseId { get; }
      internal int Epoch { get; }
      internal ReserveRequest ForRequest { get; }

      ///<summary>The request's schema, and the catalog the database had right after it was set up with it.</summary>
      internal DatabaseSetUp SetUp { get; }

      ///<summary>What preparing it failed with, or null when it succeeded.</summary>
      internal Exception? Failure { get; }
   }

   ///<summary>The outcome of resetting a database returned to the service, under the ownership <see cref="Epoch"/>.</summary>
   sealed class DatabaseReset : Work
   {
      internal DatabaseReset(long databaseId, int epoch, Exception? failure = null)
      {
         DatabaseId = databaseId;
         Epoch = epoch;
         Failure = failure;
      }

      internal long DatabaseId { get; }
      internal int Epoch { get; }

      ///<summary>What resetting it failed with, or null when it succeeded.</summary>
      internal Exception? Failure { get; }
   }

   ///<summary>The outcome of checking the tables of <see cref="AsReserved"/>, the databases set up with tables that a pool's return took back,<br/>
   /// under the ownership <see cref="Epoch"/>: returned by <see cref="ForRequest"/>, or taken back as the connection holding the pool open ended.</summary>
   sealed class ReturnedDatabasesChecked : Work
   {
      internal ReturnedDatabasesChecked(ReturnRequest? forRequest, int epoch, IReadOnlyList<PoolDatabase> asReserved, IReadOnlyList<TablesOfAReturnedDatabase> databases)
      {
         ForRequest = forRequest;
         Epoch = epoch;
         AsReserved = asReserved;
         Databases = databases;
      }

      internal ReturnedDatabasesChecked(ReturnRequest? forRequest, int epoch, IReadOnlyList<PoolDatabase> asReserved, Exception failure)
      {
         ForRequest = forRequest;
         Epoch = epoch;
         AsReserved = asReserved;
         Databases = [];
         Failure = failure;
      }

      ///<summary>The return that waits for the check to be answered, or null when the pool was taken back as its connection ended.</summary>
      internal ReturnRequest? ForRequest { get; }

      internal int Epoch { get; }

      ///<summary>The databases checked, as they were while reserved.</summary>
      internal IReadOnlyList<PoolDatabase> AsReserved { get; }

      ///<summary>Each database checked, and how its tables changed: none when the check failed.</summary>
      internal IReadOnlyList<TablesOfAReturnedDatabase> Databases { get; }

      ///<summary>What checking them failed with, or null when it succeeded.</summary>
      internal Exception? Failure { get; }
   }

   ///<summary>The outcome of emptying a returned database whose tables are as it was set up, under the ownership <see cref="Epoch"/>: its rows<br/>
   /// deleted and its tables kept.</summary>
   sealed class DatabaseEmptied : Work
   {
      internal DatabaseEmptied(long databaseId, int epoch, Exception? failure = null)
      {
         DatabaseId = databaseId;
         Epoch = epoch;
         Failure = failure;
      }

      internal long DatabaseId { get; }
      internal int Epoch { get; }

      ///<summary>What emptying it failed with, or null when it succeeded.</summary>
      internal Exception? Failure { get; }
   }

   ///<summary>The outcome of trying to drop a retired database, under the ownership <see cref="Epoch"/>: <see cref="Dropped"/> is false while a<br/>
   /// connection to it is open.</summary>
   sealed class DatabaseDropped : Work
   {
      internal DatabaseDropped(long databaseId, int epoch, bool dropped, Exception? failure = null)
      {
         DatabaseId = databaseId;
         Epoch = epoch;
         Dropped = dropped;
         Failure = failure;
      }

      internal long DatabaseId { get; }
      internal int Epoch { get; }
      internal bool Dropped { get; }
      internal Exception? Failure { get; }
   }

   ///<summary>The connection <see cref="Connection"/>, which held the pool <see cref="PoolId"/> open, ended: unless the pool was returned, or<br/>
   /// opened again over another connection, the process that held it ended, or lost the service, and the service takes the pool back.</summary>
   sealed class TheConnectionHoldingAPoolOpenEnded : Work
   {
      internal TheConnectionHoldingAPoolOpenEnded(Guid poolId, ConnectionOfARequest connection)
      {
         PoolId = poolId;
         Connection = connection;
      }

      internal Guid PoolId { get; }
      internal ConnectionOfARequest Connection { get; }
   }

   ///<summary><see cref="Request"/> has waited <see cref="_patienceForADatabaseItsProcessKeeps"/> for a database its process keeps<br/>
   /// connections to: unless it was lent one meanwhile, it is lent another.</summary>
   sealed class TheWaitForADatabaseItsProcessKeepsEnded : Work
   {
      internal TheWaitForADatabaseItsProcessKeepsEnded(ReserveRequest request) => Request = request;

      internal ReserveRequest Request { get; }
   }

   ///<summary>A request of a pool, which waits until the service has served it or refused it, or until its <see cref="Deadline"/>.</summary>
   abstract class Request : Work
   {
      protected Request(DateTime deadline) => Deadline = deadline;

      internal DateTime Deadline { get; }

      ///<summary>Serves the request if the service can now: returns whether it did, answering it, or whether it refused it.</summary>
      internal abstract bool TryServe(OwnedSqlInstance instance, Ownership ownership);

      internal abstract void Refuse(string why);

      internal override void Abandon(string why) => Refuse(why);

      ///<summary>The request as the service's log names it, such as the return of the pool with a given id.</summary>
      public abstract override string ToString();
   }

   abstract class Request<TAnswer> : Request where TAnswer : AnswerOfTheDbPoolService
   {
      readonly TaskCompletionSource<TAnswer> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

      protected Request(DateTime deadline) : base(deadline) {}

      internal Task<TAnswer> Answer => _answer.Task;

      protected bool Answered(TAnswer answer)
      {
         _answer.TrySetResult(answer);
         return true;
      }

      internal override void Refuse(string why) => _answer.TrySetResult(RefusalSaying(why));

      protected abstract TAnswer RefusalSaying(string why);
   }

   ///<summary>A pool's request to be opened under the identity it chose, held open by the connection the request came over: opening one that is<br/>
   /// open already, as after an answer that was lost, opens nothing more, and has the new connection hold it open.</summary>
   sealed class OpenPoolRequest : Request<PoolOpened>
   {
      readonly Pool _pool;

      internal OpenPoolRequest(Pool pool, DateTime deadline) : base(deadline) => _pool = pool;

      internal override bool TryServe(OwnedSqlInstance instance, Ownership ownership)
      {
         if(ownership.PoolWithId(_pool.Id) is {} openAlready) openAlready.HoldOpenBy(_pool.HeldOpenBy);
         else ownership.Add(_pool);
         instance.TakeThePoolBackOnceItsConnectionEnds(_pool.Id, _pool.HeldOpenBy);
         instance._lendingTally.PoolsOpen(ownership.Pools);
         return Answered(PoolOpened.Opened(_pool.Durability));
      }

      protected override PoolOpened RefusalSaying(string why) => PoolOpened.Refused(why);

      public override string ToString() => $"the opening of the pool {_pool.Id}";
   }

   ///<summary>A pool's request for a database for a reservation name, set up with <see cref="Schema"/>, and itself set to commit with<br/>
   /// <see cref="DatabaseDurability"/>: the database already reserved for the pool under the name, else a ready one set up so that its process<br/>
   /// keeps connections to, else, after a short wait for one of those on its way back to ready with the schema, any ready one set up so, else<br/>
   /// one the service prepares for it, else it waits for one.</summary>
   sealed class ReserveRequest : Request<DatabaseReserved>
   {
      readonly Guid _poolId;
      readonly CommitDurability _poolsDurability;
      readonly string _reservationName;
      WaitForADatabaseItsProcessKeeps _waitForADatabaseItsProcessKeeps = WaitForADatabaseItsProcessKeeps.NotBegun;

      internal ReserveRequest(Guid poolId, CommitDurability poolsDurability, CommitDurability? databaseDurability, string reservationName, Schema schema,
                              IReadOnlySet<string> databasesItsProcessKeepsConnectionsTo, DateTime deadline) : base(deadline)
      {
         _poolId = poolId;
         _poolsDurability = poolsDurability;
         DatabaseDurability = databaseDurability;
         _reservationName = reservationName;
         Schema = schema;
         DatabasesItsProcessKeepsConnectionsTo = databasesItsProcessKeepsConnectionsTo;
      }

      ///<summary>The tables the pool asks for in the database.</summary>
      internal Schema Schema { get; }

      ///<summary>The commit durability the database itself must be set to for the pool: see<br/>
      /// <see cref="Engines.ServedSqlInstance.DurabilityOfADatabaseFor"/>.</summary>
      internal CommitDurability? DatabaseDurability { get; }

      ///<summary>The names of the databases whose idle connections the pool's process keeps: none from a client of 0.23.0-alpha and earlier.</summary>
      internal IReadOnlySet<string> DatabasesItsProcessKeepsConnectionsTo { get; }

      ///<summary>Whether the service is preparing a database for this request: it prepares no other for it meanwhile.</summary>
      internal bool IsPreparingADatabase { get; set; }

      internal override bool TryServe(OwnedSqlInstance instance, Ownership ownership)
      {
         if(ownership.PoolWithId(_poolId) is not {} pool) return Answered(DatabaseReserved.Refused($"No pool with the id {_poolId} is open: it was returned, the connection that held it open ended, or this service never opened it."));
         if(pool.Durability != _poolsDurability) return Answered(DatabaseReserved.Refused($"The pool {_poolId} was opened committing {pool.Durability}, and its reservation '{_reservationName}' asks for {_poolsDurability}: a pool's requests name the durability it was opened with."));
         if(ownership.DatabaseReservedFor(_poolId, _reservationName) is {} reserved) return Answered(instance.Lent(reserved, pool));
         if(ownership.ReadyDatabaseSetUpAsAskedFor(Schema, DatabaseDurability, DatabasesItsProcessKeepsConnectionsTo) is {} readyAndKept) return TryReserveReady(instance, readyAndKept, ownership);
         if(WaitsForADatabaseItsProcessKeeps(instance, ownership)) return false;
         if(ownership.ReadyDatabaseSetUpAsAskedFor(Schema, DatabaseDurability) is {} ready) return TryReserveReady(instance, ready, ownership);
         if(!IsPreparingADatabase) IsPreparingADatabase = instance.TryToStartPreparingADatabaseFor(this, ownership);
         return false;
      }

      ///<summary>Whether the request waits for a database its process keeps connections to, as one is on its way back to ready with its<br/>
      /// <see cref="Schema"/>: it begins to as it first finds one, and waits no longer than<br/>
      /// <see cref="_patienceForADatabaseItsProcessKeeps"/>, after which it is lent another.</summary>
      bool WaitsForADatabaseItsProcessKeeps(OwnedSqlInstance instance, Ownership ownership)
      {
         if(!MayWaitForADatabaseItsProcessKeeps(instance) || !ownership.AnyWillBeReadyWith(Schema, DatabasesItsProcessKeepsConnectionsTo)) return false;
         if(_waitForADatabaseItsProcessKeeps == WaitForADatabaseItsProcessKeeps.NotBegun)
         {
            _waitForADatabaseItsProcessKeeps = WaitForADatabaseItsProcessKeeps.UnderWay;
            instance.EndTheWaitForADatabaseItsProcessKeepsInAWhile(this);
         }
         return true;
      }

      ///<summary>Unless its wait has ended, or the service waits for no database a process keeps.</summary>
      bool MayWaitForADatabaseItsProcessKeeps(OwnedSqlInstance instance) =>
         _waitForADatabaseItsProcessKeeps != WaitForADatabaseItsProcessKeeps.Ended && instance._patienceForADatabaseItsProcessKeeps != TimeSpan.Zero;

      ///<summary>Its wait for a database its process keeps connections to has lasted as long as it may: unless it was lent one, it is lent another.</summary>
      internal void EndTheWaitForADatabaseItsProcessKeeps() => _waitForADatabaseItsProcessKeeps = WaitForADatabaseItsProcessKeeps.Ended;

      bool TryReserveReady(OwnedSqlInstance instance, PoolDatabase ready, Ownership ownership)
      {
         var lent = TryReserve(instance, ready, ownership);
         if(lent) instance._lendingTally.LentReady(Schema);
         return lent;
      }

      ///<summary>Reserves <paramref name="database"/>, ready with the request's <see cref="Schema"/> and <see cref="DatabaseDurability"/>, for the<br/>
      /// pool, unless the pool was returned meanwhile.</summary>
      internal bool TryReserve(OwnedSqlInstance instance, PoolDatabase database, Ownership ownership)
      {
         if(!database.SetUp.IsAsAskedFor(Schema, DatabaseDurability))
            throw new InvalidOperationException($"{database} is set up with {database.SetUp}, not the {new DatabaseSetUp(Schema, DatabaseDurability, catalogAfterwards: null)} it is reserved with.");
         if(ownership.PoolWithId(_poolId) is not {} pool) return false;
         var reserved = database.ReservedFor(pool, _reservationName, DateTime.UtcNow);
         ownership.Update(reserved);
         instance._lendingTally.Lent(Schema);
         var itsProcessKeepsConnectionsToIt = DatabasesItsProcessKeepsConnectionsTo.Contains(reserved.Name);
         if(itsProcessKeepsConnectionsToIt) instance._lendingTally.LentADatabaseItsProcessKeeps();
         if(_waitForADatabaseItsProcessKeeps != WaitForADatabaseItsProcessKeeps.NotBegun) instance._lendingTally.WaitedForADatabaseItsProcessKeeps(andWasLentOne: itsProcessKeepsConnectionsToIt);
         return Answered(instance.Lent(reserved, pool));
      }

      ///<summary>Where a reservation is in its one wait for a database its process keeps connections to.</summary>
      enum WaitForADatabaseItsProcessKeeps
      {
         NotBegun,
         UnderWay,
         Ended
      }

      protected override DatabaseReserved RefusalSaying(string why) => DatabaseReserved.Refused(why);

      public override string ToString() => $"the reservation '{_reservationName}' of the pool {_poolId}";
   }

   ///<summary>A pool's request to join the database another pool, which shares it, holds for a reservation name: the database stays the other<br/>
   /// pool's, whose return is refused while this one is open.</summary>
   sealed class JoinRequest : Request<DatabaseReserved>
   {
      readonly Guid _poolId;
      readonly Guid _sharingPoolId;
      readonly string _reservationName;

      internal JoinRequest(Guid poolId, Guid sharingPoolId, string reservationName, DateTime deadline) : base(deadline)
      {
         _poolId = poolId;
         _sharingPoolId = sharingPoolId;
         _reservationName = reservationName;
      }

      internal override bool TryServe(OwnedSqlInstance instance, Ownership ownership)
      {
         if(ownership.PoolWithId(_poolId) is not {} pool) return Answered(DatabaseReserved.Refused($"No pool with the id {_poolId} is open: it was returned, the connection that held it open ended, or this service never opened it."));
         if(ownership.DatabaseReservedFor(_sharingPoolId, _reservationName) is not {} shared)
            return Answered(DatabaseReserved.Refused($"The pool {_sharingPoolId} holds no database reserved for '{_reservationName}' that it shares on {instance.Description}: it returned it, its process ended, it reserved it at another DbPool service, or on another instance of this one, as when the pool that joins asks for another commit durability."));
         if(ownership.ThePoolWithId(_sharingPoolId).Durability is var sharersDurability && sharersDurability != pool.Durability)
            return Answered(DatabaseReserved.Refused($"The pool {_sharingPoolId} shares the reservation '{_reservationName}', whose database commits {sharersDurability}, and the pool {_poolId} that joins it asks for {pool.Durability}: a pool that joins a reservation asks for the commit durability of the pool that shares it."));
         pool.Join(shared);
         return Answered(instance.Lent(shared, pool));
      }

      protected override DatabaseReserved RefusalSaying(string why) => DatabaseReserved.Refused(why);

      public override string ToString() => $"the joining of the reservation '{_reservationName}' of the pool {_sharingPoolId} by the pool {_poolId}";
   }

   ///<summary>A pool's return of all its databases: each whose reservation hasn't ended is taken back, each whose has is retired, and the pool<br/>
   /// is forgotten, so that nothing reserves under its id again. Returning a pool the service doesn't know, as one returned before, changes<br/>
   /// nothing.</summary>
   ///<remarks>A database set up with tables must come back with them, as they were set up: the answer waits for the check of each such database,<br/>
   /// and refuses the return, naming the changes, when a test changed them. That test broke the contract of the schema its pool declared, and<br/>
   /// a reset would leave its test project slower than it could be with no one knowing why. The service resets such a database to no tables.</remarks>
   ///<remarks>The return of a database that another pool joined, and that pool is still open, is refused too, once the database is taken back:<br/>
   /// that pool's process may still use it, so its sessions may hold locks in it, and the service looks for them.</remarks>
   sealed class ReturnRequest : Request<PoolReturned>
   {
      readonly Guid _poolId;

      internal ReturnRequest(Guid poolId, DateTime deadline) : base(deadline) => _poolId = poolId;

      ///<summary>Whether the service has served it, taking the pool's databases back, and checks the tables of those set up with tables: the<br/>
      /// answer waits for the check.</summary>
      internal bool WaitsForTheCheck { get; private set; }

      ///<summary>Why the return is refused as other pools that joined its databases are still open, or null when none is.</summary>
      string? _whyRefusedForThePoolsThatJoined;

      internal override bool TryServe(OwnedSqlInstance instance, Ownership ownership)
      {
         if(WaitsForTheCheck) return false;
         if(ownership.PoolWithId(_poolId) is not {} pool) return Answered(PoolReturned.Accepted());
         var stillJoined = ownership.JoinedDatabasesReservedFor(pool);
         if(stillJoined.Count != 0) _whyRefusedForThePoolsThatJoined = WhyStillJoinedDatabasesAreRefused(stillJoined);
         var sessionsMayHoldLocksInThem = !pool.ReturnsNoSessionHoldingLocks || stillJoined.Count != 0;
         var setUpWithTables = instance.TakeBack(pool, ownership, itsSessionsMayHoldLocks: sessionsMayHoldLocksInThem);
         if(setUpWithTables.Count == 0) return Answered(AcceptedUnlessJoined());
         WaitsForTheCheck = true;
         instance.StartChecking(this, setUpWithTables, ownership, theirSessionsMayHoldLocks: sessionsMayHoldLocksInThem);
         return false;
      }

      ///<summary>Answers with what the check of the databases it returned found: refused when a test changed the tables of any.</summary>
      internal void AnswerWith(IReadOnlyList<TablesOfAReturnedDatabase> databases)
      {
         var changed = databases.Where(it => !it.AreAsSetUp).ToList();
         Answered(changed.Count == 0 ? AcceptedUnlessJoined() : RefusedAlsoForThePoolsThatJoined(WhyChangedTablesAreRefused(changed)));
      }

      ///<summary>Accepts the return with no check of the tables: the check failed, which the service logged, or the ownership it was under was lost,<br/>
      /// and the ownership taken since resets every database it found.</summary>
      internal void AcceptUnchecked() => Answered(AcceptedUnlessJoined());

      PoolReturned AcceptedUnlessJoined() => _whyRefusedForThePoolsThatJoined is {} why ? PoolReturned.Refused(why) : PoolReturned.Accepted();

      ///<summary>Refused, saying <paramref name="why"/>, and why it is refused for the pools that joined its databases, if it is.</summary>
      PoolReturned RefusedAlsoForThePoolsThatJoined(string why) =>
         PoolReturned.Refused(_whyRefusedForThePoolsThatJoined is {} alsoWhy ? $"{why} {alsoWhy}" : why);

      static string WhyStillJoinedDatabasesAreRefused(IReadOnlyList<PoolDatabase> stillJoined) =>
         $"The DbPool service took back {string.Join(", ", stillJoined)}, which the pool shared, while a pool of another process that joined it was still open: dispose the pool that joins a reservation before the pool that shared it, as its process may still use the database.";

      static string WhyChangedTablesAreRefused(IReadOnlyList<TablesOfAReturnedDatabase> changed) =>
         $"A test changed the tables the service set up, as its pool declared them, in {string.Join(", and in ", changed)}. A database lent with its tables must come back with them, empty or not, and the service reset these to no tables. A test that changes the tables of its database needs a pool that leaves the schemas to the databases' users: TestDatabaseSchemas.CreatedByTheirUsers.";

      protected override PoolReturned RefusalSaying(string why) => PoolReturned.Refused(why);

      public override string ToString() => $"the return of the pool {_poolId}";
   }

   ///<summary>The answer that lends <paramref name="database"/> to <paramref name="pool"/>: the database's name, and the connection string the<br/>
   /// pool's users connect with, as where its process runs, and the commit durability it asked for, decide.</summary>
   DatabaseReserved Lent(PoolDatabase database, Pool pool) => DatabaseReserved.Reserved(database.Name, _instance.ConnectionStringFor(database.Name, pool.ItsProcessRuns, pool.Durability));
}
