using System.Data;
using System.Data.Common;
using System.Transactions;
using Compze.DbPool._internal;
using Compze.Threading.ResourceAccess;
using Compze.Threading.Tasks;

namespace Compze.DbPool.ServiceClient._internal;

///<summary>This process's driver pools of connections to the databases that its pools on one engine were lent: the driver keeps a pool of<br/>
/// connections for each connection string, so a database has one for each set of <see cref="ConnectionSettings"/> its connections opened with.<br/>
/// Each provider has one of these, which every pool of the provider in the process shares.</summary>
///<remarks>Before a pool returns a database, the process has the server reset each session of the driver's pools on it that a connection opened<br/>
/// since the last reset: closing a pooled connection leaves its session to the driver as it was, with a transaction begun in SQL, and a lock<br/>
/// the session took, such as an application lock or an advisory lock. The driver resets a session as it hands it out again, with its first<br/>
/// command. So the process opens connections from the pool, holding each, until it has had back each such session, and runs a statement on<br/>
/// each: about a round trip each. A session the driver no longer has, as one the server ended, it gives up on once the driver has handed out<br/>
/// every idle session: see <see cref="ResetEachSessionUsedSinceTheLastReset"/>.</remarks>
///<remarks>Once a pool returns a database, the process keeps the idle connections of the database's driver pools open while the database is<br/>
/// among the last <see cref="_returnedDatabasesKeptConnectedTo"/> it returned: so that its next borrower of the database reuses them rather<br/>
/// than logging in anew. The DbPool service empties a returned database, and lends it again, whatever idle connections stay in it. The<br/>
/// driver pools of the databases returned before those are cleared, closing their idle connections, so that each process keeps at most<br/>
/// that many databases' idle connections open, however many it borrows. A database that is pushed out at once, when none are kept, needs no<br/>
/// reset: clearing its pools ends its sessions.</remarks>
///<remarks>How many a provider keeps depends on its engine: what a login costs the server, and whether the server's limit of connections<br/>
/// leaves room for them in every process of a test run at once.</remarks>
sealed partial class DriverPoolsOfLentDatabases<TConnection> where TConnection : DbConnection
{
   readonly int _returnedDatabasesKeptConnectedTo;

   ///<summary>The driver whose pools these are.</summary>
   internal Driver<TConnection> Driver { get; }

   readonly IThreadShared<DatabasesConnectedTo> _databases = IThreadShared.New(new DatabasesConnectedTo());

   ///<param name="driver">The driver whose pools these are.</param>
   ///<param name="returnedDatabasesKeptConnectedTo">How many of the databases the process returned last it keeps its idle connections to: none<br/>
   /// clears a database's driver pools as its pool returns it.</param>
   internal DriverPoolsOfLentDatabases(Driver<TConnection> driver, int returnedDatabasesKeptConnectedTo)
   {
      ArgumentOutOfRangeException.ThrowIfNegative(returnedDatabasesKeptConnectedTo);
      Driver = driver;
      _returnedDatabasesKeptConnectedTo = returnedDatabasesKeptConnectedTo;
   }

   ///<summary>A pool of the process was lent the database of <paramref name="databasesConnectionString"/>: the idle connections the process kept<br/>
   /// to it, if any, are its borrower's to use now, and stay open, once the driver has checked them: the server may have ended a session<br/>
   /// meanwhile, as an administrator, or another process's borrower of the database, may. See<br/>
   /// <see cref="Driver{TConnection}.SessionsLeftOnceThoseKeptAreChecked"/>.</summary>
   internal void Lent(string databasesConnectionString)
   {
      foreach(var (connectionString, kept) in _databases.Locked(it => it.Lent(databasesConnectionString)))
         SessionsChecked(databasesConnectionString, connectionString, Driver.SessionsLeftOnceThoseKeptAreChecked(connectionString, kept));
   }

   ///<summary><see cref="Lent"/>, for a caller that awaits it: no thread waits while the driver checks the sessions kept.</summary>
   internal async Task LentAsync(string databasesConnectionString, CancellationToken cancellationToken)
   {
      foreach(var (connectionString, kept) in _databases.Locked(it => it.Lent(databasesConnectionString)))
         SessionsChecked(databasesConnectionString, connectionString, await Driver.SessionsLeftOnceThoseKeptAreCheckedAsync(connectionString, kept, cancellationToken).caf());
   }

   ///<summary>The sessions of the driver pool for <paramref name="connectionString"/> left once those kept were checked are <paramref name="left"/>.</summary>
   void SessionsChecked(string databasesConnectionString, string connectionString, IReadOnlySet<string> left) =>
      _databases.Locked(it => it.Of(databasesConnectionString).DriverPoolFor(connectionString).Reset(left));

