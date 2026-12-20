using Compze.DbPool._internal;
using Compze.DbPool.PostgreSql._private;
using Npgsql;

namespace Compze.DbPool.PostgreSql;

///<summary>What the PostgreSQL databases of a pool, <c>IDbPool.NewPgSql()</c>, take from the driver: its connection settings.</summary>
public static class PgSqlReservedDatabases
{
   extension(IReservedDatabase<NpgsqlConnection> @this)
   {
      ///<summary>The same database, whose connections open with the settings <paramref name="settings"/> sets on the driver's empty connection string<br/>
      /// builder, as well as this one's: the pool applies them to the connection string it was lent, which it never tells. Connections with<br/>
      /// other settings come from another pool of the driver's, or from none, with <c>Pooling</c> off.</summary>
      ///<exception cref="ArgumentException">The settings change what the pool decides: the server, the database, the login, or whether an<br/>
      /// open connection tells its password.</exception>
      public IReservedDatabase<NpgsqlConnection> WithConnectionSettings(Action<NpgsqlConnectionStringBuilder> settings)
      {
         var builder = new NpgsqlConnectionStringBuilder();
         settings(builder);
         return ReservedDatabases.WithConnectionSettings(@this, PgSqlDriver.Instance.SettingsSetOn(builder));
      }
   }
}
