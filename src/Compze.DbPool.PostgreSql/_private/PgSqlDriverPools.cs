using Compze.DbPool.ServiceClient._internal;
using Npgsql;

namespace Compze.DbPool.PostgreSql._private;

///<summary>This process's driver pools of connections to the PostgreSQL databases its pools were lent. The process keeps no idle connection<br/>
/// to a database it returned: it clears the database's driver pool as its pool returns it.</summary>
///<remarks>PostgreSQL's default limit of 100 connections leaves no room for them. A database a test returns may hold dozens of idle connections,<br/>
/// and the next test may be lent another database and open as many again: when Compze's processes kept their connections to every<br/>
/// database they returned, for 10 seconds of idleness, CI's PostgreSQL refused connections (Compze's 2bc7702a0, CI run 47356540473).</remarks>
sealed class PgSqlDriverPools : DriverPoolsOfLentDatabases
{
   internal static readonly PgSqlDriverPools OfThisProcess = new();

   PgSqlDriverPools() : base(returnedDatabasesKeptConnectedTo: 0) {}

   protected override void Clear(string connectionString)
   {
      using var connection = new NpgsqlConnection(connectionString);
      NpgsqlConnection.ClearPool(connection);
   }
}
