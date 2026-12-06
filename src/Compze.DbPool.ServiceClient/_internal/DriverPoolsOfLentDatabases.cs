using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.ServiceClient._internal;

///<summary>This process's driver pools of connections to the databases that its pools on one engine were lent: the driver keeps a pool of<br/>
/// connections for each connection string. Each provider has one, which every pool of the provider in the process shares.</summary>
///<remarks>Once a pool returns a database, the process keeps the idle connections of the database's driver pool open while the database is<br/>
/// among the last <see cref="_returnedDatabasesKeptConnectedTo"/> it returned: so that its next borrower of the database reuses them rather<br/>
/// than logging in anew. The DbPool service empties a returned database, and lends it again, whatever idle connections stay in it. The<br/>
/// driver pools of the databases returned before those are cleared, closing their idle connections, so that each process keeps at most<br/>
/// that many databases' idle connections open, however many it borrows.</remarks>
///<remarks>How many a provider keeps depends on its engine: what a login costs the server, and whether the server's default limit of connections<br/>
/// leaves room for them in every process of a test run at once.</remarks>
abstract class DriverPoolsOfLentDatabases
{
   readonly int _returnedDatabasesKeptConnectedTo;

   ///<summary>The returned databases whose idle connections the process keeps open, the one it returned last at the end.</summary>
   readonly IThreadShared<List<ReturnedDatabase>> _keptConnectedTo = IThreadShared.New(new List<ReturnedDatabase>());

   ///<param name="returnedDatabasesKeptConnectedTo">How many of the databases the process returned last it keeps its idle connections to: none<br/>
   /// clears a database's driver pool as its pool returns it.</param>
   protected DriverPoolsOfLentDatabases(int returnedDatabasesKeptConnectedTo)
   {
      ArgumentOutOfRangeException.ThrowIfNegative(returnedDatabasesKeptConnectedTo);
      _returnedDatabasesKeptConnectedTo = returnedDatabasesKeptConnectedTo;
   }

   ///<summary>The connection string a borrower of a database gets: the one the service lent, <paramref name="lentConnectionString"/>, with the<br/>
   /// settings of the driver's pool that the provider sets for every borrower, whatever service lent it.</summary>
   internal virtual string ConnectionStringOfABorrower(string lentConnectionString) => lentConnectionString;

   ///<summary>Closes the idle connections of the driver's pool for <paramref name="connectionString"/>: a connection in use is closed once its<br/>
   /// user returns it to the pool.</summary>
   protected abstract void Clear(string connectionString);

   ///<summary>A pool of the process was lent the database of <paramref name="connectionString"/>: the idle connections the process kept to it,<br/>
   /// if any, are its borrower's to use now, and stay open.</summary>
   internal void Lent(string connectionString) => _keptConnectedTo.Locked(kept => kept.RemoveAll(it => it.ConnectionString == connectionString));

   ///<summary>A pool of the process returns the database of <paramref name="connectionString"/>: the process keeps its idle connections to it, and<br/>
   /// closes those to each database the return pushes out of the last <see cref="_returnedDatabasesKeptConnectedTo"/> it returned. For each, it<br/>
   /// first runs <paramref name="closeIdleConnectionsOfThePoolsCreator"/>, given by the creator of the pool that returned the database, then<br/>
   /// clears the driver's pool for its connection string.</summary>
   ///<remarks>A database returned again, before any pool of the process was lent it since, becomes the one returned last: so it is when a<br/>
   /// restarted service, which knows nothing of the reservations made before it, lends another pool of the process a database one held.</remarks>
   internal void Returning(string connectionString, Action<string>? closeIdleConnectionsOfThePoolsCreator)
   {
      var pushedOut = _keptConnectedTo.Locked(kept =>
      {
         kept.RemoveAll(it => it.ConnectionString == connectionString);
         kept.Add(new ReturnedDatabase(connectionString, closeIdleConnectionsOfThePoolsCreator));
         var numberPushedOut = Math.Max(0, kept.Count - _returnedDatabasesKeptConnectedTo);
         var pushed = kept.GetRange(0, numberPushedOut);
         kept.RemoveRange(0, numberPushedOut);
         return pushed;
      });
      pushedOut.ForEach(CloseIdleConnections);
   }

   void CloseIdleConnections(ReturnedDatabase database)
   {
      database.CloseIdleConnectionsOfThePoolsCreator?.Invoke(database.ConnectionString);
      Clear(database.ConnectionString);
   }

   ///<summary>A database a pool of the process returned, by the connection string its borrower got, and what the pool's creator does to close<br/>
   /// its idle connections of its own to it, if anything.</summary>
   sealed class ReturnedDatabase
   {
      internal ReturnedDatabase(string connectionString, Action<string>? closeIdleConnectionsOfThePoolsCreator)
      {
         ConnectionString = connectionString;
         CloseIdleConnectionsOfThePoolsCreator = closeIdleConnectionsOfThePoolsCreator;
      }

      internal string ConnectionString { get; }
      internal Action<string>? CloseIdleConnectionsOfThePoolsCreator { get; }
   }
}
