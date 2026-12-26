using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Instances;

///<summary>A pool the service opened: the identity a <see cref="IDbPool"/> chose, under which the pool's databases are reserved, each for<br/>
/// <see cref="ReservationLength"/>. Forgotten when the pool is returned, after which the service knows the identity no more, so that nothing<br/>
/// can reserve under it again.</summary>
///<remarks>The connection its <see cref="ServiceClient._internal.Protocol.OpenPool"/> came over holds it open: once that ends before the pool<br/>
/// was returned, as the process that held it ends, the service takes it back.</remarks>
sealed class Pool
{
   internal Pool(OpenPool request, ConnectionOfARequest heldOpenBy)
   {
      Id = request.PoolId;
      Durability = request.Durability;
      ReservationLength = request.ReservationLength;
      ReturnsNoSessionHoldingLocks = request.ReturnsNoSessionHoldingLocks;
      OpenedBy = request.OpenedBy;
      HeldOpenBy = heldOpenBy;
      ItsProcessRuns = WhereItsProcessRuns(request.OpenedBy, heldOpenBy);
   }

   internal Guid Id { get; }

   ///<summary>How the commits of its databases wait for the disk, as the pool asked.</summary>
   internal CommitDurability Durability { get; }

   internal ClientProcess? OpenedBy { get; }

   ///<summary>When the service received the request that opened it, in UTC.</summary>
   internal DateTime OpenedAt { get; } = DateTime.UtcNow;

   ///<summary>Where the process that opened it runs, which decides the login it is lent: on Windows on this machine when its client says it<br/>
   /// runs on Windows on a machine of this one's name, and the connection it was opened over came from this machine.</summary>
   internal WhereTheBorrowerRuns ItsProcessRuns { get; }

   internal TimeSpan ReservationLength { get; }

   ///<summary>Whether its client closes each connection it opened to a database, and has the server reset each session its driver keeps,<br/>
   /// before returning the database, so that the service needn't look for a session holding locks in it: see<br/>
   /// <see cref="ServiceClient._internal.Protocol.OpenPool.ReturnsNoSessionHoldingLocks"/>.</summary>
   internal bool ReturnsNoSessionHoldingLocks { get; }

   ///<summary>The databases of other pools that it joined, which it uses until it is returned: each by its id, and the pool that holds it, as<br/>
   /// what it joined is that pool's reservation, and the service lends the database to others afterwards.</summary>
   readonly HashSet<(long DatabaseId, Guid? HeldBy)> _joined = [];

   ///<summary>Has it use <paramref name="reserved"/>, another pool's, too.</summary>
   internal void Join(PoolDatabase reserved) => _joined.Add((reserved.Id, reserved.PoolId));

   ///<summary>Whether it joined the reservation <paramref name="reserved"/> is held for.</summary>
   internal bool HasJoined(PoolDatabase reserved) => _joined.Contains((reserved.Id, reserved.PoolId));

   ///<summary>Whether its process may use <paramref name="database"/>, another pool's, as it joined a reservation of it: the one it is held for<br/>
   /// now, or an earlier one, which was returned while this pool stayed open.</summary>
   internal bool MayUseAsItJoined(PoolDatabase database) => _joined.Any(it => it.DatabaseId == database.Id);

   ///<summary>When its return came, in UTC, or null before it has.</summary>
   DateTime? _returnCameAt;

   ///<summary>Whether its return has come, and waits for the pools that joined its databases to end: it reserves and joins nothing more, and<br/>
   /// nothing joins its databases.</summary>
   internal bool IsBeingReturned => _returnCameAt != null;

   internal void BeginItsReturn() => _returnCameAt ??= DateTime.UtcNow;

   ///<summary>Whether the reservation of <paramref name="reserved"/>, one of its databases, ended before the pool was done with it: by now, or by<br/>
   /// when its return came, however long that waits.</summary>
   internal bool HeldPastItsReservation(PoolDatabase reserved) => reserved.ReservationHasEndedAt(_returnCameAt ?? DateTime.UtcNow);

   ///<summary>The connection that holds it open: the one it was opened over last.</summary>
   internal ConnectionOfARequest HeldOpenBy { get; private set; }

   ///<summary>Has <paramref name="connection"/> hold it open from now on: the end of the one that held it open before takes nothing back.</summary>
   internal void HoldOpenBy(ConnectionOfARequest connection) => HeldOpenBy = connection;

   internal bool IsHeldOpenBy(ConnectionOfARequest connection) => HeldOpenBy == connection;

   ///<summary>The pool as a snapshot of the service shows it, holding <paramref name="databasesHeld"/> databases.</summary>
   internal PoolSnapshot Snapshot(int databasesHeld) => new()
   {
      Id = Id,
      OpenedBy = OpenedBy,
      OpenedAt = OpenedAt,
      ReservationLength = ReservationLength,
      Durability = Durability,
      DatabasesHeld = databasesHeld
   };

   ///<summary>Where the process that <paramref name="openedBy"/> describes runs, as <see cref="ItsProcessRuns"/> says: its client's word alone<br/>
   /// could be wrong where a process on another machine reaches the service through a proxy on this one, and the connection alone where a<br/>
   /// process on this machine runs in a Linux container or WSL, whose connections to Windows can come from Windows' own addresses.</summary>
   static WhereTheBorrowerRuns WhereItsProcessRuns(ClientProcess? openedBy, ConnectionOfARequest openedOver) =>
      openedBy is { RunsOnWindows: true } process && process.MachineName.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) && openedOver.ComesFromThisMachine
         ? WhereTheBorrowerRuns.OnWindowsOnThisMachine
         : WhereTheBorrowerRuns.ElsewhereOrUnknown;
}
