using System.Data.Common;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Lending;

///<summary>The service can lend only one database. The next borrower gets the same tables, including one whose files<br/>
/// the first borrower grew past a MiB and two small tables that reference it directly and indirectly.</summary>
public class A_PostgreSQL_database_returned_with_a_large_table : DbPoolServiceSpecification
{
   const long OneMiB = 1024 * 1024;
   protected override int MaximumNumberOfDatabases => 1;

   (uint Table, long Bytes, uint ReferencingFile, uint UnrelatedFile) _before, _after;
   int _nextIdentity;

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.PgSql, "PostgreSQL replaces a table's files on TRUNCATE.");
      await base.InitializeAsyncInternal();
      await using(var first = await BorrowAsync())
      {
         await using var command = first.CreateCommand();
         command.CommandText = """
                               INSERT INTO grown (payload) SELECT repeat('x', 200) FROM generate_series(1, 10000);
                               INSERT INTO direct_reference VALUES (1);
                               INSERT INTO indirect_reference VALUES (1);
                               INSERT INTO unrelated VALUES (1);
                               """;
         await command.ExecuteNonQueryAsync();
         _before = await FilesOfAsync(first);
         _before.Bytes.Must().Satisfy(it => it > OneMiB);
      }

      await ReturnThePoolsAsync();
      await using var next = await BorrowAsync();
      _after = await FilesOfAsync(next);
      await using var insert = next.CreateCommand();
      insert.CommandText = "INSERT INTO grown DEFAULT VALUES RETURNING id";
      _nextIdentity = (int)(await insert.ExecuteScalarAsync())!;
   }

   Task<DbConnection> BorrowAsync()
   {
      var pool = NewPool();
      pool.DeclareSchema("growth",
                         ["CREATE TABLE grown (id int GENERATED ALWAYS AS IDENTITY PRIMARY KEY, payload text)",
                          "CREATE TABLE direct_reference (id int PRIMARY KEY REFERENCES grown)",
                          "CREATE TABLE indirect_reference (id int REFERENCES direct_reference)",
                          "CREATE TABLE unrelated (id int)"]);
      return pool.DatabaseFor("growth").OpenConnectionAsync();
   }

   static async Task<(uint Table, long Bytes, uint ReferencingFile, uint UnrelatedFile)> FilesOfAsync(DbConnection connection)
   {
      await using var command = connection.CreateCommand();
      command.CommandText = """
                            SELECT 'grown'::regclass::oid, pg_total_relation_size('grown'),
                                   pg_relation_filenode('indirect_reference'), pg_relation_filenode('unrelated')
                            """;
      await using var reader = await command.ExecuteReaderAsync();
      Assert.True(await reader.ReadAsync());
      return (await reader.GetFieldValueAsync<uint>(0), reader.GetInt64(1), await reader.GetFieldValueAsync<uint>(2), await reader.GetFieldValueAsync<uint>(3));
   }

   [PCT] public void the_next_borrower_gets_the_same_table_with_less_than_a_MiB_of_files() =>
      _after.Must().Satisfy(it => it.Table == _before.Table && it.Bytes < OneMiB);

   [PCT] public void the_indirectly_referencing_table_is_truncated_and_the_unrelated_one_keeps_its_file() =>
      _after.Must().Satisfy(it => it.ReferencingFile != _before.ReferencingFile && it.UnrelatedFile == _before.UnrelatedFile);

   [PCT] public void the_next_borrowers_first_row_gets_the_first_identity() => _nextIdentity.Must().Be(1);
}
