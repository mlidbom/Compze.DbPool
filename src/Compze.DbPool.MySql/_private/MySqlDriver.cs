using System.Globalization;
using Compze.DbPool.ServiceClient._internal;
using MySqlConnector;

namespace Compze.DbPool.MySql._private;

///<summary>MySqlConnector, the driver of MySql's pools, as DbPool's client uses it.</summary>
sealed class MySqlDriver : Driver<MySqlConnection>
{
   internal static readonly MySqlDriver Instance = new();

   MySqlDriver() {}

   protected override IReadOnlyList<string> KeywordsThePoolDecides { get; } = ["Server", "Port", "Database", "User ID", "Password", "Pipe", "Persist Security Info"];

   protected override MySqlConnectionStringBuilder BuilderOf(string connectionString) => new(connectionString);

   internal override MySqlConnection NewConnection(string connectionString) => new(connectionString);

   internal override string SessionOf(MySqlConnection openConnection) => openConnection.ServerThread.ToString(CultureInfo.InvariantCulture);

   internal override void ClearPool(string connectionString)
   {
      using var connection = new MySqlConnection(connectionString);
      MySqlConnection.ClearPool(connection);
   }
}
