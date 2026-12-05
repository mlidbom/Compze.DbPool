using Compze.DbPool._internal;
using Compze.DbPool._private.MachineWideState;
using Compze.Threading.Interprocess.ResourceAccess;
using Compze.Threading;

namespace Compze.DbPool._private;

///<summary>Which of the <see cref="IDbPool"/>'s databases are reserved, and by whom,<br/>
/// kept in an <see cref="IInterprocessObject{T}"/> that every process on this machine shares.</summary>
class DbPoolMachineWideState : IDisposable
{
   //todo: (Magnus, 2026-11-17) This class is to be replaced by a pool service that every machine shares: machines that use
   //   the same database servers reset each other's databases today. See
   //   src/Compze.DbPool/dev_docs/TODO/a-pool-service-shared-across-machines.md.

   ///<summary>The folder that every process on this machine shares its states in: <c>Compze\SharedFiles</c> in the local application data<br/>
   /// folder, where every DbPool version keeps them, created if it isn't there.</summary>
   ///<remarks>Found or created again for each state opened, with a <see cref="DirectoryInfo"/> of its own: with one that all of a process's<br/>
   /// states shared, created once, Linux CI found the folder missing as many pools opened at once, on 2026-12-05. A<br/>
   /// <see cref="DirectoryInfo"/> caches what it first found of the folder, so none is shared, and none outlives the opening.</remarks>
   static DirectoryInfo SharedFilesFolder() =>
      Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Compze", "SharedFiles"));

   ///<summary>The version of the form DbPool stores the reservations in, the first part of <see cref="FormatVersions"/>.<br/>
   /// Raise it whenever <see cref="DbPoolState"/> or <see cref="DbPoolDatabase"/> changes what it stores, or the room for it shrinks or grows,<br/>
   /// or the <see cref="IInterprocessObject{T}"/> it is kept in takes another lock over the same file without a new<br/>
   /// <see cref="IInterprocessObject.FileFormatVersion"/>: v5 is the first whose lock is named by its file.</summary>
   internal const string FormatVersion = "v5";

   ///<summary>The versions of both forms the reservations are stored in, as in <c>v5_f2</c>: DbPool's <see cref="FormatVersion"/>, and the<br/>
   /// <see cref="IInterprocessObject.FileFormatVersion"/> of the file that the Compze.Threading.Interprocess this process runs on keeps them in.<br/>
   /// Part of both the machine-wide state's file name and the pool databases' names.</summary>
   ///<remarks>Pools that store the reservations in different forms, as in two checkouts of different ages on one machine, must share neither<br/>
   /// the state nor the databases: a pool that cannot read the state fails to reserve a database, and pools that keep different copies of the<br/>
   /// reservations would reserve the same databases. A pool may run on a newer Compze.Threading.Interprocess than it was built against, so<br/>
   /// the file's form is read as it runs.</remarks>
   internal static string FormatVersions { get; } =
      //review-naming: FormatVersions, the two format versions together, beside FormatVersion, DbPool's own: chosen by the haigent that
      //   added it, on 2026-12-05.
      $"{FormatVersion}_f{IInterprocessObject.FileFormatVersion}";

   ///<summary>The name of the file the state named <paramref name="uniqueName"/> is kept in: the name, then <see cref="FormatVersions"/>.</summary>
   internal static string FileNameOf(string uniqueName) => $"{uniqueName}_{FormatVersions}.mmf";

   ///<summary>The room in the state for each of the databases <see cref="IDbPoolSqlLayer.MaximumNumberOfDatabases"/> allows. A reserved database<br/>
   /// takes about 75 bytes and its reservation name in UTF-8, up to three bytes for each character, so this leaves room for names of up to<br/>
   /// <see cref="LongestReservationNameTheStateHasRoomFor"/> characters of any kind.</summary>
   internal const int BytesForEachDatabase = 1024;

   ///<summary>The longest reservation names the state has room for when every database is reserved: see <see cref="BytesForEachDatabase"/>. A<br/>
   /// state that grows past its room throws at the reservation that makes it do so.</summary>
   internal const int LongestReservationNameTheStateHasRoomFor = 300;

   readonly IInterprocessObject<DbPoolState> _shared;
   readonly int _maximumNumberOfDatabases;

   ///<summary>How long <see cref="ReserveDatabase"/> waits for a free database before it gives up.</summary>
   readonly TimeSpan _patienceWithNoFreeDatabase;

   internal DbPoolMachineWideState(string uniqueName, int maximumNumberOfDatabases, TimeSpan patienceWithNoFreeDatabase)
      : this(uniqueName, maximumNumberOfDatabases, patienceWithNoFreeDatabase, SharedFilesFolder()) {}

   ///<summary>A state kept in <paramref name="directory"/> instead of the folder that every process on this machine shares its states in.</summary>
   internal DbPoolMachineWideState(string uniqueName, int maximumNumberOfDatabases, TimeSpan patienceWithNoFreeDatabase, DirectoryInfo directory)
   {
      _maximumNumberOfDatabases = maximumNumberOfDatabases;
      _patienceWithNoFreeDatabase = patienceWithNoFreeDatabase;
      _shared = IInterprocessObject.NewGlobal(
         new FileInfo(Path.Combine(directory.FullName, FileNameOf(uniqueName))),
         MemoryPackDbPoolStateSerializer.Instance,
         () => new DbPoolState(),
         maxBytes: maximumNumberOfDatabases * BytesForEachDatabase);
   }

   ///<summary>Reserves a free database for <paramref name="reservationName"/>, waiting for one to be released, or for a reservation to end, for<br/>
   /// as long as <see cref="_patienceWithNoFreeDatabase"/>.</summary>
   ///<remarks>It tries before it checks the deadline, so a reservation that finds a database free never gives up, however long its thread was<br/>
   /// held up before it tried.</remarks>
   internal DbPoolDatabase ReserveDatabase(string reservationName, Guid poolId, TimeSpan reservationLength, CancellationToken cancellationToken = default)
   {
      DbPoolDatabase? reserved = null;
      var deadline = DateTime.UtcNow + _patienceWithNoFreeDatabase;

      while(!_shared.TryUpdateWhen(state => state.TryReserve(reservationName, poolId, reservationLength, _maximumNumberOfDatabases, out reserved), _ => {}, cancellationToken, TimeToWaitForAFreeDatabase(deadline, cancellationToken)))
      {
         cancellationToken.ThrowIfCancellationRequested();
         if(DateTime.UtcNow >= deadline)
            throw _shared.Read(state => new TimedOutWaitingForAFreeDatabaseException(state, _maximumNumberOfDatabases, _patienceWithNoFreeDatabase), cancellationToken);
      }

      return reserved!;
   }

   ///<summary>How long to wait for a database to be released before trying to reserve one again: until the earliest reservation ends, when its<br/>
   /// database may be reserved again, or until <paramref name="deadline"/>, whichever comes first.</summary>
   WaitTimeout TimeToWaitForAFreeDatabase(DateTime deadline, CancellationToken cancellationToken) => _shared.Read(state =>
   {
      var waitUntil = state.EarliestReservationExpiration < deadline ? state.EarliestReservationExpiration : deadline;
      var timeLeft = waitUntil - DateTime.UtcNow;
      return new WaitTimeout(timeLeft > TimeSpan.Zero ? timeLeft : TimeSpan.Zero);
   }, cancellationToken);

   internal void ReleaseReservationsFor(Guid poolId) => _shared.Update(state => state.ReleaseReservationsFor(poolId));

   ///<summary>Releases this instance's handles to the lock. The reservations stay.</summary>
   public void Dispose() => _shared.Dispose();
}
