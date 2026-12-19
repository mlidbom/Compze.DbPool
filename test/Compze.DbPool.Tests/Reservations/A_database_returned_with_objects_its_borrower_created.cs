using System.Data.Common;
using System.Diagnostics;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;

namespace Compze.DbPool.Tests.Reservations;

///<summary>Two pools borrow the same database in turn. On MySQL a schema is the database itself, so the borrower creates a table with<br/>
/// an auto-increment column and an enum, and a disabled scheduled event in the database it was lent.</summary>
[Collection(nameof(NonParallelCollection))]
public class A_database_returned_with_objects_its_borrower_created
{
   const string Reservation = "objects created by the borrower";

   [PCT] public void without_a_declared_schema_the_next_borrower_finds_none_of_the_objects() =>
      ObjectsLeftForTheNextBorrower(declareSchema: false).Must().BeEmpty();

   [PCT] public void with_a_declared_schema_the_return_is_refused_and_the_next_borrower_finds_none_of_the_objects() =>
      ObjectsLeftForTheNextBorrower(declareSchema: true).Must().BeEmpty();

   ///<summary>The service can lend another database while it resets one. Create the objects in each database we get until we get one<br/>
   /// back, so lending a fresh database cannot pass the check.</summary>
   static IReadOnlyList<string> ObjectsLeftForTheNextBorrower(bool declareSchema)
   {
      var returned = new HashSet<string>();
      var patience = Stopwatch.StartNew();
      while(patience.Elapsed < TimeSpan.FromSeconds(30))
      {
         using var pool = DbPoolTestBase.CreatePool();
         if(declareSchema) pool.DeclareSchema(Reservation, ["CREATE TABLE declared_by_the_pool (id int)"]);
         using(var connection = pool.DatabaseFor(Reservation).OpenConnection())
         {
            if(!returned.Add(connection.Database)) return ObjectsOfTheBorrowerIn(connection);
            CreateObjectsIn(connection);
         }

         if(declareSchema) AssertTheReturnReportsEachChange(pool);
      }

      throw new TimeoutException($"None of the {returned.Count} returned databases was lent again within {patience.Elapsed}.");
   }

   static void CreateObjectsIn(DbConnection connection)
   {
      using var command = connection.CreateCommand();
      switch(TestEnv.SqlLayer)
      {
         case SqlLayer.MsSql:
            command.CommandText = "CREATE SCHEMA [borrower's]]schema]";
            command.ExecuteNonQuery();
            command.CommandText = """
                                  CREATE SEQUENCE [borrower's]]schema].borrowed_numbers AS int;
                                  CREATE TYPE [borrower's]]schema].borrowed_id FROM int;
                                  CREATE TYPE [borrower's]]schema].borrowed_rows AS TABLE (id int PRIMARY KEY);
                                  CREATE XML SCHEMA COLLECTION [borrower's]]schema].borrowed_xml AS
                                     N'<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema"><xs:element name="item" type="xs:string"/></xs:schema>';
                                  """;
            command.ExecuteNonQuery();
            command.CommandText = """
                                  CREATE TABLE [borrower's]]schema].borrowed_table (
                                     id [borrower's]]schema].borrowed_id DEFAULT NEXT VALUE FOR [borrower's]]schema].borrowed_numbers,
                                     body xml([borrower's]]schema].borrowed_xml));
                                  """;
            break;
         case SqlLayer.PgSql:
            command.CommandText = """
                                  CREATE SCHEMA "borrower's schema";
                                  CREATE SEQUENCE "borrower's schema".borrowed_numbers;
                                  CREATE TYPE "borrower's schema".borrowed_colour AS ENUM ('red', 'green');
                                  CREATE TABLE "borrower's schema".borrowed_table (
                                     id bigint DEFAULT nextval('"borrower''s schema".borrowed_numbers'),
                                     colour "borrower's schema".borrowed_colour);
                                  """;
            break;
         case SqlLayer.MySql:
            command.CommandText = """
                                  CREATE TABLE borrowed_table (id int AUTO_INCREMENT PRIMARY KEY, colour enum('red','green'));
                                  CREATE EVENT borrowed_event ON SCHEDULE EVERY 1 DAY DISABLE DO SELECT 1;
                                  """;
            break;
         default: throw new UnreachableException();
      }

      command.ExecuteNonQuery();
   }

   static IReadOnlyList<string> ObjectsOfTheBorrowerIn(DbConnection connection)
   {
      using var command = connection.CreateCommand();
      command.CommandText = TestEnv.SqlLayer switch
      {
         SqlLayer.MsSql => """
                           SELECT name FROM sys.schemas WHERE name = N'borrower''s]schema'
                           UNION ALL SELECT name FROM sys.objects WHERE name IN ('borrowed_table', 'borrowed_numbers')
                           UNION ALL SELECT name FROM sys.types WHERE name IN ('borrowed_id', 'borrowed_rows')
                           UNION ALL SELECT name FROM sys.xml_schema_collections WHERE name = 'borrowed_xml'
                           """,
         SqlLayer.PgSql => """
                           SELECT nspname FROM pg_namespace WHERE nspname = 'borrower''s schema'
                           UNION ALL SELECT relname FROM pg_class WHERE relname IN ('borrowed_table', 'borrowed_numbers')
                           UNION ALL SELECT typname FROM pg_type WHERE typname = 'borrowed_colour'
                           """,
         SqlLayer.MySql => """
                           SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'borrowed_table'
                           UNION ALL SELECT EVENT_NAME FROM information_schema.EVENTS WHERE EVENT_SCHEMA = DATABASE() AND EVENT_NAME = 'borrowed_event'
                           """,
         _ => throw new UnreachableException()
      };
      using var reader = command.ExecuteReader();
      var left = new List<string>();
      while(reader.Read()) left.Add(reader.GetString(0));
      return left;
   }

   static void AssertTheReturnReportsEachChange(IDbPool pool)
   {
      var refusal = Record.Exception(pool.Dispose);
      var message = refusal?.Message ?? "";
      message.Must().Contain(Reservation).Contain("borrowed_table");
      switch(TestEnv.SqlLayer)
      {
         case SqlLayer.MsSql:
            message.Must().Contain("added: schema borrower's]schema")
                   .Contain("added: object borrower's]schema borrowed_numbers SO")
                   .Contain("added: type borrower's]schema borrowed_id")
                   .Contain("added: type borrower's]schema borrowed_rows")
                   .Contain("added: xml schema collection borrower's]schema borrowed_xml");
            break;
         case SqlLayer.PgSql:
            message.Must().Contain("added: schema borrower's schema")
                   .Contain("added: relation borrower's schema borrowed_numbers S")
                   .Contain("added: type borrower's schema borrowed_colour");
            break;
         case SqlLayer.MySql:
            message.Must().Contain("borrowed_event");
            break;
         default: throw new UnreachableException();
      }
   }
}
