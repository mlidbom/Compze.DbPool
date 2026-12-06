using Compze.DbPool.ServiceClient._internal;
using MySqlConnector;

namespace Compze.DbPool.MySql._private;

///<summary>This process's driver pools of connections to the MySQL databases its pools were lent. The process keeps its idle connections to<br/>
/// the 16 databases it returned last.</summary>
///<remarks>Keeping them needs the server's limit of connections raised from its default of 151, as the DbPool's servers have it: NCrunch's 30<br/>
/// or so processes, a few connections in each database, keep about 2,000.</remarks>
static class MySqlDriverPools
{
   internal static readonly DriverPoolsOfLentDatabases<MySqlConnection> OfThisProcess = new(MySqlDriver.Instance, returnedDatabasesKeptConnectedTo: 16);
}
