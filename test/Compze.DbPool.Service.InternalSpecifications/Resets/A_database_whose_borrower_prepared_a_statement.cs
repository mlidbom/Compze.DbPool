using System.Data.Common;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A borrower created a table, and prepared a statement that reads it on its connection, through the pool, and its pool returned the<br/>
/// database: the process keeps the connection's session. The service may create one database only, so the next pool of the process that<br/>
/// reserves is lent that database again, emptied, and its first connection gets the kept session. A returned database holds nothing of its<br/>
/// borrower's, prepared statements included: Npgsql keeps them through the reset it sends, and a later statement prepared from the same SQL<br/>
/// against other columns failed with 0A000, "cached plan must not change result type".</summary>
public class A_database_whose_borrower_prepared_a_statement : DbPoolServiceSpecification
{
   const string Table = "read_by_a_prepared_statement";
   const string TheStatement = $"SELECT * FROM {Table}";

   protected override int MaximumNumberOfDatabases => 1;

   public class lent_again_to_its_process_whose_next_borrower_creates_the_table_anew_with_another_column_and_prepares_the_same_statement : A_database_whose_borrower_prepared_a_statement
   {
      Exception? _whatTheStatementThrew;
      int _columnsItRead;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await using(var connection = await NewPool().DatabaseFor("prepared first").OpenConnectionAsync())
         {
            await ExecuteAsync(connection, $"CREATE TABLE {Table} (id int)");
            await ColumnsReadByThePreparedStatementAsync(connection);
         }
         await ReturnThePoolsAsync();

         await using var connectionOfTheNextBorrower = await NewPool().DatabaseFor("prepared next").OpenConnectionAsync();
         await ExecuteAsync(connectionOfTheNextBorrower, $"CREATE TABLE {Table} (id int, added int)");
         _whatTheStatementThrew = await Record.ExceptionAsync(async () => _columnsItRead = await ColumnsReadByThePreparedStatementAsync(connectionOfTheNextBorrower));
      }

      [PCT] public void the_statement_prepared_anew_runs() => _whatTheStatementThrew.Must().BeNull();
      [PCT] public void it_reads_both_columns_of_the_table_created_anew() => _columnsItRead.Must().Be(2);
   }

   static async Task ExecuteAsync(DbConnection connection, string sql)
   {
      await using var command = connection.CreateCommand();
      command.CommandText = sql;
      await command.ExecuteNonQueryAsync();
   }

   ///<summary>Prepares <see cref="TheStatement"/> on <paramref name="connection"/>, runs it, and returns how many columns it read.</summary>
   static async Task<int> ColumnsReadByThePreparedStatementAsync(DbConnection connection)
   {
      await using var command = connection.CreateCommand();
      command.CommandText = TheStatement;
      await command.PrepareAsync();
      await using var reader = await command.ExecuteReaderAsync();
      return reader.FieldCount;
   }
}
