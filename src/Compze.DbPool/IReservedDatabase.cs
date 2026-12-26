using System.Data.Common;

namespace Compze.DbPool;

///<summary>The database an <see cref="IDbPool"/> holds for one reservation name, which opens the connections to it: the pool never tells its<br/>
/// connection string. The first connection to open reserves the database.</summary>
///<remarks>A connection that it opens, and that is still open as the pool is disposed, the pool closes, and then throws, naming it: see<br/>
/// <see cref="IDbPool"/>.</remarks>
///<remarks>Two of the same reservation, whose connections open with the same settings, are equal: those of each call of<br/>
/// <see cref="IDbPool.GetDatabase(string)"/> for one name are.</remarks>
public interface IReservedDatabase
{
   ///<summary>Opens a connection to the database, from the driver's pool: reserves the database first, if no connection to it has opened before.</summary>
   DbConnection OpenConnection();

   ///<summary><see cref="OpenConnection"/>, for a caller that awaits it: while the database is reserved, or while another opening prepares it,<br/>
   /// the caller holds no thread. Through the DbPool service, a reservation is a call across the network.</summary>
   Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);

   ///<summary>Returns the reservation for another process to join, reserving the database first if necessary.<br/>
   /// Pass the result of <see cref="SharedReservation.ToString"/> to that process. Its pool can then use<br/>
   /// <see cref="IDbPool.GetDatabase(SharedReservation)"/> with the result of <see cref="SharedReservation.Parse"/>.</summary>
   ///<remarks>Dispose this database's pool once that process has disposed its pool, or has exited, however it ended: see<br/>
   /// <see cref="SharedReservation"/>.</remarks>
   SharedReservation ShareReservation();

   ///<summary><see cref="ShareReservation"/>, for a caller that awaits it.</summary>
   Task<SharedReservation> ShareReservationAsync(CancellationToken cancellationToken = default);
}

///<summary>An <see cref="IReservedDatabase"/> whose connections are the driver's <typeparamref name="TConnection"/>s. Its database's package<br/>
/// gives it the driver's settings: <c>WithConnectionSettings</c>.</summary>
public interface IReservedDatabase<TConnection> : IReservedDatabase where TConnection : DbConnection
{
   ///<inheritdoc cref="IReservedDatabase.OpenConnection"/>
   new TConnection OpenConnection();

   ///<inheritdoc cref="IReservedDatabase.OpenConnectionAsync"/>
   new Task<TConnection> OpenConnectionAsync(CancellationToken cancellationToken = default);
}
