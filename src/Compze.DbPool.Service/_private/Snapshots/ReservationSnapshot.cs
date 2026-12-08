using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Snapshots;

///<summary>The reservation of a lent <see cref="DatabaseSnapshot"/>: the pool that holds it, the process that opened that pool, and since when.</summary>
sealed class ReservationSnapshot
{
   ///<summary>The name the pool reserved the database under.</summary>
   public required string Name { get; init; }

   ///<summary>The pool that holds the database: see <see cref="PoolSnapshot.Id"/>.</summary>
   public required Guid PoolId { get; init; }

   ///<summary>The process that opened the pool, or null when its client didn't say, as clients through DbPool 0.25.0-alpha don't.</summary>
   public required ClientProcess? Holder { get; init; }

   ///<summary>When the database was reserved, in UTC.</summary>
   public required DateTime Since { get; init; }

   ///<summary>When the reservation ends, in UTC: a database its pool hasn't returned by then is retired.</summary>
   public required DateTime Until { get; init; }
}
