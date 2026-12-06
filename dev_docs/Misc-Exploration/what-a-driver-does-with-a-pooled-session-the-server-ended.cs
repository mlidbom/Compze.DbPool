#:package Npgsql@9.0.4
#:package MySqlConnector@2.6.1
#:property NuGetAuditMode=direct

// What do Npgsql and MySqlConnector do with a pooled session the server ended while it sat idle in their pool? Against the servers
// the COMPOSABLE_PGSQL_ / COMPOSABLE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING environment variables name, in a database of its
// own: dotnet run --file what-a-driver-does-with-a-pooled-session-the-server-ended.cs -- pg   (or my; add "" prepare for Npgsql
// with a prepared statement on each session)
//
// Three connections open at once, each session takes a session lock (pg_advisory_lock, GET_LOCK) and begins a transaction in SQL
// with an insert, and they are closed into the pool. The server ends the second session. Then connections open one after another,
// each held, and run a statement.
//
// Found 2026-12-06, against threadripper's PostgreSQL 18.7 with Npgsql 9.0.4 and MySQL 9.7 with MySqlConnector 2.6.1, for the reset
// that DbPool's client runs before a pool returns a database (topic e652076f08d64d188fd6c5162b238b05):
//
// | | Npgsql | MySqlConnector |
// |---|---|---|
// | After Close() | the transaction rolled back; the advisory lock still held | the transaction and its locks, and the named lock, still held |
// | The order it hands idle sessions out in | first closed, first out | last closed, first out |
// | The ended session | handed out as it is: its first statement fails ("Exception while writing to stream"), the connection closes, and Npgsql clears its pool, closing the other idle sessions | replaced by a new session as Open comes to it, before the idle session after it |
// | Once every session is handed out again | each lock released | each lock released |
//
// With a prepared statement on each session, Npgsql's reset still releases the advisory lock. SqlClient, in the probe beside this
// one, replaces an ended session with a new one as MySqlConnector does.
using System.Data.Common;
using Npgsql;
using MySqlConnector;

var engine = args[0];
var master = engine == "pg" ? Environment.GetEnvironmentVariable("COMPOSABLE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")! : Environment.GetEnvironmentVariable("COMPOSABLE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")!;
var db = "dbpool_keep_probe";
DbConnection New(string cs) => engine == "pg" ? new NpgsqlConnection(cs) : new MySqlConnection(cs);
string WithDb(string cs, bool pooled) => engine == "pg"
   ? new NpgsqlConnectionStringBuilder(cs) { Database = db, Pooling = pooled, ApplicationName = "keep-probe" }.ConnectionString
   : new MySqlConnectionStringBuilder(cs) { Database = db, Pooling = pooled }.ConnectionString;
object? Scalar(DbConnection c, string sql) { using var cmd = c.CreateCommand(); cmd.CommandText = sql; return cmd.ExecuteScalar(); }
long Sess(DbConnection c) => Convert.ToInt64(Scalar(c, engine == "pg" ? "SELECT pg_backend_pid()" : "SELECT CONNECTION_ID()"));
string DriverSess(DbConnection c) => c is NpgsqlConnection n ? n.ProcessID.ToString() : ((MySqlConnection)c).ServerThread.ToString();

using (var m = New(master)) { m.Open(); if (engine == "pg") { if (Convert.ToInt64(Scalar(m, $"SELECT count(*) FROM pg_database WHERE datname='{db}'")) == 0) Scalar(m, $"CREATE DATABASE {db}"); } else Scalar(m, $"CREATE DATABASE IF NOT EXISTS {db}"); }
var observer = New(WithDb(master, false)); observer.Open();
Scalar(observer, engine == "pg" ? "DROP TABLE IF EXISTS t; CREATE TABLE t (id int)" : "DROP TABLE IF EXISTS t; CREATE TABLE t (id int)");
long Locks(long s) => Convert.ToInt64(Scalar(observer, engine == "pg" ? $"SELECT COUNT(*) FROM pg_locks WHERE pid = {s} AND locktype <> 'virtualxid'"
   : $"SELECT (SELECT COUNT(*) FROM performance_schema.metadata_locks l JOIN performance_schema.threads t ON l.OWNER_THREAD_ID = t.THREAD_ID WHERE t.PROCESSLIST_ID = {s}) + (SELECT COUNT(*) FROM performance_schema.data_locks l JOIN performance_schema.threads t ON l.THREAD_ID = t.THREAD_ID WHERE t.PROCESSLIST_ID = {s})"));
bool Alive(long s) => Convert.ToInt64(Scalar(observer, engine == "pg" ? $"SELECT count(*) FROM pg_stat_activity WHERE pid = {s}" : $"SELECT count(*) FROM information_schema.PROCESSLIST WHERE ID = {s}")) == 1;

var pooled = WithDb(master, true) + (args.Length > 1 ? args[1] : "");
var held = new List<DbConnection>();
var sessions = new List<long>();
for (var i = 0; i < 3; i++)
{
   var c = New(pooled); c.Open(); held.Add(c);
   var s = Sess(c); sessions.Add(s);
   Scalar(c, engine == "pg" ? $"SELECT pg_advisory_lock({4711 + i})" : $"SELECT GET_LOCK('probe{i}', 0)");
   Scalar(c, "BEGIN; INSERT INTO t (id) VALUES (1)");
   if (engine == "pg" && args.Contains("prepare")) { using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT count(*) FROM t"; cmd.Prepare(); cmd.ExecuteScalar(); }
}
Console.WriteLine($"sessions: {string.Join(",", sessions)} driver ids: {string.Join(",", held.Select(DriverSess))}");
held.ForEach(it => it.Close()); held.Clear();
Thread.Sleep(300);
Console.WriteLine($"after Close: locks {string.Join(",", sessions.Select(Locks))}");
Scalar(observer, engine == "pg" ? $"SELECT pg_terminate_backend({sessions[1]})" : $"KILL {sessions[1]}");
Thread.Sleep(300);
Console.WriteLine($"killed {sessions[1]}: alive {string.Join(",", sessions.Select(Alive))}");
for (var i = 0; i < 4; i++)
{
   var c = New(pooled);
   try { c.Open(); } catch (Exception e) { Console.WriteLine($" open {i}: threw {e.GetType().Name}: {e.Message}"); continue; }
   held.Add(c);
   var driverId = DriverSess(c);
   try { var s = Sess(c); Console.WriteLine($" open {i}: driver id {driverId}, server session {s}, state {c.State}"); }
   catch (Exception e) { Console.WriteLine($" open {i}: driver id {driverId}, SELECT threw {e.GetType().Name}: {(e is DbException d ? d.SqlState : "")} {e.Message}; state {c.State}"); }
}
held.ForEach(it => it.Dispose());
Thread.Sleep(300);
Console.WriteLine($"after reopening: locks {string.Join(",", sessions.Select(Locks))}");
if (engine == "pg") NpgsqlConnection.ClearAllPools(); else MySqlConnection.ClearAllPools();
