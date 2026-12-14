using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Durability;

///<summary>A pool that asks for <see cref="CommitDurability.Fastest"/>, as one does that names no durability: on SQL Server and PostgreSQL,<br/>
/// whose databases commit as each pool asks, its databases commit <see cref="CommitDurability.Delayed"/>, however the server is set up. On<br/>
/// MySQL, whose server sets it for every database, the service lends it from a MySQL server whose commits don't wait, wherever its<br/>
/// configuration names it, and else from the first, committing as that server is set up.</summary>
public abstract class A_pool_that_asks_for_the_fastest_commit_durability : DbPoolServiceSpecification
{
   protected CommitDurability AsTheFirstServerIs { get; private set; }
   protected CommitDurability OfTheDatabaseLent { get; private set; }
   protected CommitDurability OfASessionHandedOutAgain { get; private set; }

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      AsTheFirstServerIs = await Instance.CommitDurabilityAsTheServerIsAsync();
      var database = NewPool().DatabaseFor("asking for the fastest");
      OfTheDatabaseLent = await CommitDurabilityOfAConnectionToAsync(database);
      OfASessionHandedOutAgain = await CommitDurabilityOfAConnectionToAsync(database);
   }

   async Task<CommitDurability> CommitDurabilityOfAConnectionToAsync(IReservedDatabase database)
   {
      await using var connection = await database.OpenConnectionAsync();
      return await Instance.CommitDurabilityOfAsync(connection);
   }

   ///<summary>On MySQL, the service owns a second MySQL server, after the first, set up otherwise than it: one of the two doesn't wait. On SQL<br/>
   /// Server and PostgreSQL, the service owns the one instance.</summary>
   public class from_a_service_owning_a_server_whose_commits_dont_wait : A_pool_that_asks_for_the_fastest_commit_durability
   {
      protected override bool OwnsTheSecondMySqlServer => true;

      [PCT] public void the_database_lent_commits_Delayed() => OfTheDatabaseLent.Must().Be(CommitDurability.Delayed);
      [PCT] public void a_session_the_driver_hands_out_again_commits_Delayed() => OfASessionHandedOutAgain.Must().Be(CommitDurability.Delayed);
   }

   ///<summary>The service owns one MySQL server, however it is set up.</summary>
   public class from_a_service_owning_one_MySQL_server : A_pool_that_asks_for_the_fastest_commit_durability
   {
      protected override async Task InitializeAsyncInternal()
      {
         Assert.SkipUnless(Instance.Layer == SqlLayer.MySql, "SQL Server and PostgreSQL commit as each pool asks: only a MySQL server sets it for every database.");
         await base.InitializeAsyncInternal();
      }

      [PCT] public void the_database_lent_commits_as_that_server_is_set_up() => OfTheDatabaseLent.Must().Be(AsTheFirstServerIs);
   }
}
