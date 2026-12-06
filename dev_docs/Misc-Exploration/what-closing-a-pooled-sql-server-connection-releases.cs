#:package Microsoft.Data.SqlClient@6.1.3
#:property NuGetAuditMode=direct

// Does closing a pooled SqlClient connection release the locks its session holds? Against this machine's default SQL Server
// instance, Windows authentication, in tempdb: dotnet run --file what-closing-a-pooled-sql-server-connection-releases.cs
//
// Found 2026-12-06, SQL Server 2025 and SqlClient 6.1.3, for the decision that DbPool hands out connections rather than connection
// strings and resets each kept session before it returns a database (topic 9bc2c8a25cdc48ed8b4be32034fa0cab):
//
// | What the session held                                      | After Close()                  | After the pool hands the session out again and it runs a command |
// |------------------------------------------------------------|--------------------------------|-------------------------------------------------------------------|
// | A: an application lock owned by the session                | still held: another session can't take it | released                                              |
// | B: a SqlTransaction with an insert                         | rolled back, its locks released | -                                                                |
// | C: a transaction begun in T-SQL (BEGIN TRAN) with an insert | still open, its locks still held | rolled back, its locks released                                 |
// | D: A, then the pool cleared (ClearAllPools)                | the session is gone, and its lock with it | -                                                      |
//
// The reuse sends sp_reset_connection with the first command. In D, the "locks" counted after the session is gone are another
// session's, which got the same session id.
using Microsoft.Data.SqlClient;

const string server = "Server=.;Integrated Security=true;TrustServerCertificate=true;Database=tempdb";
var pooled = server + ";Application Name=probe-pooled;Pooling=true";
var observer = server + ";Application Name=probe-observer;Pooling=false";

Exec(observer, "IF OBJECT_ID('dbo.probe_close_locks') IS NULL CREATE TABLE dbo.probe_close_locks (id int)");

Console.WriteLine("== A: a session-owned application lock, then Close() without releasing it");
int spid;
using(var connection = new SqlConnection(pooled))
{
   connection.Open();
   spid = Scalar(connection, "SELECT @@SPID");
   Console.WriteLine($"sp_getapplock(Session) result: {Scalar(connection, "DECLARE @r int; EXEC @r = sp_getapplock @Resource='probe-close-lock', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=0; SELECT @r")}");
   connection.Close();
}
Report("after Close", spid);
Console.WriteLine($"another session takes the same lock (0 = got it, -1 = timed out): {ScalarOn(observer, "DECLARE @r int; EXEC @r = sp_getapplock @Resource='probe-close-lock', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=0; SELECT @r")}");
using(var reused = new SqlConnection(pooled))
{
   reused.Open();
   var reusedSpid = Scalar(reused, "SELECT @@SPID");
   Console.WriteLine($"reopened from the pool: spid {reusedSpid} ({(reusedSpid == spid ? "same session" : "another session")})");
   Report("after reuse (sp_reset_connection sent with the first command)", spid);
}
SqlConnection.ClearAllPools();

Console.WriteLine();
Console.WriteLine("== B: a SqlTransaction with an insert, then Close() without commit or rollback");
using(var connection = new SqlConnection(pooled))
{
   connection.Open();
   spid = Scalar(connection, "SELECT @@SPID");
   var transaction = connection.BeginTransaction();
   using(var insert = new SqlCommand("INSERT INTO dbo.probe_close_locks VALUES (1)", connection, transaction)) insert.ExecuteNonQuery();
   Report("before Close", spid);
   connection.Close();
}
Report("after Close", spid);
SqlConnection.ClearAllPools();

Console.WriteLine();
Console.WriteLine("== C: BEGIN TRAN in T-SQL with an insert, then Close()");
using(var connection = new SqlConnection(pooled))
{
   connection.Open();
   spid = Scalar(connection, "SELECT @@SPID");
   Exec(connection, "BEGIN TRAN; INSERT INTO dbo.probe_close_locks VALUES (2)");
   Report("before Close", spid);
   connection.Close();
}
Report("after Close", spid);
using(var reused = new SqlConnection(pooled))
{
   reused.Open();
   var reusedSpid = Scalar(reused, "SELECT @@SPID");
   Console.WriteLine($"reopened from the pool: spid {reusedSpid} ({(reusedSpid == spid ? "same session" : "another session")})");
   Report("after reuse (sp_reset_connection sent with the first command)", spid);
}
SqlConnection.ClearAllPools();

Console.WriteLine();
Console.WriteLine("== D: a session-owned application lock, then Close() and ClearAllPools()");
using(var connection = new SqlConnection(pooled))
{
   connection.Open();
   spid = Scalar(connection, "SELECT @@SPID");
   Scalar(connection, "DECLARE @r int; EXEC @r = sp_getapplock @Resource='probe-close-lock', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=0; SELECT @r");
   connection.Close();
}
SqlConnection.ClearAllPools();
Thread.Sleep(500);
Report("after Close and ClearAllPools", spid);

Exec(observer, "DROP TABLE dbo.probe_close_locks");
return;

void Report(string when, int sessionId)
{
   using var connection = new SqlConnection(observer);
   connection.Open();
   var sessionExists = Scalar(connection, $"SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE session_id = {sessionId} AND program_name = 'probe-pooled'");
   var openTransactions = sessionExists == 0 ? 0 : Scalar(connection, $"SELECT open_transaction_count FROM sys.dm_exec_sessions WHERE session_id = {sessionId}");
   var locks = Scalar(connection, $"SELECT COUNT(*) FROM sys.dm_tran_locks WHERE request_session_id = {sessionId} AND NOT (resource_type = 'DATABASE' AND request_mode = 'S')");
   var applicationLocks = Scalar(connection, $"SELECT COUNT(*) FROM sys.dm_tran_locks WHERE request_session_id = {sessionId} AND resource_type = 'APPLICATION'");
   Console.WriteLine($"{when}: session {(sessionExists == 1 ? "exists" : "is gone")}, open transactions {openTransactions}, locks other than the database's shared lock {locks}, of them application locks {applicationLocks}");
}

static int Scalar(SqlConnection connection, string sql)
{
   using var command = new SqlCommand(sql, connection);
   return Convert.ToInt32(command.ExecuteScalar());
}

static int ScalarOn(string connectionString, string sql)
{
   using var connection = new SqlConnection(connectionString);
   connection.Open();
   return Scalar(connection, sql);
}

static void Exec(object target, string sql)
{
   if(target is string connectionString)
   {
      using var connection = new SqlConnection(connectionString);
      connection.Open();
      Exec(connection, sql);
      return;
   }
   using var command = new SqlCommand(sql, (SqlConnection)target);
   command.ExecuteNonQuery();
}
