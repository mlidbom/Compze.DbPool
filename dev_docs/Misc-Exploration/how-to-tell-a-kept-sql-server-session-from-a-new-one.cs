#:package Microsoft.Data.SqlClient@6.1.3
#:property NuGetAuditMode=direct

// How DbPool can tell a session SqlClient kept in its pool from a new one, so that it reaches every kept session before it returns a
// database without logging in anew. Against this machine's default SQL Server instance, Windows authentication, in tempdb:
// dotnet run --file how-to-tell-a-kept-sql-server-session-from-a-new-one.cs
//
// Found 2026-12-06, SQL Server 2025 and SqlClient 6.1.3 (topic 9bc2c8a25cdc48ed8b4be32034fa0cab):
// - SqlConnection.ClientConnectionId names the physical connection: the same each time the pool hands its session out again, a new
//   one for a new session, and there as the connection opens, before any command, so reading it costs no round trip.
// - sys.dm_exec_sessions.login_time can't tell them apart: the reset a reused session gets sets it to the time of the reuse.
// - sys.dm_exec_connections.connect_time can, but reading it takes a round trip and the permission VIEW SERVER STATE.
using Microsoft.Data.SqlClient;

const string pooled = "Server=.;Integrated Security=true;TrustServerCertificate=true;Database=tempdb;Application Name=clientid-probe;Pooling=true";

using(var connection = new SqlConnection(pooled))
{
   connection.Open();
   Show("a new session", connection);
}

using(var connection = new SqlConnection(pooled))
{
   connection.Open();
   Console.WriteLine($"the same session from the pool, before any command: ClientConnectionId {connection.ClientConnectionId}");
   Show("the same session from the pool", connection);
}

using(var first = new SqlConnection(pooled))
using(var second = new SqlConnection(pooled))
{
   first.Open();
   second.Open();
   Show("held at once, the first: the kept session", first);
   Show("held at once, the second: a new session", second);
}

using(var first = new SqlConnection(pooled))
using(var second = new SqlConnection(pooled))
{
   first.Open();
   second.Open();
   Show("held at once again, the first", first);
   Show("held at once again, the second", second);
}

SqlConnection.ClearAllPools();
return;

static void Show(string what, SqlConnection connection)
{
   using var command = new SqlCommand("SELECT @@SPID", connection);
   Console.WriteLine($"{what}: ClientConnectionId {connection.ClientConnectionId}, session {command.ExecuteScalar()}");
}
