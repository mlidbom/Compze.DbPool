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

   ///<summary>A <see cref="WindowsLoginRefusedException"/> when the server refused the Windows login of a connection lent with Windows<br/>
   /// authentication: SqlClient's says only that the login failed, not why the connection logs in as this process's Windows account.</summary>
   internal override Exception? ExplainedFailureToOpen(string connectionString, Exception failure)
   {
      var lent = BuilderOf(connectionString);
      return lent.IntegratedSecurity && failure is SqlException refused && IsARefusedLogin(refused) ? new WindowsLoginRefusedException(lent, refused) : null;
   }

   ///<summary>Whether one of the server's errors in <paramref name="failure"/> refuses a login: 18456, the login failed, which the server<br/>
   /// sends whatever the reason; 4060, the login may not open the database; 18452, the login is of an untrusted domain; 18470, the login is<br/>
   /// disabled.</summary>
   static bool IsARefusedLogin(SqlException failure) => failure.Errors.Cast<SqlError>().Any(it => it.Number is 18456 or 4060 or 18452 or 18470);

   internal override string SessionOf(SqlConnection openConnection) => openConnection.ClientConnectionId.ToString();

   internal override void ClearPool(string connectionString)
   {
      using var connection = new SqlConnection(connectionString);
      SqlConnection.ClearPool(connection);
   }
}
