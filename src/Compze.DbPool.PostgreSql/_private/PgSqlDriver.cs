using System.Globalization;
using Compze.DbPool.ServiceClient._internal;
using Npgsql;

namespace Compze.DbPool.PostgreSql._private;

///<summary>Npgsql, the driver of PgSql's pools, as DbPool's client uses it.</summary>
sealed class PgSqlDriver : Driver<NpgsqlConnection>
{
   internal static readonly PgSqlDriver Instance = new();

   PgSqlDriver() {}

   protected override IReadOnlyList<string> KeywordsThePoolDecides { get; } = ["Host", "Port", "Database", "Username", "Password", "Passfile", "Integrated Security", "Persist Security Info"];

   protected override NpgsqlConnectionStringBuilder BuilderOf(string connectionString) => new(connectionString);

   internal override NpgsqlConnection NewConnection(string connectionString) => new(connectionString);

   internal override string SessionOf(NpgsqlConnection openConnection) => openConnection.ProcessID.ToString(CultureInfo.InvariantCulture);

   internal override void ClearPool(string connectionString)
   {
      using var connection = new NpgsqlConnection(connectionString);
      NpgsqlConnection.ClearPool(connection);
   }
}
