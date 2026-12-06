using System.Diagnostics;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A database set up with the tables its pool declared, which a session stays connected to, as a test's leaked connection does, and<br/>
/// which its pool, of an older client that handed out connection strings, returned once: the service's check of the return looked for the sessions holding locks in it, and SQL Server planned that<br/>
/// look for the few sessions and locks the instance had then, and keeps the plan. The service may create one database, so the pool that<br/>
/// reserves next is lent the same one. On SQL Server alone, whose <c>sys.dm_tran_locks</c> lists every lock of the instance.</summary>
///<remarks>On threadripper on 2026-12-05, plans kept since the service's start looked at every lock of the instance once for each of its user<br/>
/// sessions: under two test suites, one look for the sessions holding locks in a returned database took up to 45 seconds and 19 seconds of<br/>
/// processor time, the returns waiting for it were refused after the 30 seconds a pool waits, and the looks made up most of the 15 to 25<br/>
/// processors the server kept busy.</remarks>
public class A_database_with_tables_a_pool_of_an_older_client_returned_while_a_session_stayed_connected_to_it : DbPoolServiceSpecification
{
   const string ReservationName = "returned while a session stays connected";
   const string Table = "declared_by_the_pool";

   LeakedConnection? _connected;

   protected override int MaximumNumberOfDatabases => 1;

   ///<summary>Reserves the database for a new pool of an older client, declaring the table: returns the pool.</summary>
   private protected async Task<(PoolOfAnOlderClient Pool, string ConnectionString)> ReservedByANewPoolDeclaringTheTableAsync()
   {
      var pool = NewPoolOfAnOlderClient();
      return (pool, await pool.ConnectionStringForAsync(ReservationName, TheSqlInstance.StatementCreating(Table)));
   }

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.MsSql, "Only SQL Server lists every lock of the instance in the view the service looks at.");
      await base.InitializeAsyncInternal();
      var (pool, connectionString) = await ReservedByANewPoolDeclaringTheTableAsync();
      _connected = await Instance.IdleConnectionToAsync(connectionString);
      await pool.ReturnAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      if(_connected is {} connected) await connected.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   public class reserved_and_returned_again_after_sixty_other_sessions_of_the_instance_took_a_thousand_locks_each : A_database_with_tables_a_pool_of_an_older_client_returned_while_a_session_stayed_connected_to_it
   {
      SessionsHoldingLocks? _holdingLocks;
      TimeSpan _aLookAtEveryLock, _theReturn;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _holdingLocks = await Instance.SessionsHoldingLocksAsync(sessions: 60, locksEach: 1000);
         var (pool, _) = await ReservedByANewPoolDeclaringTheTableAsync();
         _aLookAtEveryLock = await Instance.TimeOfALookAtEveryLockAsync();
         var returning = Stopwatch.StartNew();
         await pool.ReturnAsync();
         _theReturn = returning.Elapsed;
      }

      protected override async Task DisposeAsyncInternal()
      {
         if(_holdingLocks is {} holdingLocks) await holdingLocks.DisposeAsync();
         await base.DisposeAsyncInternal();
      }

      [PCT] public void the_return_is_answered_within_ten_looks_at_every_lock_of_the_instance_and_two_seconds() =>
         new { TheReturn = _theReturn, ALookAtEveryLock = _aLookAtEveryLock }.Must().Satisfy(it => it.TheReturn < 10 * it.ALookAtEveryLock + TimeSpan.FromSeconds(2));
   }
}
