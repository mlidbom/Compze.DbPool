using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Instances;

sealed partial class OwnedSqlInstance
{
   ///<summary>The first return of each pool whose client may make it again, as it does when the connection the return went over ends before the<br/>
   /// answer came: a return made again gets the answer to the first. So the client is told why the return was refused, though the service<br/>
   /// took the pool back for the first, and knows the pool no more.</summary>
   ///<remarks>An accepted return is soon forgotten: the return of a pool the service doesn't know is accepted too.</remarks>
   sealed class FirstReturns
   {
      ///<summary>How long the service keeps a refused return, from when it came: two minutes, longer than any return made again takes to be<br/>
      /// answered. A client makes a request again for at most 30 seconds, and the last may then wait for at most 35 seconds, as for the service<br/>
      /// to own the instance: <see cref="DbPoolServiceConfiguration.HowLongAPoolWaits"/>.</summary>
      static readonly TimeSpan HowLongARefusedOneIsKept = TimeSpan.FromMinutes(2);

      readonly Dictionary<Guid, ReturnRequest> _byPoolId = [];

      ///<summary>The first return of the pool <paramref name="poolId"/>, or null when none is kept.</summary>
      internal ReturnRequest? Of(Guid poolId) => _byPoolId.GetValueOrDefault(poolId);

      internal void Keep(Guid poolId, ReturnRequest first) => _byPoolId[poolId] = first;

      ///<summary>Forgets the accepted returns, and the refused ones that no client makes again any longer.</summary>
      internal void ForgetThoseDoneWith()
      {
         var keptSince = DateTime.UtcNow - HowLongARefusedOneIsKept;
         foreach(var (poolId, _) in _byPoolId.Where(it => IsDoneWith(it.Value)).ToList()) _byPoolId.Remove(poolId);

         bool IsDoneWith(ReturnRequest first) => first.AnswerGiven is {} answer && (answer.WhyRefused is null || first.CameAt < keptSince);
      }
   }
}
