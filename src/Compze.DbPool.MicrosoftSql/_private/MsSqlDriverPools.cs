using Compze.DbPool.ServiceClient._internal;
using Microsoft.Data.SqlClient;

namespace Compze.DbPool.MicrosoftSql._private;

///<summary>This process's driver pools of connections to the SQL Server databases its pools were lent. The process keeps its idle<br/>
/// connections to the 16 databases it returned last.</summary>
///<remarks>A login costs SQL Server more than any other work most tests do: a password login to SQL Server 2025 hashes the password with<br/>
/// PBKDF2, about 200 ms of the server's processor time. And SQL Server's default limit of 32,767 connections leaves room for 16 databases'<br/>
/// idle connections in every process of a test run: NCrunch's 30 or so processes, a few connections in each database, keep about 2,000.<br/>
/// SqlClient also closes a connection that has been idle for 4 to 8 minutes.</remarks>
static class MsSqlDriverPools
{
   internal static readonly DriverPoolsOfLentDatabases<SqlConnection> OfThisProcess = new(MsSqlDriver.Instance, returnedDatabasesKeptConnectedTo: 16);
}
