#:package Microsoft.Data.SqlClient@6.1.3
#:property NuGetAuditMode=direct

// What resetting a kept pooled session costs: reopening a pooled connection and running one statement, which makes SqlClient
// send sp_reset_connection with it, against the same statement on a connection that stays open, which sends no reset.
// Usage: dotnet run --file what-resetting-a-kept-sql-server-session-costs.cs -- [local|threadripper] [iterations]
//    local: this machine's default instance, Windows authentication. threadripper: COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING's.
//    SQL Server's processor time is the sum of its schedulers' total_cpu_usage_ms: the whole instance's, so measure on a quiet one.
//
// Measured 2026-12-06, SQL Server 2025 and SqlClient 6.1.3: 5,000 operations of each kind on Magnus's workstation's instance, otherwise
// idle, and 2,000 against threadripper's, where only the wall time means anything, since its server time includes whatever else the
// server did meanwhile. Topic 9bc2c8a25cdc48ed8b4be32034fa0cab.
//
// | Per operation                                                       | Local: wall | Local: SQL Server processor | Threadripper: wall |
// |---------------------------------------------------------------------|------------:|----------------------------:|-------------------:|
// | One statement on a connection kept open (no reset)                  |      118 us |                       78 us |             443 us |
// | Reopen from the pool and run one statement (the driver resets it)   |      120 us |                       68 us |             471 us |
// | The same, where the session held an application lock the reset releases |  147 us |                      109 us |             631 us |
//
// So a reset adds next to nothing to a round trip: the third row includes taking the lock. The DbPool service's look for sessions
// holding locks in a returned database cost 26.5 ms of SQL Server processor time each, in a Compze run that kept connections.
using System.Diagnostics;
using Microsoft.Data.SqlClient;

var target = args.FirstOrDefault() ?? "local";
var iterations = args.Length > 1 ? int.Parse(args[1]) : 5000;
var baseString = target == "local"
                    ? "Server=.;Integrated Security=true;TrustServerCertificate=true;Database=tempdb"
                    : new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("COMPOSABLE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")) { InitialCatalog = "tempdb" }.ConnectionString;
var pooled = baseString + ";Application Name=bench-pooled;Pooling=true";
var observer = baseString + ";Application Name=bench-observer;Pooling=false";

// Warm up both paths.
using(var warm = new SqlConnection(pooled)) { warm.Open(); Run(warm, "SELECT 1"); }

Measure("same open connection, SELECT 1 (no reset)", () =>
{
   var connection = new SqlConnection(pooled);
   connection.Open();
   return () => Run(connection, "SELECT 1");
});

Measure("reopen from pool + SELECT 1 (reset sent)", () =>
   () =>
   {
      using var connection = new SqlConnection(pooled);
      connection.Open();
      Run(connection, "SELECT 1");
   });

Measure("reopen from pool + SELECT 1, session held an app lock (reset releases it)", () =>
   () =>
   {
      using var connection = new SqlConnection(pooled);
      connection.Open();
      Run(connection, "DECLARE @r int; EXEC @r = sp_getapplock @Resource='bench-lock', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=0; SELECT @r");
   });
return;

void Measure(string what, Func<Action> setUp)
{
   var operation = setUp();
   for(var i = 0; i < 200; i++) operation();
   var serverBefore = ServerProcessorTime();
   var clientBefore = Process.GetCurrentProcess().TotalProcessorTime;
   var watch = Stopwatch.StartNew();
   for(var i = 0; i < iterations; i++) operation();
   watch.Stop();
   var server = ServerProcessorTime() - serverBefore;
   var client = Process.GetCurrentProcess().TotalProcessorTime - clientBefore;
   Console.WriteLine($"{what}: {watch.Elapsed.TotalMilliseconds * 1000 / iterations:F0} us wall each; client CPU {client.TotalMilliseconds * 1000 / iterations:F0} us each" +
                     $"; SQL Server CPU {server.TotalMilliseconds * 1000 / iterations:F0} us each");
}

TimeSpan ServerProcessorTime()
{
   using var connection = new SqlConnection(observer);
   connection.Open();
   using var command = new SqlCommand("SELECT SUM(CAST(total_cpu_usage_ms AS bigint)) FROM sys.dm_os_schedulers WHERE status = 'VISIBLE ONLINE'", connection);
   return TimeSpan.FromMilliseconds(Convert.ToInt64(command.ExecuteScalar()));
}

static void Run(SqlConnection connection, string sql)
{
   using var command = new SqlCommand(sql, connection);
   command.ExecuteScalar();
}
