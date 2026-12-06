using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A pool returns its database while a connection that outlived the pool, as a test's leaked one may, holds a lock it took in it, as<br/>
/// Compze's process locks are taken. The pool closes each connection it opened, and has the server reset each session it keeps, before it<br/>
/// returns a database, so the service doesn't look for sessions holding locks in it: the leaked connection's is no session of the pool's, and<br/>
/// stays. The service may create one database, so the next pool that reserves waits for the reset.</summary>
public class A_database_returned_by_a_pool_that_leaves_no_session_holding_locks_in_it : DbPoolServiceSpecification
{
   LeakedConnection _holdingALockItTook = null!;
   string _returned = "", _reservedNext = "";

   protected override int MaximumNumberOfDatabases => 1;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var holder = NewPool();
      _returned = await ConnectionStringOfTheDatabaseLentAsync(holder, "returned while a leaked connection holds a lock it took");
      _holdingALockItTook = await Instance.ConnectionHoldingALockItTookInAsync(_returned);
      holder.Dispose();
      _reservedNext = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved next");
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _holdingALockItTook.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   [PCT] public void the_next_pool_that_reserves_is_given_the_returned_database() =>
      Instance.DatabaseNamed(_reservedNext).Must().Be(Instance.DatabaseNamed(_returned));

   [PCT] public async Task the_service_left_the_leaked_session_holding_a_lock_running() =>
      (await Instance.HasEndedWithinAsync(_holdingALockItTook.Session, TimeSpan.Zero)).Must().BeFalse();
}
