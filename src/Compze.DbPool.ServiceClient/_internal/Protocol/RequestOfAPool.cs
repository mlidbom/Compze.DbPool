namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>What a pool asks of the DbPool service: one of four operations on the pool <see cref="PoolId"/>, at the service's instance of<br/>
/// <see cref="Engine"/>. Each may be asked again, as after an answer that was lost: asking twice has the effect of asking once.</summary>
abstract class RequestOfAPool : DbPoolServiceRequest
{
   protected RequestOfAPool(SqlEngine engine, Guid poolId)
   {
      Engine = engine;
      PoolId = poolId;
   }

   public SqlEngine Engine { get; }

   public Guid PoolId { get; }
}
