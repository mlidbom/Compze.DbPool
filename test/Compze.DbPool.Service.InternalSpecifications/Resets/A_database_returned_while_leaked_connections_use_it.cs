using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A pool returns its database while connections that outlived the pool, as a test's leaked ones may, still use it: one holds a lock on<br/>
/// a table in it, in a transaction left open, one holds a lock it took, as Compze's process locks are taken, and one sits idle. The service<br/>
/// ends the sessions of the two that hold locks, whose locks would keep its reset of the database waiting, and leaves the idle one alone. The<br/>
/// service may create one database, so the next pool that reserves waits for the reset.</summary>
public class A_database_returned_while_leaked_connections_use_it : DbPoolServiceSpecification
{
   const string Table = "locked_by_a_leaked_connection";
   static readonly TimeSpan PatienceWithTheEndOfASession = TimeSpan.FromSeconds(10);

   OpenTransaction _holdingALockOnATable = null!;
   LeakedConnection _holdingALockItTook = null!, _idle = null!;
   string _returned = "", _reservedNext = "";

   protected override int MaximumNumberOfDatabases => 1;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var holder = NewPool();
      _returned = await holder.ConnectionStringForAsync("returned while leaked connections use it");
      await Instance.CreateTableAsync(_returned, Table);
      _holdingALockOnATable = await Instance.OpenTransactionHoldingALockOnAsync(_returned, Table);
      _holdingALockItTook = await Instance.ConnectionHoldingALockItTookInAsync(_returned);
      _idle = await Instance.IdleConnectionToAsync(_returned);
      holder.Dispose();
      _reservedNext = await NewPool().ConnectionStringForAsync("reserved next");
   }

   protected override async Task DisposeAsyncInternal()
   {
      await _holdingALockOnATable.DisposeAsync();
      await _holdingALockItTook.DisposeAsync();
      await _idle.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   [PCT] public void the_next_pool_that_reserves_is_given_the_returned_database() =>
      Instance.DatabaseNamed(_reservedNext).Must().Be(Instance.DatabaseNamed(_returned));

   [PCT] public async Task the_database_was_emptied() => (await Instance.HasTableAsync(_reservedNext, Table)).Must().BeFalse();

   [PCT] public async Task the_session_holding_a_lock_on_a_table_has_ended() =>
      (await Instance.HasEndedWithinAsync(_holdingALockOnATable.Session, PatienceWithTheEndOfASession)).Must().BeTrue();

   [PCT] public async Task the_session_holding_a_lock_it_took_has_ended() =>
      (await Instance.HasEndedWithinAsync(_holdingALockItTook.Session, PatienceWithTheEndOfASession)).Must().BeTrue();

   [PCT] public async Task the_idle_connection_is_still_open() =>
      (await Instance.HasEndedWithinAsync(_idle.Session, TimeSpan.Zero)).Must().BeFalse();
}
