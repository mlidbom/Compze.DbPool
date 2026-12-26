using System.Text.Json.Serialization;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>Asks the DbPool service for the database that another pool, <see cref="SharingPoolId"/>, holds for <see cref="ReservationName"/>,<br/>
/// for the pool <see cref="RequestOfAPool.PoolId"/> to join: it stays the other pool's, whose return waits a while at the service for each<br/>
/// pool that joined it to end, and is refused when one stays open. Joining again, as after an answer that was lost, gets the same database.</summary>
///<remarks>So that a process a test starts uses the database the test reserved: <see cref="SharedReservation"/>.</remarks>
sealed class JoinReservation : RequestAnsweredWith<DatabaseReserved>
{
   [JsonConstructor]
   internal JoinReservation(SqlEngine engine, Guid poolId, Guid sharingPoolId, string reservationName, CommitDurability durability = CommitDurability.Fastest)
      : base(engine, poolId, durability)
   {
      SharingPoolId = sharingPoolId;
      ReservationName = reservationName;
   }

   ///<summary>The pool that holds the reservation, and shares it.</summary>
   public Guid SharingPoolId { get; }

   ///<summary>The name the sharing pool reserved the database for.</summary>
   public string ReservationName { get; }
}
