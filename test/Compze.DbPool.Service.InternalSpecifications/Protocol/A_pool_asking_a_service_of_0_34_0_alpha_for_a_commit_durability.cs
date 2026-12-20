using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Protocol;

///<summary>A pool asks for its databases to commit <see cref="CommitDurability.Full"/> of a service of 0.34.0-alpha, as Magnus's machines run<br/>
/// until they are upgraded: such a service skips the property it doesn't know, opens the pool, and would lend its databases as their server<br/>
/// commits. It confirms no durability, so the pool's first reservation throws, rather than have the pool's databases commit otherwise than it<br/>
/// asked.</summary>
public class A_pool_asking_a_service_of_0_34_0_alpha_for_a_commit_durability : DbPoolServiceSpecification
{
   AServiceOf0_34_0OpeningPools? _olderService;
   NotSupportedException? _thrown;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _olderService = new AServiceOf0_34_0OpeningPools();
      PointThePoolsAt(_olderService.Address);
      _thrown = (await InvokingAsync(() => NewPool(durability: CommitDurability.Full).GetDatabase("asking an older service").OpenConnectionAsync()).Must().ThrowAsync<NotSupportedException>()).Which;
   }

   protected override async Task DisposeAsyncInternal()
   {
      await base.DisposeAsyncInternal();
      if(_olderService != null) await _olderService.DisposeAsync();
   }

   [PCT] public void the_reservation_throws_that_the_service_does_not_support_it_saying_that_it_did_not_confirm_the_durability_and_to_upgrade_it() =>
      _thrown!.Message.Must().Contain($"The DbPool service at {_olderService!.Address} didn't confirm that the pool's databases commit Full").Contain("Upgrade the service");
}
