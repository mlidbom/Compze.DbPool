using Compze.DbPool.ServiceClient._internal;
using Npgsql;

namespace Compze.DbPool.PostgreSql._private;

///<summary>This process's driver pools of connections to the PostgreSQL databases its pools were lent. The process keeps its idle<br/>
/// connections to the 16 databases it returned last.</summary>
///<remarks>On Windows PostgreSQL serves each connection in a process of its own, which costs the server about 55 ms of processor time to start.<br/>
/// Keeping them needs the server's limit of connections raised from its default of 100, as the DbPool's servers have it: NCrunch's 30 or so<br/>
/// processes, a few connections in each database, keep about 2,000.</remarks>
static class PgSqlDriverPools
{
   internal static readonly DriverPoolsOfLentDatabases<NpgsqlConnection> OfThisProcess = new(PgSqlDriver.Instance, returnedDatabasesKeptConnectedTo: 16);
}
