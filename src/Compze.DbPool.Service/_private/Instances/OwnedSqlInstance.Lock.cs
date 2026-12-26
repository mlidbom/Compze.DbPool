using Compze.DbPool.Service._private.Engines;
using Compze.DbPool._internal.Connections;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Instances;

//Taking the instance's lock, checking that the service holds it, and releasing it, and reading how the instance's commits wait for the disk:
//all that OwnedSqlInstance asks the server about the instance itself.
sealed partial class OwnedSqlInstance
{
   ///<summary>How long a service that starts tries to take the lock of an instance that another service holds, before it refuses to start: a<br/>
   /// service killed a moment ago holds it until its server has noticed that its connection ended.</summary>
   static readonly TimeSpan PatienceWithAnotherOwnerAtTheStart = TimeSpan.FromSeconds(10);

   ///<summary>How long a service that starts waits for an attempt to take the lock to end, before it starts without the instance, and goes on<br/>
   /// trying: so that a server that doesn't answer, whose connection may take a minute to time out, doesn't keep the service from lending the<br/>
   /// other instances' databases. The pools that ask for this one's wait for the service to own it as they wait for a database.</summary>
   static readonly TimeSpan PatienceWithTheServerAtTheStart = TimeSpan.FromSeconds(5);

   readonly AttemptsToTakeTheLock _attemptsToTakeTheLock = new();

   ///<summary>Whether the connection of an ownership given up is being ended, and with it the lock: until it has, an attempt to take the lock<br/>
   /// would find it held, by the service itself.</summary>
   bool _theLockIsBeingReleased;

   bool _theCommitDurabilityIsBeingRead;

   ///<summary>Why the last read of the commit durability failed: null when it succeeded.</summary>
   string? _whyTheCommitDurabilityWasNotRead;

   ///<summary>The name of the lock on the instance that makes one service the owner of the pool's databases there.</summary>
   string LockName => LockNameOf(_poolName);

   ///<summary>The name of the lock on an instance that makes one service the owner of the databases of the pool <paramref name="poolName"/> there.</summary>
   internal static string LockNameOf(string poolName) => $"Compze.DbPool:{poolName}";

   string WhyNotOwned() => _attemptsToTakeTheLock.WhyNotOwned();

   ///<summary>Starts an attempt to take the lock, when the next is due.</summary>
   void StartTakingTheLockIfDue()
   {
      if(_theLockIsBeingReleased || !_attemptsToTakeTheLock.NextIsDue) return;
      _attemptsToTakeTheLock.Begin();
      var epoch = ++_lastEpoch;
      InTheBackground(() => TryToTakeTheLockAsync(epoch), failure => new AttemptToTakeTheLockFailed(failure));
   }

   ///<summary>One attempt to take the lock, on a new connection, which the <see cref="Ownership"/> with the <paramref name="epoch"/> keeps when<br/>
   /// it succeeds, and which otherwise ends, and with it the lock, should the attempt have been cut short with the lock taken. It reads how the<br/>
   /// commits wait before the service lends anything: a server that comes back may be set up otherwise than before.</summary>
   async Task<Work> TryToTakeTheLockAsync(int epoch)
   {
      var ownershipConnection = _instance.NewOwnershipConnection(LockName);
      Ownership? ownership = null;
      try
      {
         await ownershipConnection.OpenReportingCancellationAsSuchAsync(_stopped).caf();
         if(!await _instance.TryTakeTheLockAsync(ownershipConnection, LockName, _stopped).caf())
            return new LockHeldByAnotherService(await _instance.DescriptionOfTheSessionHoldingTheLockAsync(ownershipConnection, LockName, _stopped).caf());

         var namesOfTheDatabases = await _instance.NamesOfDatabasesStartingWithAsync($"{_poolName}_", _stopped).caf();
         var commitDurability = await _instance.CommitDurabilityAsync(_stopped).caf();
#pragma warning disable CA2000 // Handed to the work of the instance, which keeps it as _ownership, or disposes it when the service stopped meanwhile: see LockTaken.
         ownership = Ownership.TakenOver(ownershipConnection, epoch, _poolName, namesOfTheDatabases);
#pragma warning restore CA2000
         return new LockTaken(ownership, commitDurability);
      }
      finally
      {
         if(ownership == null) await ownershipConnection.DisposeAsync().caf();
      }
   }

   void TakeIn(LockTaken taken)
   {
      _attemptsToTakeTheLock.End();
      _ownership = taken.Ownership;
      _preparationsUnderWay.Clear();
      _dropsUnderWay.Clear();
      Keep(taken.CommitDurability);
      ServiceLog.Info($"The DbPool service owns {Description} under the pool name '{_poolName}'. It resets the {taken.Ownership.Databases.Count()} databases of the pool it found there, of the {_maximumNumberOfDatabases} it may have, and lends each again once empty.");
      _started.TrySetResult();
   }

   void TakeIn(LockHeldByAnotherService held)
   {
      _attemptsToTakeTheLock.End();
      NotOwned($"another DbPool service holds the lock '{LockName}' on it: {held.Session}");
      if(DateTime.UtcNow - _createdAt >= PatienceWithAnotherOwnerAtTheStart)
         _started.TrySetException(new AnotherServiceOwnsTheInstanceException(Description, LockName, held.Session, PatienceWithAnotherOwnerAtTheStart));
   }

