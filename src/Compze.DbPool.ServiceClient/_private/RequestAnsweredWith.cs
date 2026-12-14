using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.ServiceClient._private;

///<summary>A <see cref="RequestOfAPool"/> that the service answers with a <typeparamref name="TAnswer"/>: what the client's<br/>
/// <see cref="DbPoolServiceClient.Exchange{TAnswer}"/> reads the answer as.</summary>
abstract class RequestAnsweredWith<TAnswer> : RequestOfAPool where TAnswer : AnswerOfTheDbPoolService
{
   protected RequestAnsweredWith(SqlEngine engine, Guid poolId, CommitDurability durability) : base(engine, poolId, durability) {}
}
