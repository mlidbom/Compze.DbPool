using Compze.DbPool.ServiceClient._internal;
using MySqlConnector;

namespace Compze.DbPool.MySql._private;

///<summary>This process's driver pools of connections to the MySQL databases its pools were lent. The process keeps its idle connections to<br/>
/// the 64 databases it returned last.</summary>
///<remarks>Keeping them needs the server's limit of connections raised from its default of 151, as the DbPool's servers have it, 2,000.<br/>
/// Measured in Compze's suite, against 16 databases kept: a few percent fewer connections and faster runs; against 256, no fewer<br/>
/// connections, as few processes return more than 64 databases (src/Compze.DbPool/dev_docs/what-clearing-the-connection-pools-is-for.md).</remarks>
static class MySqlDriverPools
{
   internal static readonly DriverPoolsOfLentDatabases<MySqlConnection> OfThisProcess = new(MySqlDriver.Instance, returnedDatabasesKeptConnectedTo: 64);
}
