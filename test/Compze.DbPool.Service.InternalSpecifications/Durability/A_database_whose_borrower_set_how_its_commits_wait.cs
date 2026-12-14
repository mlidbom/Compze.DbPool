using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Durability;

///<summary>A borrower sets its database to commit otherwise than the server is set up, as a test may with its own SQL, on SQL Server and<br/>
/// PostgreSQL, and returns it: the service sets it back, so that the next pool to borrow it, asking for no durability, gets the server's. The<br/>
/// service may create one database only, so the next pool is lent the same one, on a session of its own, as another process would be.</summary>
public abstract class A_database_whose_borrower_set_how_its_commits_wait : DbPoolServiceSpecification
{
   const string ReservationName = "set by its borrower";

   protected CommitDurability AsTheServerIs { get; private set; }
   protected CommitDurability SetByItsBorrower { get; private set; }
   protected CommitDurability OfTheNextBorrower { get; private set; }

   protected override int MaximumNumberOfDatabases => 1;

   protected virtual void Declare(IDbPool pool) {}

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipWhen(Instance.Layer == SqlLayer.MySql, "A MySQL server sets how its commits wait for every database on it: a borrower can set it for none.");
      await base.InitializeAsyncInternal();
      AsTheServerIs = await Instance.CommitDurabilityAsTheServerIsAsync();
      var otherwise = AsTheServerIs == CommitDurability.Full ? CommitDurability.Delayed : CommitDurability.Full;
      var borrower = NewPool();
      Declare(borrower);
      var database = borrower.DatabaseFor(ReservationName);
      await Instance.SessionOfAConnectionFromTheDriversPoolAsync(database, Instance.StatementSettingTheDatabaseToCommit(otherwise));
      await TheSqlInstance.ClearTheDriverPoolsOfThisProcessAsync();
      SetByItsBorrower = await CommitDurabilityOfAConnectionToAsync(database);
      await ReturnThePoolsAsync();
      await TheSqlInstance.ClearTheDriverPoolsOfThisProcessAsync();
      var nextBorrower = NewPool();
      Declare(nextBorrower);
      OfTheNextBorrower = await CommitDurabilityOfAConnectionToAsync(nextBorrower.DatabaseFor(ReservationName));
   }

   async Task<CommitDurability> CommitDurabilityOfAConnectionToAsync(IReservedDatabase database)
   {
      await using var connection = await database.OpenConnectionAsync();
      return await Instance.CommitDurabilityOfAsync(connection);
   }

   ///<summary>Returned with no tables, the service resets it.</summary>
   public class lent_with_no_tables : A_database_whose_borrower_set_how_its_commits_wait
   {
      [PCT] public void its_borrower_had_it_commit_otherwise_than_the_server_is_set_up() => SetByItsBorrower.Must().NotBe(AsTheServerIs);
      [PCT] public void the_next_pool_to_borrow_it_gets_it_committing_as_the_server_is() => OfTheNextBorrower.Must().Be(AsTheServerIs);
   }

   ///<summary>Returned with the tables its pool declared, the service empties it, keeping them.</summary>
   public class lent_with_the_tables_its_pool_declared : A_database_whose_borrower_set_how_its_commits_wait
   {
      protected override void Declare(IDbPool pool) => pool.DeclareSchema(ReservationName, [TheSqlInstance.StatementCreating("declared")]);

      [PCT] public void its_borrower_had_it_commit_otherwise_than_the_server_is_set_up() => SetByItsBorrower.Must().NotBe(AsTheServerIs);
      [PCT] public void the_next_pool_to_borrow_it_gets_it_committing_as_the_server_is() => OfTheNextBorrower.Must().Be(AsTheServerIs);
   }
}