   ///<summary>The instance is unreachable for now, as when its server hasn't started: a service that starts does so without it, and goes on trying.</summary>
   void TakeIn(AttemptToTakeTheLockFailed failed)
   {
      _attemptsToTakeTheLock.End();
      NotOwned($"{failed.Failure.GetType().Name}: {failed.Failure.Message}");
      _started.TrySetResult();
   }

   ///<summary>Has a service that starts do so without the instance, once an attempt to take the lock has lasted longer than<br/>
   /// <see cref="PatienceWithTheServerAtTheStart"/>.</summary>
   void StartWithoutTheInstanceIfItsServerDoesNotAnswer()
   {
      if(_started.Task.IsCompleted || _attemptsToTakeTheLock.LastedSoFar < PatienceWithTheServerAtTheStart) return;
      ServiceLog.Warning($"The DbPool service starts without {Description}, whose server hasn't let it in within {PatienceWithTheServerAtTheStart.TotalSeconds} seconds. It goes on trying.");
      _started.TrySetResult();
   }

   ///<summary>Logs why the service doesn't own the instance, when the reason changes: it tries again every few seconds.</summary>
   void NotOwned(string why)
   {
      if(_attemptsToTakeTheLock.IsNews(why))
         ServiceLog.Warning($"The DbPool service doesn't own {Description} under the pool name '{_poolName}': {why}. It tries again every {AttemptsToTakeTheLock.FromOneToTheNext.TotalSeconds} seconds.");
   }

   ///<summary>Starts asking the server whether the service still holds the lock of <paramref name="ownership"/>, unless it is being asked. The<br/>
   /// lending goes on meanwhile: the service knows that it holds the lock only as of the last answer in any case.</summary>
   void StartCheckingTheLock(Ownership ownership)
   {
      if(ownership.LockIsBeingChecked) return;
      var check = ownership.AssertTheLockIsHeldAsync();
      InTheBackground(async () =>
      {
         await check.caf();
         return new LockChecked(ownership.Epoch);
      }, failure => new LockChecked(ownership.Epoch, failure));
   }

   void TakeIn(LockChecked check)
   {
      if(check.Failure is {} failure && _ownership?.Epoch == check.Epoch) GiveUpTheOwnership(failure);
   }

   ///<summary>Gives up the ownership, if there is one, for <paramref name="failure"/>, and releases its lock, before the service tries to take it<br/>
   /// again.</summary>
   void GiveUpTheOwnership(Exception failure)
   {
      ServiceLog.Error(failure, $"The DbPool service gives up its ownership of {Description}, and takes it again, resetting the databases it lent.");
      NotOwned($"it gave the lock up after {failure.GetType().Name}: {failure.Message}");
      if(_ownership is not {} ownership) return;
      _ownership = null;
      _theLockIsBeingReleased = true;
      InTheBackground(async () =>
      {
         await ownership.DisposeAsync().caf();
         return new LockReleased();
      }, failureToRelease => new LockReleased(failureToRelease));
   }

   void TakeIn(LockReleased released)
   {
      _theLockIsBeingReleased = false;
      if(released.Failure is {} failure) ServiceLog.Error(failure, $"Ending the connection that held the lock of {Description} failed.");
   }

   ///<summary>Starts reading how the instance's commits wait for the disk now, unless it is being read: so that a server set up otherwise while<br/>
   /// the service runs, as MySQL's settings can be, lends no pool the durability it had.</summary>
   void StartReadingTheCommitDurability(Ownership ownership)
   {
      if(_theCommitDurabilityIsBeingRead) return;
      _theCommitDurabilityIsBeingRead = true;
      InTheBackground(async () => new CommitDurabilityRead(ownership.Epoch, await _instance.CommitDurabilityAsync(_stopped).caf()),
                      failure => new CommitDurabilityRead(ownership.Epoch, failure));
   }

   ///<summary>Keeps the commit durability read. A failure to read it, as when the server is too busy to let the service in on a new connection,<br/>
   /// says nothing of the lock, which <see cref="StartCheckingTheLock"/> checks: the service goes on with what it read last.</summary>
   void TakeIn(CommitDurabilityRead read)
   {
      _theCommitDurabilityIsBeingRead = false;
      if(_ownership?.Epoch != read.Epoch) return;
      if(read.CommitDurability is {} commitDurability) Keep(commitDurability);
      else CommitDurabilityNotRead($"{read.Failure!.GetType().Name}: {read.Failure.Message}");
   }

   ///<summary>Logs why the commit durability wasn't read, when the reason changes.</summary>
   void CommitDurabilityNotRead(string why)
   {
      if(why != _whyTheCommitDurabilityWasNotRead)
         ServiceLog.Warning($"Reading how the commits of {Description} wait for the disk failed: {why}. The DbPool service goes on with what it read last, and reads it again each second.");
      _whyTheCommitDurabilityWasNotRead = why;
   }

   ///<summary>Keeps <paramref name="read"/>, for the service to route the pools' requests by, and logs it when it changed.</summary>
   void Keep(ServerCommitDurability read)
   {
      _whyTheCommitDurabilityWasNotRead = null;
      var before = _commitDurability.Update(it => it.Replaced(read));
      if(before?.ToString() != read.ToString()) ServiceLog.Info($"{Description} {read}.");
   }
}
