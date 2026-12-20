using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A view bound to a table prevents SQL Server from dropping that table. The service can lend only one database,<br/>
/// so retiring the database and lending another would fail this check.</summary>
public class A_SQL_Server_database_returned_with_a_schema_bound_view : DbPoolServiceSpecification
{
   protected override int MaximumNumberOfDatabases => 1;

   string _first = "", _next = "";

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.MsSql, "SQL Server's schema binding prevents dropping a table.");
      await base.InitializeAsyncInternal();
      _first = await CreateTableAndViewInTheDatabaseAsync();
      await ReturnThePoolsAsync();
      _next = await CreateTableAndViewInTheDatabaseAsync();
   }

   async Task<string> CreateTableAndViewInTheDatabaseAsync()
   {
      await using var connection = await NewPool().GetDatabase("schema binding").OpenConnectionAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = "CREATE TABLE dbo.borrowed_table (id int)";
      await command.ExecuteNonQueryAsync();
      command.CommandText = "CREATE VIEW dbo.borrowed_view WITH SCHEMABINDING AS SELECT id FROM dbo.borrowed_table";
      await command.ExecuteNonQueryAsync();
      return connection.Database;
   }

   [PCT] public void the_next_borrower_can_create_the_table_and_view_again_in_the_same_database() => _next.Must().Be(_first);
}
