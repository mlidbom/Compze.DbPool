using Compze.DbPool.Service._private.Listening;

namespace Compze.DbPool.Service._private.Instances;

///<summary>A pool the service opened: the identity a <see cref="IDbPool"/> chose, under which the pool's databases are reserved, each for<br/>
/// <see cref="ReservationLength"/>. Forgotten when the pool is returned, after which the service knows the identity no more, so that nothing<br/>
/// can reserve under it again.</summary>
///<remarks>The connection its <see cref="ServiceClient._internal.Protocol.OpenPool"/> came over holds it open: once that ends before the pool<br/>
/// was returned, as the process that held it ends, the service takes it back.</remarks>
sealed class Pool
{
   internal Pool(Guid id, TimeSpan reservationLength, ConnectionOfARequest heldOpenBy)
   {
      Id = id;
      ReservationLength = reservationLength;
      HeldOpenBy = heldOpenBy;
   }

   internal Guid Id { get; }
   internal TimeSpan ReservationLength { get; }

   ///<summary>The connection that holds it open: the one it was opened over last.</summary>
   internal ConnectionOfARequest HeldOpenBy { get; private set; }

   ///<summary>Has <paramref name="connection"/> hold it open from now on: the end of the one that held it open before takes nothing back.</summary>
   internal void HoldOpenBy(ConnectionOfARequest connection) => HeldOpenBy = connection;

   internal bool IsHeldOpenBy(ConnectionOfARequest connection) => HeldOpenBy == connection;
}
