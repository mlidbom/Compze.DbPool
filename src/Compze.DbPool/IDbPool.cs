using System.Data.Common;

namespace Compze.DbPool;

///<summary>A pool of empty databases for tests: each reservation name gets a database of its own, which the pool reserves as the first<br/>
/// connection to it opens, and holds until it is disposed, when it returns its databases for other pools to reserve and empty again. The<br/>
/// pool never tells a connection string: the <see cref="IReservedDatabase"/> of a name opens the connections to its database.</summary>
///<remarks>The databases come from the DbPool service that the test project's build property<br/>
/// <c>CompzeDbPoolService</c> names, such as <c>192.168.0.11:7531</c>, else the one on this machine, at port 7531, which the pools of every<br/>
/// machine using it share.</remarks>
///<remarks>A reservation lasts the pool's reservation length, counted from the first connection opened to its database, and for that long no<br/>
/// other pool takes the database. Once it has passed, another pool may reserve the database and empty it, even while it is still in use, so<br/>
/// <see cref="IDisposable.Dispose"/> throws if the pool still held it. So a reservation should last longer than the pool is used, and be short<br/>
/// enough that the databases of a pool that is never disposed soon come back to the other pools.</remarks>
///<remarks><see cref="IDisposable.Dispose"/> closes each connection the pool opened that is still open, and throws, naming them, once it has<br/>
/// returned the databases. Before it returns a database, it has the server reset each session the driver keeps in its pool, so that no<br/>
/// session of this process holds a lock in a database another pool is lent: closing a pooled connection leaves its session to the driver,<br/>
/// as it was, with a transaction begun in SQL and the locks it took.</remarks>
public interface IDbPool : IDisposable
{
   ///<summary>Declares <paramref name="statements"/>, which create tables that the users of the database reserved for<br/>
   /// <paramref name="reservationName"/> leave to the pool, to the schema the pool sets the database up with as it reserves it.<br/>
   /// Statements declared before are declared once. Once the database is reserved, its schema can't change: statements it lacks throw.</summary>
   void DeclareSchema(string reservationName, IReadOnlyList<string> statements);

   ///<summary>Returns a handle to the database for <paramref name="reservationName"/> without reserving it.<br/>
   /// Opening the first connection or calling <see cref="IReservedDatabase.ShareReservation"/> reserves the database<br/>
   /// and prepares it with the schema declared by <see cref="DeclareSchema"/>, if any.</summary>
   ///<remarks>The first opening for a name reserves and resets its database without holding the pool's lock, so openings for other names<br/>
   /// don't wait for it: a reset can take seconds on a busy server. Openings for the same name wait until its database is ready.</remarks>
   IReservedDatabase GetDatabase(string reservationName);

   ///<summary>Returns a handle to the database another process shares through <paramref name="sharedReservation"/>.<br/>
   /// This pool joins the reservation when it opens its first connection to the database.<br/>
   /// Dispose this pool before the pool that shared the reservation, unless this process ends first: see <see cref="SharedReservation"/>.</summary>
   IReservedDatabase GetDatabase(SharedReservation sharedReservation);
}

///<summary>An <see cref="IDbPool"/> whose databases open the connections of the driver <typeparamref name="TConnection"/>, such as<br/>
/// <c>SqlConnection</c>, as the database's package creates it: <c>IDbPool.NewMsSql()</c>.</summary>
public interface IDbPool<TConnection> : IDbPool where TConnection : DbConnection
{
   ///<inheritdoc cref="IDbPool.GetDatabase(string)"/>
   new IReservedDatabase<TConnection> GetDatabase(string reservationName);

   ///<inheritdoc cref="IDbPool.GetDatabase(SharedReservation)"/>
   new IReservedDatabase<TConnection> GetDatabase(SharedReservation sharedReservation);
}
