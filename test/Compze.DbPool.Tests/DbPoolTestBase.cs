using System.Data.Common;
using Compze.DbPool.MicrosoftSql;
using Compze.DbPool.MySql;
using Compze.DbPool.PostgreSql;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using Xunit;
using System.Diagnostics;

namespace Compze.DbPool.Tests;

public abstract class DbPoolTestBase : UniversalTestBase
{
   protected IDbPool Pool { get; } = CreatePool();
   protected override void DisposeInternal() => Pool.Dispose();

   ///<summary>A new pool of the SQL layer the specification runs on, created as a consumer creates one.</summary>
   internal static IDbPool CreatePool(TimeSpan? reservationLength = null) => TestEnv.SqlLayer switch
   {
      SqlLayer.MsSql => IDbPool.MsSql(reservationLength),
      SqlLayer.PgSql => IDbPool.PgSql(reservationLength),
      SqlLayer.MySql => IDbPool.MySql(reservationLength),
      _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>Opens a connection to the database <paramref name="pool"/> holds for <paramref name="reservationName"/>, runs<br/>
   /// <paramref name="func"/> on it, and closes it.</summary>
   protected static void UseConnection(string reservationName, IDbPool pool, Action<DbConnection> func)
   {
      using var connection = pool.DatabaseFor(reservationName).OpenConnection();
      func(connection);
   }

   ///<summary>The name of the database <paramref name="pool"/> holds for <paramref name="reservationName"/>, on its server: reserved by the<br/>
   /// first connection opened to it, as this opens one, and closes it.</summary>
   protected static string NameOfTheDatabaseFor(string reservationName, IDbPool pool)
   {
      using var connection = pool.DatabaseFor(reservationName).OpenConnection();
      return connection.Database;
   }

   ///<summary><see cref="NameOfTheDatabaseFor"/>, reserving asynchronously.</summary>
   protected static async Task<string> NameOfTheDatabaseForAsync(string reservationName, IDbPool pool)
   {
      await using var connection = await pool.DatabaseFor(reservationName).OpenConnectionAsync(TestContext.Current.CancellationToken);
      return connection.Database;
   }

   ///<summary>The database this pool holds for <paramref name="reservationName"/>, whose connections the provider opens as physical connections<br/>
   /// of their own, closed as they are disposed: nothing else ever uses one, nor does the provider's pool keep it.</summary>
   protected IReservedDatabase DatabaseOutsideTheProvidersPool(string reservationName) => WithConnectionSettings(Pool.DatabaseFor(reservationName), it => it["Pooling"] = false);

   ///<summary><paramref name="database"/>, of the SQL layer the specification runs on, with the connection settings <paramref name="settings"/> sets<br/>
   /// on its provider's connection string builder: <c>WithConnectionSettings</c> of the layer's package.</summary>
   protected static IReservedDatabase WithConnectionSettings(IReservedDatabase database, Action<DbConnectionStringBuilder> settings) => TestEnv.SqlLayer switch
   {
      SqlLayer.MsSql => ((IReservedDatabase<SqlConnection>)database).WithConnectionSettings(settings),
      SqlLayer.PgSql => ((IReservedDatabase<NpgsqlConnection>)database).WithConnectionSettings(settings),
      SqlLayer.MySql => ((IReservedDatabase<MySqlConnection>)database).WithConnectionSettings(settings),
      _ => throw new UnreachableException($"{TestEnv.SqlLayer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>Runs <paramref name="commands"/> synchronous commands on <paramref name="connection"/>, one after the other, each selecting<br/>
   /// <c>'synchronously'</c>, and returns their results.</summary>
   protected static IReadOnlyList<object?> ResultsOfSynchronousCommandsOneAfterTheOther(DbConnection connection, int commands) =>
      [..Enumerable.Range(0, commands).Select(_ =>
      {
         using var command = connection.CreateCommand();
         command.CommandText = "select 'synchronously'";
         return command.ExecuteScalar();
      })];

}
