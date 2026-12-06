using Compze.DbPool.ServiceClient._internal;
using Microsoft.Data.SqlClient;

namespace Compze.DbPool.MicrosoftSql._private;

///<summary>SqlClient, the driver of MsSql's pools, as DbPool's client uses it.</summary>
sealed class MsSqlDriver : Driver<SqlConnection>
{
   internal static readonly MsSqlDriver Instance = new();

   MsSqlDriver() {}

   ///<summary>Never blocking the pool after a failed login: SqlClient otherwise fails each opening of the pool, for 5 seconds up to a minute,<br/>
   /// with the error of the login that failed, and the process's next borrower of the database would get it from the pool the process kept.</summary>
   internal override string ConnectionStringOfABorrower(string lentConnectionString) =>
      new SqlConnectionStringBuilder(lentConnectionString) { PoolBlockingPeriod = PoolBlockingPeriod.NeverBlock }.ConnectionString;

   protected override IReadOnlyList<string> KeywordsThePoolDecides { get; } = ["Data Source", "Failover Partner", "Initial Catalog", "AttachDbFilename", "User ID", "Password", "Integrated Security", "Authentication", "Persist Security Info"];

   protected override SqlConnectionStringBuilder BuilderOf(string connectionString) => new(connectionString);

   internal override int MostSessionsInThePoolOf(string connectionString) => BuilderOf(connectionString).MaxPoolSize;

   internal override SqlConnection NewConnection(string connectionString) => new(connectionString);

   internal override string SessionOf(SqlConnection openConnection) => openConnection.ClientConnectionId.ToString();

   internal override void ClearPool(string connectionString)
   {
      using var connection = new SqlConnection(connectionString);
      SqlConnection.ClearPool(connection);
   }
}
