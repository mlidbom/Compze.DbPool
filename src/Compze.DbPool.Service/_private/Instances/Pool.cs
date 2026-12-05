using Compze.DbPool.Service._private.Listening;

namespace Compze.DbPool.Service._private.Instances;

///<summary>A pool the service opened: the identity a <see cref="IDbPool"/> chose, under which the pool's databases are reserved, each for<br/>
/// <see cref="ReservationLength"/>. Forgotten when the pool is returned, after which the service knows the identity no more, so that nothing<br/>
/// can reserve under it again.</summary>
///<remarks>The connection its <see cref="ServiceClient._internal.Protocol.OpenPool"/> came over holds it open: once that ends before the pool<br/>
/// was returned, as the process that held it ends, the service takes it back. A pool of a client of version 1 of the protocol is held open<br/>
/// by no connection.</remarks>
sealed class Pool
{
   internal Pool(Guid id, TimeSpan reservationLength, DateTime openedAt)
   {
      Id = id;
      ReservationLength = reservationLength;
      OpenedAt = openedAt;
   }

   internal Guid Id { get; }
   internal TimeSpan ReservationLength { get; }

   ///<summary>When it was opened, in UTC.</summary>
   internal DateTime OpenedAt { get; }

   ///<summary>The connection that holds it open, the one it was opened over last, or null for a pool of a client of version 1 of the protocol.</summary>
   internal ConnectionOfARequest? HeldOpenBy { get; private set; }

   ///<summary>Has <paramref name="connection"/> hold it open from now on: the end of the one that held it open before takes nothing back.</summary>
   internal void HoldOpenBy(ConnectionOfARequest connection) => HeldOpenBy = connection;

   internal bool IsHeldOpenBy(ConnectionOfARequest connection) => HeldOpenBy == connection;
}
