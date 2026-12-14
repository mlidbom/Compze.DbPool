using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Durability;

///<summary>A pool asking for its databases to commit <see cref="CommitDurability.Fastest"/> joins the reservation of a pool that asked for them to commit<br/>
/// <see cref="CommitDurability.Full"/>: the database commits as the pool that shares it asked, so the service refuses the join, rather than<br/>
/// lend the pool that joins a database that commits otherwise than it asked. On MySQL the service owns a second server, so that each pool<br/>
/// may be lent from the one that commits as it asks.</summary>
public class A_pool_joining_a_reservation_whose_pool_asked_for_another_commit_durability : DbPoolServiceSpecification
{
   const string ReservationName = "shared committing Full";
   string _refusal = "";

   protected override bool OwnsTheSecondMySqlServer => true;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var shared = await NewPool(durability: CommitDurability.Full).DatabaseFor(ReservationName).SharedWithAnotherProcessAsync();
      _refusal = (await InvokingAsync(() => NewPool().DatabaseFor(shared).OpenConnectionAsync()).Must().ThrowAsync<Exception>()).Which.Message;
   }

   [PCT] public void the_join_is_refused_saying_that_a_pool_that_joins_a_reservation_asks_for_the_commit_durability_of_the_pool_that_shares_it() =>
      _refusal.Must().StartWith("The DbPool service refused:").Contain("commit durability");
}
