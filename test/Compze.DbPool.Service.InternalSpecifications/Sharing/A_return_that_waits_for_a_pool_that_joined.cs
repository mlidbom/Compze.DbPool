using Compze.DbPool.Service._private.Instances;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Sharing;

///<summary>A pool shares the reservation of its database, which another pool joins, and is returned while that one stays open: the return waits<br/>
/// at the service for the pool that joined to end.</summary>
public abstract class A_return_that_waits_for_a_pool_that_joined : DbPoolServiceSpecification
{
   readonly CancellationTokenSource _endingTheConnectionOfTheReturn = new();
   PoolTakenStepByStep _sharing = null!, _joined = null!;
   Task _return = null!;

   ///<summary>Short, so that the return waits no longer than half of it.</summary>
   protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(5);

   protected virtual TimeSpan ReservationLength => TimeSpan.FromMinutes(2);

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _sharing = new PoolTakenStepByStep(Instance.Served().Engine, returnsNoSessionHoldingLocks: true, ReservationLength);
      _joined = new PoolTakenStepByStep(Instance.Served().Engine, returnsNoSessionHoldingLocks: true);
      await _joined.JoinAsync(await _sharing.ShareAsync("shared"));
      _return = _sharing.ReturnAsync(_endingTheConnectionOfTheReturn.Token);
      await SnapshotOnceTheInstanceAsync(it => _return.IsCompleted || it.RequestsWaiting == 1);
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _joined.DisposeAsync();
      await _sharing.DisposeAsync();
      await _return.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      _endingTheConnectionOfTheReturn.Dispose();
      await base.DisposeAsyncInternal();
   }

   ///<summary>Its client got no answer, and makes the return again: the answer to that is the one it reads.</summary>
   public class made_again_as_the_connection_it_came_over_ended : A_return_that_waits_for_a_pool_that_joined
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await _endingTheConnectionOfTheReturn.CancelAsync();
         await InvokingAsync(() => _return).Must().ThrowAsync<OperationCanceledException>();
      }

      [PCT] public async Task is_refused_saying_that_the_pool_that_joined_was_still_open() =>
         (await InvokingAsync(() => _sharing.ReturnAsync()).Must().ThrowAsync<Exception>()).Which.Message.Must().Contain("while a pool of another process that joined it was still open");
   }

   ///<summary>The service takes the pool back as that connection ends, so there is nothing left to return.</summary>
   public class whose_pool_loses_the_connection_holding_it_open : A_return_that_waits_for_a_pool_that_joined
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await _sharing.EndTheConnectionHoldingItOpenAsync();
         await _return;
      }

      [PCT] public async Task leaves_the_database_to_be_lent_again() =>
         (await SnapshotOnceTheInstanceAsync(it => it.Databases.All(database => database.State == PoolDatabaseState.Ready))).Pools.Must().HaveCount(1);
   }

   ///<summary>The return came before the reservation ended, and waits for five seconds, longer than the reservation lasts: so the reservation<br/>
   /// ends while it waits.</summary>
   public class past_the_end_of_the_reservation : A_return_that_waits_for_a_pool_that_joined
   {
      string _whyItWasRefused = "";

      protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(30);
      protected override TimeSpan ReservationLength => TimeSpan.FromSeconds(4);

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _whyItWasRefused = (await InvokingAsync(() => _return).Must().ThrowAsync<Exception>()).Which.Message;
      }

      [PCT] public void is_refused_saying_that_the_pool_that_joined_was_still_open() => _whyItWasRefused.Must().Contain("while a pool of another process that joined it was still open");

      [PCT] public async Task leaves_the_database_to_be_lent_again_not_retired() =>
         (await SnapshotOnceTheInstanceAsync(it => it.Databases.All(database => database.State is PoolDatabaseState.Ready or PoolDatabaseState.Retired))).Databases.Must().Satisfy(it => it.Single().State == PoolDatabaseState.Ready);
   }
}
