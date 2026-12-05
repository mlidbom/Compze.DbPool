using System.Text.Json.Serialization;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>Opens a pool at the DbPool service's <see cref="DbPoolServiceRequest.Engine"/> instance, under the identity<br/>
/// <see cref="DbPoolServiceRequest.PoolId"/>, which the pool chose: a new one for each pool, so that no process inherits another's<br/>
/// reservations. Each of its reservations lasts <see cref="ReservationLength"/>. Opening a pool that is open already, as after an answer<br/>
/// that was lost, opens nothing more.</summary>
///<remarks>The connection the request came over holds the pool open: the client keeps it open for as long as the pool is, and the service<br/>
/// takes the pool back, as <see cref="ReturnPool"/> would, once it ends before the pool was returned. However the process that holds the<br/>
/// pool ends, the operating system ends its connections. A pool opened again over a new connection, as after an answer that was lost, is<br/>
/// held open by that one from then on.</remarks>
sealed class OpenPool : RequestAnsweredWith<PoolOpened>
{
   [JsonConstructor]
   internal OpenPool(SqlEngine engine, Guid poolId, TimeSpan reservationLength) : base(engine, poolId) => ReservationLength = reservationLength;

   ///<summary>How long, from the service's grant, each of the pool's reservations lasts.</summary>
   public TimeSpan ReservationLength { get; }

   ///<summary>Whether the connection the request came over holds the pool open: not for a client of version 1 of the protocol, which aborts<br/>
   /// the connection once it has read the answer.</summary>
   internal bool IsHeldOpenByItsConnection => ProtocolVersion >= 2;
}
