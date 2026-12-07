using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A pool's borrower creates a table in its database on a connection from the process's driver pool, closes it, so that it goes back<br/>
/// into the driver's pool, and the pool returns the database: the process keeps the idle connection open, for its next borrower of the<br/>
/// database to reuse, while the service empties the database and lends it again. The service may create one database, so the next pool that<br/>
/// reserves is lent the same one. Each borrower's driver pool holds one physical connection, so a kept session is the one handed out again.</summary>
public class A_database_whose_borrower_left_its_connection_in_the_drivers_pool : DbPoolServiceSpecification
{
   const string Table = "created_by_the_first_borrower";

   string _returned = "", _reservedNext = "";
   SqlSession _firstBorrowersSession = null!, _nextBorrowersSession = null!;

   protected override int MaximumNumberOfDatabases => 1;

   ///<summary>What the first borrower runs on its connection besides creating <see cref="Table"/>.</summary>
   protected virtual IReadOnlyList<string> TheFirstBorrowersOtherStatements => [];

   ///<summary>What happens once the first pool has returned the database, before the next pool reserves.</summary>
   protected virtual Task OnceTheFirstPoolReturnedTheDatabaseAsync() => Task.CompletedTask;

   ///<summary>The connection string of the database the next pool reserves as its first connection opens: asynchronously,<br/>
   /// unless a nested specification reserves otherwise.</summary>
   private protected virtual Task<string> TheNextPoolReservesAsync(IReservedDatabase database) => ConnectionStringOfTheDatabaseLentAsync(database);

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var first = Instance.WithOneConnectionInTheDriversPool(NewPool().DatabaseFor("the first borrower's"));
      _returned = await ConnectionStringOfTheDatabaseLentAsync(first);
      _firstBorrowersSession = await Instance.SessionOfAConnectionFromTheDriversPoolAsync(first, [TheSqlInstance.StatementCreating(Table), ..TheFirstBorrowersOtherStatements]);
      await ReturnThePoolsAsync();
      await OnceTheFirstPoolReturnedTheDatabaseAsync();
      var next = Instance.WithOneConnectionInTheDriversPool(NewPool().DatabaseFor("the next borrower's"));
      _reservedNext = await TheNextPoolReservesAsync(next);
      _nextBorrowersSession = await Instance.SessionOfAConnectionFromTheDriversPoolAsync(next);
   }

   [PCT] public void the_next_pool_that_reserves_is_lent_the_returned_database() =>
      Instance.DatabaseNamed(_reservedNext).Must().Be(Instance.DatabaseNamed(_returned));

   [PCT] public async Task the_service_emptied_the_database_before_lending_it_again() => (await Instance.HasTableAsync(_reservedNext, Table)).Must().BeFalse();

   [PCT] public void the_next_borrowers_connection_is_the_first_borrowers() =>
      new { First = _firstBorrowersSession.Identity, Next = _nextBorrowersSession.Identity }.Must().Satisfy(it => it.First == it.Next);

   ///<summary>The server ends the first borrower's session, which the process keeps, before the next pool reserves, as an administrator may, or<br/>
   /// another process's borrower of the database that ends every session in it: the process checks the sessions it kept as it is lent the<br/>
   /// database again, as Npgsql would hand the ended one out as it is, and its first statement would fail.</summary>
   public class whose_session_the_server_ended_before_the_next_pool_reserved : A_database_whose_borrower_left_its_connection_in_the_drivers_pool
   {
      bool _endedWithinTenSeconds;

      protected override async Task OnceTheFirstPoolReturnedTheDatabaseAsync()
      {
         await Instance.EndAsync(_firstBorrowersSession);
         _endedWithinTenSeconds = await Instance.HasEndedWithinAsync(_firstBorrowersSession, TimeSpan.FromSeconds(10));
      }

      [PCT] public void the_next_pool_that_reserves_is_lent_the_returned_database_too() =>
         new { Next = Instance.DatabaseNamed(_reservedNext), Returned = Instance.DatabaseNamed(_returned), EndedWithinTenSeconds = _endedWithinTenSeconds }
           .Must().Satisfy(it => it.Next == it.Returned && it.EndedWithinTenSeconds);

      [PCT] public void the_next_borrowers_connection_is_a_new_one_that_runs_statements() =>
         new { First = _firstBorrowersSession.Identity, Next = _nextBorrowersSession.Identity }.Must().Satisfy(it => it.First != it.Next);

      ///<summary>The process checks the sessions it kept on the thread that reserves, rather than awaiting the check.</summary>
      public class and_the_next_pool_reserves_synchronously : whose_session_the_server_ended_before_the_next_pool_reserved
      {
         private protected override Task<string> TheNextPoolReservesAsync(IReservedDatabase database) =>
            Task.FromResult(ConnectionStringOfTheDatabaseLent(database));

         [PCT] public void the_next_borrowers_connection_is_a_new_one_that_runs_statements_too() =>
            new { First = _firstBorrowersSession.Identity, Next = _nextBorrowersSession.Identity }.Must().Satisfy(it => it.First != it.Next);
      }
   }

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
