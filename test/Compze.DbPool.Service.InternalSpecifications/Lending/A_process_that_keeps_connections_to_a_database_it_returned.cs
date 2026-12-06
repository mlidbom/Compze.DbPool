using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Service.InternalSpecifications.Lending;

///<summary>A pool of this process was lent a database, opened a connection to it, and returned it: the process keeps its idle connection to<br/>
/// it, and its reservations name it to the service. A pool of an older client, whose reservations name no database, reserved another<br/>
/// database after it, and returned it: that one is the ready database reserved last, which the service lends a reservation first when its<br/>
/// process keeps connections to none of the ready ones.</summary>
public class A_process_that_keeps_connections_to_a_database_it_returned : DbPoolServiceSpecification
{
   ///<summary>Long enough for the service to reset the returned databases, which takes it some tens of milliseconds a database alone, and<br/>
   /// MySQL some tenths of a second on a busy server, as in CI.</summary>
   static readonly TimeSpan TimeForTheResets = TimeSpan.FromSeconds(2);

   string _kept = "", _reservedLastByAnOlderClient = "";

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      var pool = NewPool();
      _kept = await ConnectionStringOfTheDatabaseLentAsync(pool, "kept");
      var poolOfAnOlderClient = NewPoolOfAnOlderClient();
      _reservedLastByAnOlderClient = await poolOfAnOlderClient.ConnectionStringForAsync("reserved last");
      await BeforeTheReturnsAsync(_kept);
      await ReturnThePoolsAsync();
      await poolOfAnOlderClient.ReturnAsync();
   }

   ///<summary>What the specification does to the database the process keeps before it is returned: nothing, unless a nested one does more.</summary>
   private protected virtual Task BeforeTheReturnsAsync(string keptDatabase) => Task.CompletedTask;

   public class once_the_service_has_reset_both : A_process_that_keeps_connections_to_a_database_it_returned
   {
      string _lentToThisProcess = "", _lentToAnOlderClient = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await Task.Delay(TimeForTheResets);
         _lentToThisProcess = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved by this process");
         _lentToAnOlderClient = await NewPoolOfAnOlderClient().ConnectionStringForAsync("reserved by an older client");
      }

      [PCT] public void a_pool_of_the_process_is_lent_the_database_it_keeps_connections_to() =>
         Instance.DatabaseNamed(_lentToThisProcess).Must().Be(Instance.DatabaseNamed(_kept));

      [PCT] public void a_pool_of_an_older_client_is_lent_the_ready_database_reserved_last() =>
         Instance.DatabaseNamed(_lentToAnOlderClient).Must().Be(Instance.DatabaseNamed(_reservedLastByAnOlderClient));
   }

   ///<summary>A session of the specification's own, outside the pool, holds a lock in a table it created in the database the process keeps, as<br/>
   /// a leaked connection might: the pool leaves no session holding locks in the databases it returns, so the service doesn't look for one, and<br/>
   /// its reset of the database waits for the lock.</summary>
   public abstract class while_the_reset_of_the_database_it_keeps_waits_for_a_lock : A_process_that_keeps_connections_to_a_database_it_returned
   {
      const string Table = "locked_by_a_session_outside_the_pool";
      OpenTransaction? _holdingTheLock;
      private protected Task<string> _reservation = Task.FromResult("");

      private protected override async Task BeforeTheReturnsAsync(string keptDatabase)
      {
         await Instance.CreateTableAsync(keptDatabase, Table);
         _holdingTheLock = await Instance.OpenTransactionHoldingALockOnAsync(keptDatabase, Table);
      }

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await Task.Delay(TimeForTheResets);
         _reservation = ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved by this process");
      }

      private protected async Task ReleaseTheLockAsync()
      {
         if(_holdingTheLock is {} holdingTheLock) await holdingTheLock.DisposeAsync();
      }

      ///<summary>Releases the lock, should it still be held, so that the reset ends, and waits for the reservation, before the pools are returned.</summary>
      protected override async Task DisposeAsyncInternal()
      {
         await ReleaseTheLockAsync();
         await Task.WhenAny(_reservation);
         await base.DisposeAsyncInternal();
      }

      public class and_the_service_waits_longer_for_a_database_its_process_keeps_than_the_lock_is_held : while_the_reset_of_the_database_it_keeps_waits_for_a_lock
      {
         protected override TimeSpan HowLongAReservationWaitsForADatabaseItsProcessKeeps => TimeSpan.FromSeconds(20);

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await Task.Delay(TimeSpan.FromSeconds(1));
         }

         [PCT] public void a_reservation_of_the_process_waits() => _reservation.IsCompleted.Must().BeFalse();

         public class and_the_lock_is_released : and_the_service_waits_longer_for_a_database_its_process_keeps_than_the_lock_is_held
         {
            string _lent = "";

            protected override async Task InitializeAsyncInternal()
            {
               await base.InitializeAsyncInternal();
               await ReleaseTheLockAsync();
               _lent = await _reservation.WaitAsync(TimeSpan.FromSeconds(10));
            }

            [PCT] public void the_reservation_is_lent_the_database_its_process_keeps() => Instance.DatabaseNamed(_lent).Must().Be(Instance.DatabaseNamed(_kept));
         }
      }

      public class and_the_service_waits_for_a_database_its_process_keeps_shorter_than_the_lock_is_held : while_the_reset_of_the_database_it_keeps_waits_for_a_lock
      {
         string _lent = "";

         protected override TimeSpan HowLongAReservationWaitsForADatabaseItsProcessKeeps => TimeSpan.FromMilliseconds(200);

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            _lent = await _reservation.WaitAsync(TimeSpan.FromSeconds(10));
         }

         [PCT] public void a_reservation_of_the_process_is_lent_the_ready_database_reserved_last() =>
            Instance.DatabaseNamed(_lent).Must().Be(Instance.DatabaseNamed(_reservedLastByAnOlderClient));
      }
   }
}
