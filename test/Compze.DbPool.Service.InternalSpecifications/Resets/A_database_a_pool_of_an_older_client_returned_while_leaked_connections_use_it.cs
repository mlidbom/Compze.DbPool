using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A pool of an older client, which handed out connection strings, returns its database while connections that outlived the pool, as a<br/>
/// test's leaked ones may, still use it: one holds a lock on a table in it, in a transaction left open, one holds a lock it took, as Compze's<br/>
/// process locks are taken, and one sits idle. The service ends the sessions of the two that hold locks, whose locks would keep its reset of<br/>
/// the database waiting, and leaves the idle one alone. The service may create one database, so the next pool that reserves waits for the reset.</summary>
public class A_database_a_pool_of_an_older_client_returned_while_leaked_connections_use_it : DbPoolServiceSpecification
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
      var holder = NewPoolOfAnOlderClient();
      _returned = await holder.ConnectionStringForAsync("returned while leaked connections use it");
      await Instance.CreateTableAsync(_returned, Table);
      _holdingALockOnATable = await Instance.OpenTransactionHoldingALockOnAsync(_returned, Table);
      _holdingALockItTook = await Instance.ConnectionHoldingALockItTookInAsync(_returned);
      _idle = await Instance.IdleConnectionToAsync(_returned);
      await holder.ReturnAsync();
      _reservedNext = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved next");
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
