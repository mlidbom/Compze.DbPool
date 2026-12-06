using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Tests.Reservations;

///<summary>Nineteen pools of the process are each lent a server database of their own, whose borrower opens two connections at once and closes<br/>
/// them, back into the driver's pool. Then the pools return the databases one after another. A process keeps its idle connections to the 16<br/>
/// SQL Server databases it returned last, for its next borrower of one to reuse, and to no PostgreSQL or MySQL database: their servers'<br/>
/// default limits of connections, 100 and 151, leave no room for them.</summary>
///<remarks>Alone in the process, so that no other specification's return pushes a database out of the 16 it returned last.</remarks>
[Collection(nameof(NonParallelCollection))]
public class After_a_process_returns_nineteen_server_databases_one_after_another : DbPoolTestBase
{
   const int SqlServerDatabasesAProcessKeepsConnectedTo = 16;
   const int ConnectionsOfEachBorrower = 2;

   readonly List<DatabaseOfABorrower> _returned = [];
   DbConnection _observer = null!;

   protected override async Task InitializeAsyncInternal()
   {
      _observer = CreateConnection(await Pool.ConnectionStringForAsync("observes the server's connections"));
      await _observer.OpenAsync(TestContext.Current.CancellationToken);
      var pools = Enumerable.Range(0, SqlServerDatabasesAProcessKeepsConnectedTo + 3).Select(_ => CreatePool()).ToList();
      foreach(var pool in pools) _returned.Add(await DatabaseOfABorrower.WhoOpenedConnectionsAndClosedThemAsync(await pool.ConnectionStringForAsync("returned one after another")));
      pools.ForEach(it => it.Dispose());
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_observer is {} observer) await observer.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   [PCT] public async Task its_idle_connections_stay_open_to_the_16_SQL_Server_databases_it_returned_last_and_to_no_PostgreSQL_or_MySQL_database() =>
      (await TheBorrowersConnectionsStillOpenInEachDatabaseOnceTheServerHasSeenTheOthersCloseAsync()).Must().SequenceEqual(TheBorrowersConnectionsTheProcessKeepsOpenInEachDatabase);

   ///<summary>For each database, in the order the pools returned them: its name, and how many of its borrower's connections the process keeps open.</summary>
   IReadOnlyList<string> TheBorrowersConnectionsTheProcessKeepsOpenInEachDatabase =>
   [
      .._returned.Select((database, returnedAs) => database.WithConnectionsStillOpen(
                                                      TestEnv.SqlLayer == SqlLayer.MsSql && returnedAs >= _returned.Count - SqlServerDatabasesAProcessKeepsConnectedTo
                                                         ? ConnectionsOfEachBorrower
                                                         : 0))
   ];

   ///<summary>The driver closes the socket of a connection it closes: the server sees the connection end a little later.</summary>
   async Task<IReadOnlyList<string>> TheBorrowersConnectionsStillOpenInEachDatabaseOnceTheServerHasSeenTheOthersCloseAsync()
   {
      var patience = Stopwatch.StartNew();
      var stillOpen = TheBorrowersConnectionsStillOpenInEachDatabase();
      while(!stillOpen.SequenceEqual(TheBorrowersConnectionsTheProcessKeepsOpenInEachDatabase) && patience.Elapsed < TimeSpan.FromSeconds(5))
      {
         await Task.Delay(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
         stillOpen = TheBorrowersConnectionsStillOpenInEachDatabase();
      }

      return stillOpen;
   }

   IReadOnlyList<string> TheBorrowersConnectionsStillOpenInEachDatabase() =>
      [.._returned.Select(database => database.WithConnectionsStillOpen(database.ConnectionsOfTheBorrower.Count(ConnectionsTo(database.Name, _observer).Contains)))];

   static HashSet<string> ConnectionsTo(string database, DbConnection observer)
   {
      using var command = observer.CreateCommand();
      command.CommandText = TestEnv.SqlLayer switch
      {
         SqlLayer.PgSql => "SELECT pid FROM pg_stat_activity WHERE datname = @database AND backend_type = 'client backend'",
         SqlLayer.MySql => "SELECT PROCESSLIST_ID FROM performance_schema.threads WHERE PROCESSLIST_DB = @database AND TYPE = 'FOREGROUND'",
         SqlLayer.MsSql => """
            SELECT c.connection_id FROM sys.dm_exec_sessions s JOIN sys.dm_exec_connections c ON s.session_id = c.session_id
            WHERE s.is_user_process = 1 AND s.database_id = DB_ID(@database)
            """,
         _ => throw new ArgumentOutOfRangeException()
      };
      var parameter = command.CreateParameter();
      parameter.ParameterName = "@database";
      parameter.Value = database;
      command.Parameters.Add(parameter);
      using var reader = command.ExecuteReader();
      var identities = new HashSet<string>();
      while(reader.Read()) identities.Add(Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!);
      return identities;
   }

   ///<summary>A database a pool was lent, and the connections its borrower opened at once, as the server identifies them.</summary>
   sealed class DatabaseOfABorrower
   {
      DatabaseOfABorrower(string name, IReadOnlyList<string> connectionsOfTheBorrower)
      {
         Name = name;
         ConnectionsOfTheBorrower = connectionsOfTheBorrower;
      }

      internal string Name { get; }
      internal IReadOnlyList<string> ConnectionsOfTheBorrower { get; }

      internal string WithConnectionsStillOpen(int connections) => $"{Name}: {connections} of its borrower's connections open";

      ///<summary>Opens <see cref="ConnectionsOfEachBorrower"/> connections at once with <paramref name="connectionString"/>, as a consumer of a<br/>
      /// pool does, and closes them, back into the driver's pool.</summary>
      internal static async Task<DatabaseOfABorrower> WhoOpenedConnectionsAndClosedThemAsync(string connectionString)
      {
         var connections = Enumerable.Range(0, ConnectionsOfEachBorrower).Select(_ => CreateConnection(connectionString)).ToList();
         try
         {
            foreach(var connection in connections) await connection.OpenAsync(TestContext.Current.CancellationToken);
            return new DatabaseOfABorrower(connections[0].Database, [..connections.Select(IdentityOf)]);
         }
         finally
         {
            foreach(var connection in connections) await connection.DisposeAsync();
         }
      }

      static string IdentityOf(DbConnection connection)
      {
         using var command = connection.CreateCommand();
         command.CommandText = TestEnv.SqlLayer switch
         {
            SqlLayer.PgSql => "SELECT pg_backend_pid()",
            SqlLayer.MySql => "SELECT CONNECTION_ID()",
            SqlLayer.MsSql => "SELECT connection_id FROM sys.dm_exec_connections WHERE session_id = @@SPID",
            _ => throw new ArgumentOutOfRangeException()
         };
         return Convert.ToString(command.ExecuteScalar(), CultureInfo.InvariantCulture)!;
      }
   }
}
