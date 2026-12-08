using Compze.DbPool.Service._private.Instances;

namespace Compze.DbPool.Service._private.Snapshots;

///<summary>A <see cref="PoolDatabase"/> at the moment of a <see cref="DbPoolServiceSnapshot"/>: where it is in its life, the tables it is set<br/>
/// up with, and its reservation while it is lent.</summary>
sealed class DatabaseSnapshot
{
   public required string Name { get; init; }

   public required PoolDatabaseState State { get; init; }

   ///<summary>The schema it is set up with, as the start of its hash, which tells two schemas apart: see <see cref="Instances.Schema.ShortHash"/>.<br/>
   /// Null for a database with no tables.</summary>
   public required string? Schema { get; init; }

   ///<summary>Its reservation while it is lent, else null.</summary>
   public required ReservationSnapshot? Reservation { get; init; }

   internal bool IsLent => State == PoolDatabaseState.Reserved;

   internal bool IsFree => State == PoolDatabaseState.Ready;

   ///<summary>Whether it is on its way to ready: neither lent, ready, nor retired.</summary>
   internal bool IsBecomingReady => State is not (PoolDatabaseState.Reserved or PoolDatabaseState.Ready or PoolDatabaseState.Retired);
}
