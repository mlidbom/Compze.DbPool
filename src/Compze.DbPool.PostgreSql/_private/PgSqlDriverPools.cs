using Compze.DbPool.ServiceClient._internal;
using Npgsql;

namespace Compze.DbPool.PostgreSql._private;

///<summary>This process's driver pools of connections to the PostgreSQL databases its pools were lent. The process keeps its idle<br/>
/// connections to the 64 databases it returned last.</summary>
///<remarks>On Windows PostgreSQL serves each connection in a process of its own, which costs the server about 55 ms of processor time to<br/>
/// start and about 7 MB of memory to keep. Keeping them needs the server's limit of connections raised from its default of 100, as the<br/>
/// DbPool's servers have it, 2,000. Measured in Compze's suite, against 16 databases kept: 6% fewer sessions started and runs 6% faster;<br/>
/// against 256, no fewer sessions, as few processes return more than 64 databases (src/Compze.DbPool/dev_docs/what-clearing-the-connection-pools-is-for.md).</remarks>
static class PgSqlDriverPools
{
   internal static readonly DriverPoolsOfLentDatabases<NpgsqlConnection> OfThisProcess = new(PgSqlDriver.Instance, returnedDatabasesKeptConnectedTo: 64);
}
