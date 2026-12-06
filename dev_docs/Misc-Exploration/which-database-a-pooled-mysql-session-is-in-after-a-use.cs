#:package MySqlConnector@2.6.1
#:property NuGetAuditMode=direct

// Which database is a pooled MySqlConnector session in once a statement switched it into another with USE, and its connection went
// back to the pool? Against the server the COMPOSABLE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING environment variable names, in a
// database of its own: dotnet run --file which-database-a-pooled-mysql-session-is-in-after-a-use.cs
//
// A pooled connection to the master connection string's database switches into the database with USE and is closed into the pool.
// The server's process list then shows which database the idle session is in, right away and a second later, and again once the
// connection is opened from the pool again.
//
// Found 2026-12-07, against threadripper's MySQL 9.7 with MySqlConnector 2.6.1, for the DbPool service's work in a database on a
// pooled session to the master database (topic fc52939e4eb94b79b2391f3f05627098):
//
// - While open, after USE: the connection's Database is the database, as the process list's is.
// - Closed into the pool, and a second later: the idle session is still in the database. A count of the sessions in the database,
//   as the service's drop of a retired database makes, counts it.
// - Opened from the pool again: the same session, which the driver's reset took back to the connection string's database.
//
// So a session the service switches into a database is switched back out before its connection goes back to the pool.
using MySqlConnector;

var master = new MySqlConnectionStringBuilder(Environment.GetEnvironmentVariable("COMPOSABLE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")
                                              ?? "Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;")
             {
                Pooling = true,
                ConnectionReset = true,
                ApplicationName = "which-database-a-pooled-session-is-in"
             };
const string Database = "which_database_a_pooled_session_is_in";

await using(var observer = new MySqlConnection(new MySqlConnectionStringBuilder(master.ConnectionString) { Pooling = false }.ConnectionString))
{
   await observer.OpenAsync();
   await ExecuteAsync(observer, $"DROP DATABASE IF EXISTS {Database}; CREATE DATABASE {Database}");

   long session;
   await using(var pooled = new MySqlConnection(master.ConnectionString))
   {
      await pooled.OpenAsync();
      session = pooled.ServerThread;
      await ExecuteAsync(pooled, $"USE {Database}");
      Console.WriteLine($"While open, after USE: the connection's Database is '{pooled.Database}', the process list's '{await DatabaseOfAsync(observer, session)}'");
   }

   Console.WriteLine($"Closed into the pool: '{await DatabaseOfAsync(observer, session)}'");
   await Task.Delay(TimeSpan.FromSeconds(1));
   Console.WriteLine($"A second later: '{await DatabaseOfAsync(observer, session)}'");

   await using(var again = new MySqlConnection(master.ConnectionString))
   {
      await again.OpenAsync();
      Console.WriteLine($"Opened from the pool again, session {(again.ServerThread == session ? "the same" : "another")}: the connection's Database is '{again.Database}', the process list's '{await DatabaseOfAsync(observer, again.ServerThread)}'");
   }

   await ExecuteAsync(observer, $"DROP DATABASE IF EXISTS {Database}");
}

MySqlConnection.ClearAllPools();
return;

static async Task ExecuteAsync(MySqlConnection connection, string sql)
{
   await using var command = new MySqlCommand(sql, connection);
   await command.ExecuteNonQueryAsync();
}

static async Task<string> DatabaseOfAsync(MySqlConnection observer, long session)
{
   await using var command = new MySqlCommand($"SELECT COALESCE(DB, '(none)') FROM information_schema.PROCESSLIST WHERE ID = {session}", observer);
   return await command.ExecuteScalarAsync() as string ?? "(no such session)";
}
