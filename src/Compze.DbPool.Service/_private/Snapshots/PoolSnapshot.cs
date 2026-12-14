using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Snapshots;

///<summary>A <see cref="Instances.Pool"/> open at the moment of a <see cref="DbPoolServiceSnapshot"/>.</summary>
sealed class PoolSnapshot
{
   ///<summary>The identity the pool chose as it opened.</summary>
   public required Guid Id { get; init; }

   ///<summary>The process that opened it, or null when its client didn't say, as clients through DbPool 0.25.0-alpha don't.</summary>
   public required ClientProcess? OpenedBy { get; init; }

   ///<summary>When the service opened it, in UTC.</summary>
   public required DateTime OpenedAt { get; init; }

   ///<summary>How long each of its reservations lasts.</summary>
   public required TimeSpan ReservationLength { get; init; }

   ///<summary>How the commits of its databases wait for the disk, as it asked: null from a service of 0.34.0-alpha or earlier, which lends<br/>
   /// every pool's databases as their server commits.</summary>
   public CommitDurability? Durability { get; init; }

   ///<summary>How many databases are reserved for it.</summary>
   public required int DatabasesHeld { get; init; }
}
