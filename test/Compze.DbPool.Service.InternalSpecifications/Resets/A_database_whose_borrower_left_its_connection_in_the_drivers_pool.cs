using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A pool's borrower creates a table in its database on a connection from the process's driver pool, closes it, so that it goes back<br/>
/// into the driver's pool, and the pool returns the database: on SQL Server the process keeps the idle connection open, for its next<br/>
/// borrower of the database to reuse, while the service empties the database and lends it again; on PostgreSQL and MySQL it closes it. The<br/>
/// service may create one database, so the next pool that reserves is lent the same one.</summary>
public class A_database_whose_borrower_left_its_connection_in_the_drivers_pool : DbPoolServiceSpecification
{
   const string Table = "created_by_the_first_borrower";

   string _returned = "", _reservedNext = "";
   SqlSession _firstBorrowersSession = null!, _nextBorrowersSession = null!;

   protected override int MaximumNumberOfDatabases => 1;

   ///<summary>What the first borrower runs on its connection besides creating <see cref="Table"/>.</summary>
   protected virtual IReadOnlyList<string> TheFirstBorrowersOtherStatements => [];

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var first = NewPool();
      _returned = await ConnectionStringOfTheDatabaseLentAsync(first, "the first borrower's");
      _firstBorrowersSession = await Instance.SessionOfAConnectionFromTheDriversPoolAsync(first.DatabaseFor("the first borrower's"), [TheSqlInstance.StatementCreating(Table), ..TheFirstBorrowersOtherStatements]);
      await ReturnThePoolsAsync();
      var next = NewPool();
      _reservedNext = await ConnectionStringOfTheDatabaseLentAsync(next, "the next borrower's");
      _nextBorrowersSession = await Instance.SessionOfAConnectionFromTheDriversPoolAsync(next.DatabaseFor("the next borrower's"));
   }

   [PCT] public void the_next_pool_that_reserves_is_lent_the_returned_database() =>
      Instance.DatabaseNamed(_reservedNext).Must().Be(Instance.DatabaseNamed(_returned));

   [PCT] public async Task the_service_emptied_the_database_before_lending_it_again() => (await Instance.HasTableAsync(_reservedNext, Table)).Must().BeFalse();

   [PCT] public void the_next_borrowers_connection_is_the_first_borrowers_on_SQL_Server_and_a_new_one_on_PostgreSQL_and_MySQL() =>
      new { Layer = Instance.Layer, First = _firstBorrowersSession.Identity, Next = _nextBorrowersSession.Identity }
        .Must().Satisfy(it => (it.First == it.Next) == (it.Layer == SqlLayer.MsSql));

   ///<summary>Turning read-committed snapshot isolation back on, as the service's reset of a SQL Server database does, needs the database to<br/>
   /// itself: it ends the first borrower's idle connection, which the process kept, and the driver gives the next borrower a new one.</summary>
   public class that_turned_read_committed_snapshot_isolation_off : A_database_whose_borrower_left_its_connection_in_the_drivers_pool
   {
      protected override IReadOnlyList<string> TheFirstBorrowersOtherStatements => ["ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT OFF"];

      protected override async Task InitializeAsyncInternal()
      {
         Assert.SkipUnless(Instance.Layer == SqlLayer.MsSql, "Read-committed snapshot isolation is a setting of SQL Server's databases.");
         await base.InitializeAsyncInternal();
      }

      [PCT] public void the_next_pool_that_reserves_is_lent_the_returned_database_too() =>
         Instance.DatabaseNamed(_reservedNext).Must().Be(Instance.DatabaseNamed(_returned));

      [PCT] public async Task the_service_turned_it_back_on_before_lending_the_database_again() => (await Instance.ReadCommittedSnapshotIsOnInAsync(_reservedNext)).Must().BeTrue();

      [PCT] public void the_next_borrowers_connection_is_a_new_one() =>
         new { First = _firstBorrowersSession.Identity, Next = _nextBorrowersSession.Identity }.Must().Satisfy(it => it.First != it.Next);
   }
}
