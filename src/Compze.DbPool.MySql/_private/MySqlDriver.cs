using System.Globalization;
using Compze.DbPool.ServiceClient._internal;
using MySqlConnector;

namespace Compze.DbPool.MySql._private;

///<summary>MySqlConnector, the driver of MySql's pools, as DbPool's client uses it.</summary>
sealed class MySqlDriver : Driver<MySqlConnection>
{
   internal static readonly MySqlDriver Instance = new();

   MySqlDriver() {}

   ///<summary>MySqlConnector's own pruning of the driver's pool: it closes a connection idle for 3 minutes, down to none, and keeps a connection<br/>
   /// however old. The service lends a connection string that keeps one connection to the database for good and closes each one older than 10<br/>
   /// seconds as it is closed, as older clients had it, which closed a database's idle connections as they returned it. The process keeps them<br/>
   /// for its next borrower of the database: see <see cref="MySqlDriverPools"/>.</summary>
   internal override string ConnectionStringOfABorrower(string lentConnectionString) =>
      new MySqlConnectionStringBuilder(lentConnectionString) { MinimumPoolSize = 0, ConnectionLifeTime = 0, ConnectionIdleTimeout = 180 }.ConnectionString;

   ///<remarks>With <c>Connection Reset</c> off, MySqlConnector would hand a pooled session out again as it is, with what its last user left in it.</remarks>
   protected override IReadOnlyList<string> KeywordsThePoolDecides { get; } = ["Server", "Port", "Database", "User ID", "Password", "Pipe", "Persist Security Info", "Connection Reset"];

   protected override MySqlConnectionStringBuilder BuilderOf(string connectionString) => new(connectionString);

   internal override int MostSessionsInThePoolOf(string connectionString) => checked((int)BuilderOf(connectionString).MaximumPoolSize);

   internal override MySqlConnection NewConnection(string connectionString) => new(connectionString);

   internal override string SessionOf(MySqlConnection openConnection) => openConnection.ServerThread.ToString(CultureInfo.InvariantCulture);

   internal override void ClearPool(string connectionString)
   {
      using var connection = new MySqlConnection(connectionString);
      MySqlConnection.ClearPool(connection);
   }
}
