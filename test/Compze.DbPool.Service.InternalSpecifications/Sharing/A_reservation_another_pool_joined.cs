using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;

namespace Compze.DbPool.Service.InternalSpecifications.Sharing;

///<summary>A pool shares the reservation of its database, and the pool of another process joins it. A session of neither pool holds a lock in<br/>
/// the database, as one of a process that was killed does until the database server notices. The service may create one database, so the<br/>
/// next pool that reserves is lent this one, once it is reset.</summary>
///<remarks>The specification ends the connection that holds the pool that joined open, as the end of its process does, when it chooses. So it<br/>
/// decides whether the service learns of that end before or after the return of the pool that shared the reservation, which two processes<br/>
/// leave to chance.</remarks>
public abstract class A_reservation_another_pool_joined : DbPoolServiceSpecification
{
   const string ReservationName = "shared";
   static readonly TimeSpan PatienceWithTheEndOfASession = TimeSpan.FromSeconds(10);

   IDbPool _sharing = null!;
   SharedReservation _shared = null!;
   PoolTakenStepByStep _joined = null!;
   LeakedConnection _holdingALock = null!;
   string _database = "";

   protected override int MaximumNumberOfDatabases => 1;

   ///<summary>Short, so that a return that waits for a pool that stays open waits no longer than half of it.</summary>
   protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(5);

   ///<summary>Whether the pool that joined tells the service that no session of its holds a lock once it is returned: see<br/>
   /// <see cref="PoolTakenStepByStep"/>.</summary>
   protected virtual bool ThePoolThatJoinsReturnsNoSessionHoldingLocks => true;

