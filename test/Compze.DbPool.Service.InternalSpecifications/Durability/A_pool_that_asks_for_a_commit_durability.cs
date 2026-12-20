using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Service.InternalSpecifications.Durability;

///<summary>A pool that asks for its databases to commit <see cref="CommitDurability.Full"/> or <see cref="CommitDurability.Delayed"/>: every<br/>
/// session of its database commits so, on every engine, whatever the server is set up to. On MySQL, whose server sets it for every database,<br/>
/// the service owns a second MySQL server, set up otherwise than the first, and lends from the one that commits so. The service may create<br/>
/// one database on each instance, so the pool after it, asking for <see cref="CommitDurability.Fastest"/>, is lent the same database on SQL<br/>
/// Server and PostgreSQL, committing <see cref="CommitDurability.Delayed"/>, and on MySQL one of the MySQL server that commits so.</summary>
public abstract class A_pool_that_asks_for_a_commit_durability : DbPoolServiceSpecification
{
   protected CommitDurability OfTheDatabaseLent { get; private set; }
   protected CommitDurability OfASessionHandedOutAgain { get; private set; }
   protected CommitDurability OfTheNextPoolAskingForTheFastest { get; private set; }

   protected abstract CommitDurability Asked { get; }

   protected override bool OwnsTheSecondMySqlServer => true;

   protected override int MaximumNumberOfDatabases => 1;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var database = NewPool(durability: Asked).GetDatabase("asking");
      OfTheDatabaseLent = await CommitDurabilityOfAConnectionToAsync(database);
      OfASessionHandedOutAgain = await CommitDurabilityOfAConnectionToAsync(database);
      await ReturnThePoolsAsync();
      OfTheNextPoolAskingForTheFastest = await CommitDurabilityOfAConnectionToAsync(NewPool(durability: CommitDurability.Fastest).GetDatabase("asking for the fastest"));
   }

   async Task<CommitDurability> CommitDurabilityOfAConnectionToAsync(IReservedDatabase database)
   {
      await using var connection = await database.OpenConnectionAsync();
      return await Instance.CommitDurabilityOfAsync(connection);
   }

   public class that_is_Full : A_pool_that_asks_for_a_commit_durability
   {
      protected override CommitDurability Asked => CommitDurability.Full;

      [PCT] public void the_database_lent_commits_Full() => OfTheDatabaseLent.Must().Be(CommitDurability.Full);
      [PCT] public void a_session_the_driver_hands_out_again_commits_Full() => OfASessionHandedOutAgain.Must().Be(CommitDurability.Full);
      [PCT] public void the_next_pool_asking_for_the_fastest_is_lent_a_database_that_commits_Delayed() => OfTheNextPoolAskingForTheFastest.Must().Be(CommitDurability.Delayed);
   }

   public class that_is_Delayed : A_pool_that_asks_for_a_commit_durability
   {
      protected override CommitDurability Asked => CommitDurability.Delayed;

      [PCT] public void the_database_lent_commits_Delayed() => OfTheDatabaseLent.Must().Be(CommitDurability.Delayed);
      [PCT] public void a_session_the_driver_hands_out_again_commits_Delayed() => OfASessionHandedOutAgain.Must().Be(CommitDurability.Delayed);
      [PCT] public void the_next_pool_asking_for_the_fastest_is_lent_a_database_that_commits_Delayed() => OfTheNextPoolAskingForTheFastest.Must().Be(CommitDurability.Delayed);
   }
}
