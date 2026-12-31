using Compze.DbPool.ServiceClient._private.Protocol;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>What a pool asks of the DbPool service: one of four operations on the pool <see cref="PoolId"/>, at the service's instance of<br/>
/// <see cref="Engine"/> whose commits can be <see cref="Durability"/>. Each may be asked again, as after an answer that was lost: asking<br/>
/// twice has the effect of asking once.</summary>
abstract class RequestOfAPool : DbPoolServiceRequest
{
   protected RequestOfAPool(SqlEngine engine, Guid poolId, CommitDurability durability)
   {
      Engine = engine;
      PoolId = poolId;
      Durability = durability;
   }

   public SqlEngine Engine { get; }

   public Guid PoolId { get; }

   ///<summary>How the commits of the pool's databases wait for the disk, as the pool asked when it was created: each request of the pool names<br/>
   /// it, as it names the <see cref="Engine"/>, so that the service answers it at the instance that lends the pool's databases. A client<br/>
   /// through 0.34.0-alpha writes no such property, which reads as <see cref="CommitDurability.Fastest"/>, the default, as does the one a<br/>
   /// client of 0.35.0-alpha writes for its default: see <see cref="CommitDurabilityOnTheWire"/>.</summary>
   public CommitDurability Durability { get; }
}