   ///<summary>The statements of the schema the pool that shares the reservation declares: none unless the specification needs tables, which the<br/>
   /// service checks as the database is returned.</summary>
   protected virtual IReadOnlyList<string> DeclaredSchema => [];

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _sharing = NewPool();
      _sharing.DeclareSchema(ReservationName, DeclaredSchema);
      _database = await ConnectionStringOfTheDatabaseLentAsync(_sharing, ReservationName);
      _shared = await _sharing.GetDatabase(ReservationName).ShareReservationAsync();
      _joined = NewPoolTakenStepByStep(ThePoolThatJoinsReturnsNoSessionHoldingLocks);
      await _joined.JoinAsync(_shared);
      _holdingALock = await Instance.ConnectionHoldingALockItTookInAsync(_database);
   }

   PoolTakenStepByStep NewPoolTakenStepByStep(bool returnsNoSessionHoldingLocks = true) => new(Instance.Served().Engine, returnsNoSessionHoldingLocks);

   protected override async Task DisposeAsyncInternal()
   {
      await _holdingALock.DisposeAsync();
      await _joined.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   ///<summary>Returns the pool that shares the reservation: why the service refused, or null when it accepted.</summary>
   Task<string?> ReturnOfThePoolThatSharesItAsync() => WhyRefusedAsync(() => Task.Run(_sharing.Dispose));

   ///<summary>Why the service refused <paramref name="request"/>, the message of what it threw, or null when it threw nothing.</summary>
   static async Task<string?> WhyRefusedAsync(Func<Task> request)
   {
      try
      {
         await request();
         return null;
      }
#pragma warning disable CA1031 // What the request threw is what the specification asserts on.
      catch(Exception refused)
#pragma warning restore CA1031
      {
         return refused.Message;
      }
   }

   ///<summary>Completes once <paramref name="request"/> waits at the service, or was answered without waiting.</summary>
   async Task WaitsAtTheServiceOrIsAnsweredAsync(Task request) => await SnapshotOnceTheInstanceAsync(it => request.IsCompleted || it.RequestsWaiting == 1);

   Task<bool> TheSessionHoldingALockHasEndedAsync() => Instance.HasEndedWithinAsync(_holdingALock.Session, PatienceWithTheEndOfASession);

   public class whose_pool_is_returned_before_the_service_learns_that_the_process_that_joined_it_ended : A_reservation_another_pool_joined
   {
      string? _whyTheReturnWasRefused;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var returning = ReturnOfThePoolThatSharesItAsync();
         await WaitsAtTheServiceOrIsAnsweredAsync(returning);
         await _joined.EndTheConnectionHoldingItOpenAsync();
         _whyTheReturnWasRefused = await returning;
      }

      [PCT] public void the_service_accepts_the_return() => _whyTheReturnWasRefused.Must().BeNull();
      [PCT] public async Task the_service_ends_the_session_that_holds_a_lock_in_the_database() => (await TheSessionHoldingALockHasEndedAsync()).Must().BeTrue();
   }

   public class whose_pool_is_returned_after_the_service_learned_that_the_process_that_joined_it_ended : A_reservation_another_pool_joined
   {
      string? _whyTheReturnWasRefused;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await _joined.EndTheConnectionHoldingItOpenAsync();
         await SnapshotOnceTheInstanceAsync(it => it.Pools.Count == 1);
         _whyTheReturnWasRefused = await ReturnOfThePoolThatSharesItAsync();
      }

      [PCT] public void the_service_accepts_the_return() => _whyTheReturnWasRefused.Must().BeNull();
      [PCT] public async Task the_service_ends_the_session_that_holds_a_lock_in_the_database() => (await TheSessionHoldingALockHasEndedAsync()).Must().BeTrue();

      public class with_a_table_in_the_database_that_the_pool_that_shared_it_declared : whose_pool_is_returned_after_the_service_learned_that_the_process_that_joined_it_ended
      {
         protected override IReadOnlyList<string> DeclaredSchema => [TheSqlInstance.StatementCreating("declared_by_the_pool")];

         [PCT] public async Task the_service_ends_the_session_that_holds_a_lock_in_the_database_with_the_table() => (await TheSessionHoldingALockHasEndedAsync()).Must().BeTrue();
      }
   }

   public class whose_pool_is_returned_after_the_pool_that_joined_it_was : A_reservation_another_pool_joined
   {
      string? _whyTheReturnWasRefused;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await _joined.ReturnAsync();
         _whyTheReturnWasRefused = await ReturnOfThePoolThatSharesItAsync();
      }

      [PCT] public void the_service_accepts_the_return() => _whyTheReturnWasRefused.Must().BeNull();

      ///<summary>Both pools say that they leave no such session, so the service doesn't look for one, which costs SQL Server the most.</summary>
      [PCT] public async Task the_service_leaves_the_session_that_holds_a_lock_in_the_database_running()
      {
         await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved once the database was reset");
         (await Instance.HasEndedWithinAsync(_holdingALock.Session, TimeSpan.Zero)).Must().BeFalse();
      }

      public class by_an_older_client_that_does_not_say_that_it_leaves_no_session_holding_locks : whose_pool_is_returned_after_the_pool_that_joined_it_was
      {
         protected override bool ThePoolThatJoinsReturnsNoSessionHoldingLocks => false;

         [PCT] public async Task the_service_ends_the_session_that_holds_a_lock_in_the_database() => (await TheSessionHoldingALockHasEndedAsync()).Must().BeTrue();
      }
   }

   public class whose_pool_is_returned_while_the_pool_that_joined_it_stays_open : A_reservation_another_pool_joined
   {
      string? _whyTheReturnWasRefused;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _whyTheReturnWasRefused = await ReturnOfThePoolThatSharesItAsync();
      }

      [PCT] public void the_service_refuses_the_return_saying_that_the_pool_that_joined_it_was_still_open() =>
         _whyTheReturnWasRefused.Must().NotBeNull().Actual.Must().Contain("which the pool shared, while a pool of another process that joined it was still open");

      [PCT] public async Task the_service_ends_the_session_that_holds_a_lock_in_the_database() => (await TheSessionHoldingALockHasEndedAsync()).Must().BeTrue();

      [PCT] public async Task the_next_pool_that_is_lent_the_database_returns_it_and_is_not_refused()
      {
         var next = NewPool();
         Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(next, "lent next")).Must().Be(Instance.DatabaseNamed(_database));
         (await WhyRefusedAsync(() => Task.Run(next.Dispose))).Must().BeNull();
      }

      ///<summary>The process of the pool that joined may still use the database, though another pool holds it now.</summary>
      [PCT] public async Task the_service_ends_a_session_that_holds_a_lock_in_the_database_as_the_next_pool_that_is_lent_it_returns_it()
      {
         var next = NewPool();
         var lentNext = await ConnectionStringOfTheDatabaseLentAsync(next, "lent next");
         await using var holdingALockAgain = await Instance.ConnectionHoldingALockItTookInAsync(lentNext);
         await Task.Run(next.Dispose);
         (await Instance.HasEndedWithinAsync(holdingALockAgain.Session, PatienceWithTheEndOfASession)).Must().BeTrue();
      }
   }

   public class while_the_return_of_its_pool_waits_for_the_pool_that_joined_it : A_reservation_another_pool_joined
   {
      Task<string?> _returning = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _returning = ReturnOfThePoolThatSharesItAsync();
         await WaitsAtTheServiceOrIsAnsweredAsync(_returning);
      }

      protected override async Task DisposeAsyncInternal()
      {
         await _joined.EndTheConnectionHoldingItOpenAsync();
         await _returning;
         await base.DisposeAsyncInternal();
      }

      [PCT] public async Task the_service_refuses_another_pool_that_joins_it()
      {
         await using var another = NewPoolTakenStepByStep();
         (await WhyRefusedAsync(() => another.JoinAsync(_shared))).Must().NotBeNull().Actual.Must().Contain("it returned it");
      }
   }
}