   ///<summary><paramref name="connection"/> to the database of <paramref name="databasesConnectionString"/>, with the connection string<br/>
   /// <paramref name="connectionString"/>, has opened: its session, if pooled, is reset before the database is returned.</summary>
   internal void Opened(string databasesConnectionString, string connectionString, TConnection connection)
   {
      if(!Driver.IsPooled(connectionString)) return;
      var session = Driver.SessionOf(connection);
      _databases.Locked(it => it.Of(databasesConnectionString).DriverPoolFor(connectionString).Used(session));
   }

   ///<summary>The names of the databases the process returned whose idle connections it keeps, the one it returned last at the end: a<br/>
   /// reservation names them to the DbPool service, which lends one of them first (<see cref="Protocol.ReserveDatabase"/>).</summary>
   internal IReadOnlyList<string> NamesOfTheDatabasesKept => _databases.Locked(it => it.NamesOfTheDatabasesKept());

   ///<summary>A pool of the process returns the database <paramref name="databaseName"/>, of <paramref name="databasesConnectionString"/>: the<br/>
   /// process keeps its idle connections to it, reset, and closes those to each database the return pushes out of the last<br/>
   /// <see cref="_returnedDatabasesKeptConnectedTo"/> it returned, clearing the database's driver pools.</summary>
   ///<remarks>A database returned again, before any pool of the process was lent it since, becomes the one returned last: so it is when a<br/>
   /// restarted service, which knows nothing of the reservations made before it, lends another pool of the process a database one held.</remarks>
   internal void Returning(string databaseName, string databasesConnectionString)
   {
      var (driverPoolsToClear, toReset) = _databases.Locked(it => it.Returning(databaseName, databasesConnectionString, _returnedDatabasesKeptConnectedTo));
      foreach(var connectionString in driverPoolsToClear) Driver.ClearPool(connectionString);
      foreach(var (connectionString, sessions) in toReset)
      {
         var knownAfterwards = ResetEachSessionUsedSinceTheLastReset(connectionString, sessions);
         _databases.Locked(it => it.Of(databasesConnectionString).DriverPoolFor(connectionString).Reset(knownAfterwards));
      }
   }

   ///<summary>A pool of the process returns the database of <paramref name="databasesConnectionString"/>, which it held past the end of its<br/>
   /// reservation: the service retires it, and drops it once no connection to it is open, so the process clears its driver pools rather than<br/>
   /// keep its idle connections, which would keep the drop waiting.</summary>
   internal void ReturningRetired(string databasesConnectionString)
   {
      foreach(var connectionString in _databases.Locked(it => it.Retired(databasesConnectionString))) Driver.ClearPool(connectionString);
   }

   ///<summary>Has the server reset each session of <paramref name="sessions"/> used since the last reset that the driver still keeps in its pool<br/>
   /// for <paramref name="connectionString"/>: returns the sessions the pool may keep afterwards.</summary>
   ///<remarks>A driver hands out its idle sessions before it opens new ones, but not always all of them first. A session the server ended while it<br/>
   /// sat idle in the pool, SqlClient and MySqlConnector replace with a new one as they come to it, before handing out the idle ones after it;<br/>
   /// Npgsql hands it out as it is, fails its first statement, and clears its pool. So the reset doesn't stop at a new session: it opens<br/>
   /// connections, holding each, until it has had back each session used since the last reset, or has opened one more than the sessions the<br/>
   /// pool may keep, or as many as the driver's pool holds at most (<see cref="Driver{TConnection}.MostSessionsInThePoolOf"/>). The driver has<br/>
   /// handed out every idle session by then, and those it never handed out had ended, or the driver had discarded them, as one whose command<br/>
   /// was cancelled. Opening one more than the pool holds would wait for it, and fail.</remarks>
   ///<remarks>Outside any ambient transaction, which would have the driver give it sessions of the transaction's own.</remarks>
   IReadOnlySet<string> ResetEachSessionUsedSinceTheLastReset(string connectionString, SessionsOfADriverPool sessions)
   {
      using var noAmbientTransaction = new TransactionScope(TransactionScopeOption.Suppress);
      var toReset = sessions.UsedSinceTheLastReset.ToHashSet();
      var mayBeInThePool = sessions.Known.ToHashSet();
      var mostConnectionsToOpen = Math.Min(mayBeInThePool.Count + 1, Driver.MostSessionsInThePoolOf(connectionString));
      var held = new List<(TConnection Connection, string Session)>();
      try
      {
         while(toReset.Count > 0 && held.Count < mostConnectionsToOpen)
         {
            var connection = Driver.NewConnection(connectionString);
            connection.Open();
            var session = Driver.SessionOf(connection);
            held.Add((connection, session));
            mayBeInThePool.Add(session);
            if(toReset.Remove(session) && !Driver.TryToResetTheSessionOf(connection)) mayBeInThePool.Remove(session);
         }

         return toReset.Count == 0
                   ? mayBeInThePool
                   : held.Where(it => it.Connection.State == ConnectionState.Open).Select(it => it.Session).ToHashSet(); //The driver has no other session left.
      }
      finally
      {
         held.ForEach(it => it.Connection.Dispose());
      }
   }
}
