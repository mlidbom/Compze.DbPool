using System.Globalization;
using Compze.DbPool.ServiceClient._internal;
using Npgsql;

namespace Compze.DbPool.PostgreSql._private;

///<summary>Npgsql, the driver of PgSql's pools, as DbPool's client uses it.</summary>
sealed class PgSqlDriver : Driver<NpgsqlConnection>
{
   internal static readonly PgSqlDriver Instance = new();

   PgSqlDriver() {}

   ///<summary>Npgsql's own pruning of the driver's pool: it closes a connection idle for 5 minutes, down to none. The service lends a connection<br/>
   /// string that keeps one connection to the database for good and closes the others once idle for 10 seconds, as older clients had it, which<br/>
   /// closed a database's idle connections as they returned it. The process keeps them for its next borrower of the database: see<br/>
   /// <see cref="PgSqlDriverPools"/>.</summary>
   internal override string ConnectionStringOfABorrower(string lentConnectionString) =>
      new NpgsqlConnectionStringBuilder(lentConnectionString) { MinPoolSize = 0, ConnectionIdleLifetime = 300 }.ConnectionString;

   ///<remarks>With <c>No Reset On Close</c>, Npgsql would hand a pooled session out again as it is, with what its last user left in it.</remarks>
   protected override IReadOnlyList<string> KeywordsThePoolDecides { get; } = ["Host", "Port", "Database", "Username", "Password", "Passfile", "Integrated Security", "Persist Security Info", "No Reset On Close"];

   protected override NpgsqlConnectionStringBuilder BuilderOf(string connectionString) => new(connectionString);

   internal override NpgsqlConnection NewConnection(string connectionString) => new(connectionString);

   internal override string SessionOf(NpgsqlConnection openConnection) => openConnection.ProcessID.ToString(CultureInfo.InvariantCulture);

   internal override void ClearPool(string connectionString)
   {
      using var connection = new NpgsqlConnection(connectionString);
      NpgsqlConnection.ClearPool(connection);
   }
}
