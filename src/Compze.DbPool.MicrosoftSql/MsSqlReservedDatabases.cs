using Compze.DbPool._internal;
using Compze.DbPool.MicrosoftSql._private;
using Microsoft.Data.SqlClient;

namespace Compze.DbPool.MicrosoftSql;

///<summary>What the SQL Server databases of a pool, <c>IDbPool.NewMsSql()</c>, take from the driver: its connection settings.</summary>
public static class MsSqlReservedDatabases
{
   extension(IReservedDatabase<SqlConnection> @this)
   {
      ///<summary>The same database, whose connections open with the settings <paramref name="settings"/> sets on the driver's empty connection string<br/>
      /// builder, as well as this one's: the pool applies them to the connection string it was lent, which it never tells. Connections with<br/>
      /// other settings come from another pool of the driver's, or from none, with <c>Pooling</c> off.</summary>
      ///<exception cref="ArgumentException">The settings change what the pool decides: the server, the database, the login, or whether an<br/>
      /// open connection tells its password.</exception>
      public IReservedDatabase<SqlConnection> WithConnectionSettings(Action<SqlConnectionStringBuilder> settings)
      {
         var builder = new SqlConnectionStringBuilder();
         settings(builder);
         return ReservedDatabases.WithConnectionSettings(@this, MsSqlDriver.Instance.SettingsSetOn(builder));
      }
   }
}
