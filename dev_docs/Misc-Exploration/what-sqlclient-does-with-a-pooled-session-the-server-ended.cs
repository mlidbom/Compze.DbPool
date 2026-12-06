#:package Microsoft.Data.SqlClient@6.1.3
#:property NuGetAuditMode=direct

// What does SqlClient do with a pooled session the server ended while it sat idle in its pool? Against the server the
// COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING environment variable names, in a database of its own:
// dotnet run --file what-sqlclient-does-with-a-pooled-session-the-server-ended.cs
//
// Three connections open at once, each session takes an application lock it owns and begins a transaction in T-SQL with an insert,
// and they are closed into the pool. The server ends the second session (KILL). Then connections open one after another, each held.
//
// Found 2026-12-06, against threadripper's SQL Server 2025 with SqlClient 6.1.3: after Close() each session still held its locks.
// SqlClient hands idle sessions out last closed, first out, and replaced the ended one with a new session as Open came to it, with a
// new ClientConnectionId, before handing out the idle session after it. Once every session was handed out again, each lock was
// released. A reset that stops at the first session it has never seen leaves the sessions after it holding theirs.
using System.Data.Common;
using Microsoft.Data.SqlClient;

var master = Environment.GetEnvironmentVariable("COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")!;
var db = "dbpool_keep_probe";
object? Scalar(DbConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; return cmd.ExecuteScalar(); }
using (var m = new SqlConnection(master)) { m.Open(); Scalar(m, $"IF DB_ID('{db}') IS NULL CREATE DATABASE {db}"); }
var observer = new SqlConnection(new SqlConnectionStringBuilder(master) { InitialCatalog = db, Pooling = false }.ConnectionString); observer.Open();
Scalar(observer, "IF OBJECT_ID('t') IS NOT NULL DROP TABLE t; CREATE TABLE t (id int)");
long Locks(long s) => Convert.ToInt64(Scalar(observer, $"SELECT COUNT(*) FROM sys.dm_tran_locks WHERE request_session_id = {s} AND NOT (resource_type = 'DATABASE' AND request_mode = 'S')"));
string Alive(Guid g) => Convert.ToString(Scalar(observer, $"SELECT COUNT(*) FROM sys.dm_exec_connections WHERE connection_id = '{g}'"))!;
var pooled = new SqlConnectionStringBuilder(master) { InitialCatalog = db, PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock }.ConnectionString + (args.Length > 0 ? args[0] : "");
var held = new List<SqlConnection>(); var spids = new List<long>(); var ids = new List<Guid>();
for (var i = 0; i < 3; i++)
{
   var c = new SqlConnection(pooled); c.Open(); held.Add(c);
   spids.Add(Convert.ToInt64(Scalar(c, "SELECT @@SPID"))); ids.Add(c.ClientConnectionId);
   Scalar(c, $"DECLARE @r int; EXEC @r = sp_getapplock @Resource = 'probe{i}', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0");
   Scalar(c, "BEGIN TRANSACTION; INSERT INTO t (id) VALUES (1)");
}
Console.WriteLine($"spids {string.Join(",", spids)} ids {string.Join(",", ids.Select(it => it.ToString()[..8]))}");
held.ForEach(it => it.Close()); held.Clear();
Thread.Sleep(300);
Console.WriteLine($"after Close: locks {string.Join(",", spids.Select(Locks))}");
Scalar(observer, $"KILL {spids[1]}");
Thread.Sleep(300);
Console.WriteLine($"killed {spids[1]}: alive {string.Join(",", ids.Select(Alive))}");
for (var i = 0; i < 4; i++)
{
   var c = new SqlConnection(pooled);
   try { c.Open(); } catch (Exception e) { Console.WriteLine($" open {i}: threw {e.GetType().Name}: {e.Message}"); continue; }
   held.Add(c);
   var id = c.ClientConnectionId.ToString()[..8];
   try { var s = Scalar(c, "SELECT @@SPID"); Console.WriteLine($" open {i}: id {id}, spid {s}, id after {c.ClientConnectionId.ToString()[..8]}, state {c.State}"); }
   catch (Exception e) { Console.WriteLine($" open {i}: id {id}, SELECT threw {e.GetType().Name}: {e.Message}; state {c.State}"); }
}
held.ForEach(it => it.Dispose());
Thread.Sleep(300);
Console.WriteLine($"after reopening: locks {string.Join(",", spids.Select(Locks))}");
SqlConnection.ClearAllPools();
