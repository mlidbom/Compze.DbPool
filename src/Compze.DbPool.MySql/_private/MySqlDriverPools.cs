using Compze.DbPool.ServiceClient._internal;
using MySqlConnector;

namespace Compze.DbPool.MySql._private;

///<summary>This process's driver pools of connections to the MySQL databases its pools were lent. The process keeps no idle connection to a<br/>
/// database it returned: it clears the database's driver pool as its pool returns it.</summary>
///<remarks>MySQL's default limit of 151 connections leaves no room for them. A database a test returns may hold dozens of idle connections, and<br/>
/// the next test may be lent another database and open as many again: when Compze's processes kept their connections to every database<br/>
/// they returned, for 10 seconds of idleness, CI's MySQL refused connections (Compze's 2bc7702a0, CI run 47356540473). And a connection<br/>
/// costs MySQL too little to measure.</remarks>
sealed class MySqlDriverPools : DriverPoolsOfLentDatabases
{
   internal static readonly MySqlDriverPools OfThisProcess = new();

   MySqlDriverPools() : base(returnedDatabasesKeptConnectedTo: 0) {}

   protected override void Clear(string connectionString)
   {
      using var connection = new MySqlConnection(connectionString);
      MySqlConnection.ClearPool(connection);
   }
}
