using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Compze.DbPool.Tests.Infrastructure.Matrix;

namespace Compze.DbPool.Tests.Connections;

///<summary>What the server of the SQL layer the specification runs on tells of the sessions of the connections the pools open: which physical<br/>
/// connection a connection is, the locks a session holds, and how a session takes them.</summary>
static class SessionsOfTheServer
{
   ///<summary>The id of the session <paramref name="connection"/> is open on.</summary>
   internal static long SessionOf(DbConnection connection) =>
      Convert.ToInt64(Scalar(connection, TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => "SELECT @@SPID",
         SqlLayer.PgSql => "SELECT pg_backend_pid()",
         SqlLayer.MySql => "SELECT CONNECTION_ID()",
         _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
      }), CultureInfo.InvariantCulture);

   ///<summary>What tells the physical connection <paramref name="connection"/> is open on from every other, the server's own id of it: a session<br/>
   /// id may go to a new connection once its connection has ended.</summary>
   internal static string PhysicalConnectionOf(DbConnection connection) =>
      Convert.ToString(Scalar(connection, TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => "SELECT connection_id FROM sys.dm_exec_connections WHERE session_id = @@SPID",
         SqlLayer.PgSql => "SELECT pg_backend_pid() || ' since ' || backend_start FROM pg_stat_activity WHERE pid = pg_backend_pid()",
         SqlLayer.MySql => "SELECT CONNECTION_ID()",
         _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
      }), CultureInfo.InvariantCulture)!;

   ///<summary>Whether the physical connection <paramref name="physicalConnection"/>, as <see cref="PhysicalConnectionOf"/> tells it, is still open<br/>
   /// once the server has had a moment, a second, to end it, as <paramref name="observer"/>, a connection of another session, sees it: the<br/>
   /// server ends a session a moment after its client closes it.</summary>
   internal static bool IsOpenOnceTheServerHasHadAMomentToEndIt(string physicalConnection, DbConnection observer)
   {
      var patience = Stopwatch.StartNew();
      var open = IsOpen(physicalConnection, observer);
      while(open && patience.Elapsed < TimeSpan.FromSeconds(1))
      {
         Thread.Sleep(20);
         open = IsOpen(physicalConnection, observer);
      }

      return open;
   }

   static bool IsOpen(string physicalConnection, DbConnection observer) =>
      Convert.ToInt64(Scalar(observer, TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => $"SELECT COUNT(*) FROM sys.dm_exec_connections WHERE connection_id = '{physicalConnection}'",
         SqlLayer.PgSql => $"SELECT COUNT(*) FROM pg_stat_activity WHERE pid || ' since ' || backend_start = '{physicalConnection}'",
         SqlLayer.MySql => $"SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE ID = {physicalConnection}",
         _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
      }), CultureInfo.InvariantCulture) != 0;

   ///<summary>Has the session of <paramref name="connection"/> take a lock it holds until it ends, as Compze's process locks are taken, and<br/>
   /// begin a transaction in SQL that holds a lock on a table it creates: what closing a pooled connection leaves to the driver's pool as it is.<br/>
   /// Each of several sessions in one database takes locks of its own, numbered by <paramref name="locksNumber"/>.</summary>
   internal static void TakeLocksThatOutliveTheConnection(DbConnection connection, int locksNumber = 0)
   {
      var table = $"locked_by_a_closed_connection_{locksNumber}";
      foreach(var statement in TestEnv.SqlLayer switch
              {
                 SqlLayer.MsSql => (IReadOnlyList<string>)[$"CREATE TABLE {table} (id int)",
                                    $"DECLARE @result int; EXEC @result = sp_getapplock @Resource = 'taken by closed connection {locksNumber}', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0",
                                    $"BEGIN TRANSACTION; INSERT INTO {table} (id) VALUES (1)"],
                 SqlLayer.PgSql => [$"CREATE TABLE {table} (id int)",
                                    $"SELECT pg_advisory_lock({4711 + locksNumber})",
                                    $"BEGIN; INSERT INTO {table} (id) VALUES (1)"],
                 SqlLayer.MySql => [$"CREATE TABLE {table} (id int)",
                                    $"SELECT GET_LOCK('taken by closed connection {locksNumber}', 0)",
                                    $"BEGIN; INSERT INTO {table} (id) VALUES (1)"],
                 _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
              })
         Scalar(connection, statement);
   }

   ///<summary>Has the server end the session <paramref name="session"/>, as <paramref name="observer"/>, a connection of another session, and waits<br/>
   /// until it has ended, at most 10 seconds.</summary>
   internal static void EndTheSession(long session, DbConnection observer)
   {
      Scalar(observer, TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => $"KILL {session}",
         SqlLayer.PgSql => $"SELECT pg_terminate_backend({session})",
         SqlLayer.MySql => $"KILL {session}",
         _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
      });
      var patience = Stopwatch.StartNew();
      while(IsRunning(session, observer) && patience.Elapsed < TimeSpan.FromSeconds(10)) Thread.Sleep(20);
   }

   static bool IsRunning(long session, DbConnection observer) =>
      Convert.ToInt64(Scalar(observer, TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => $"SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE session_id = {session}",
         SqlLayer.PgSql => $"SELECT COUNT(*) FROM pg_stat_activity WHERE pid = {session}",
         SqlLayer.MySql => $"SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE ID = {session}",
         _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
      }), CultureInfo.InvariantCulture) != 0;

   ///<summary>The locks the session <paramref name="session"/> holds, as <paramref name="observer"/>, a connection of another session, sees them,<br/>
   /// once they are none, or once 10 seconds have passed: the server ends a session, and releases its locks, a moment after its client closes<br/>
   /// it. None of a session that has ended.</summary>
   internal static long LocksHeldOnceTheyAreNoneBy(long session, DbConnection observer)
   {
      var patience = Stopwatch.StartNew();
      var held = LocksHeldBy(session, observer);
      while(held != 0 && patience.Elapsed < TimeSpan.FromSeconds(10))
      {
         Thread.Sleep(20);
         held = LocksHeldBy(session, observer);
      }

      return held;
   }

   ///<summary>The locks the session <paramref name="session"/> holds now, as <paramref name="observer"/> sees them.</summary>
   internal static long LocksHeldBy(long session, DbConnection observer) =>
      Convert.ToInt64(Scalar(observer, TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => $"SELECT COUNT(*) FROM sys.dm_tran_locks WHERE request_session_id = {session} AND NOT (resource_type = 'DATABASE' AND request_mode = 'S')",
         SqlLayer.PgSql => $"SELECT COUNT(*) FROM pg_locks WHERE pid = {session} AND locktype <> 'virtualxid'",
         SqlLayer.MySql => $"""
                            SELECT (SELECT COUNT(*) FROM performance_schema.metadata_locks locks JOIN performance_schema.threads threads ON locks.OWNER_THREAD_ID = threads.THREAD_ID WHERE threads.PROCESSLIST_ID = {session})
                                 + (SELECT COUNT(*) FROM performance_schema.data_locks locks JOIN performance_schema.threads threads ON locks.THREAD_ID = threads.THREAD_ID WHERE threads.PROCESSLIST_ID = {session})
                            """,
         _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
      }), CultureInfo.InvariantCulture);

   static object? Scalar(DbConnection connection, string sql)
   {
      using var command = connection.CreateCommand();
      command.CommandText = sql;
      return command.ExecuteScalar();
   }
}
