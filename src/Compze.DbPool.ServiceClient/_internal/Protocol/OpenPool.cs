using System.Text.Json.Serialization;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>Opens a pool at the DbPool service's <see cref="RequestOfAPool.Engine"/> instance, under the identity<br/>
/// <see cref="RequestOfAPool.PoolId"/>, which the pool chose: a new one for each pool, so that no process inherits another's<br/>
/// reservations. Each of its reservations lasts <see cref="ReservationLength"/>. Opening a pool that is open already, as after an answer<br/>
/// that was lost, opens nothing more.</summary>
///<remarks>The connection the request came over holds the pool open: the client keeps it open for as long as the pool is, and the service<br/>
/// takes the pool back, as <see cref="ReturnPool"/> would, once it ends before the pool was returned. However the process that holds the<br/>
/// pool ends, the operating system ends its connections. A pool opened again over a new connection, as after an answer that was lost, is<br/>
/// held open by that one from then on.</remarks>
sealed class OpenPool : RequestAnsweredWith<PoolOpened>
{
   ///<remarks><paramref name="returnsNoSessionHoldingLocks"/> has a default, so that the request of a client of 0.21.0-alpha and earlier, which<br/>
   /// hasn't the property, is read, as false: the wire refuses a request that lacks a parameter with none.</remarks>
   [JsonConstructor]
   internal OpenPool(SqlEngine engine, Guid poolId, TimeSpan reservationLength, bool returnsNoSessionHoldingLocks = false, ClientProcess? openedBy = null,
                     CommitDurability durability = CommitDurability.AsTheServerIs)
      : base(engine, poolId, durability)
   {
      ReservationLength = reservationLength;
      ReturnsNoSessionHoldingLocks = returnsNoSessionHoldingLocks;
      OpenedBy = openedBy;
   }

   ///<summary>How long, from the service's grant, each of the pool's reservations lasts.</summary>
   public TimeSpan ReservationLength { get; }

   ///<summary>Whether the pool's client closes each connection it opened to a database, and has the server reset each session the driver<br/>
   /// keeps, before it returns the database: then no session of its holds a lock there, and the service doesn't look for one. A client of<br/>
   /// DbPool 0.21.0-alpha and earlier writes no such property, which reads as false: it handed out connection strings, so its users' sessions<br/>
   /// may.</summary>
   public bool ReturnsNoSessionHoldingLocks { get; }

   ///<summary>The process opening the pool. Clients through 0.25.0-alpha omit it.</summary>
   public ClientProcess? OpenedBy { get; }
}
