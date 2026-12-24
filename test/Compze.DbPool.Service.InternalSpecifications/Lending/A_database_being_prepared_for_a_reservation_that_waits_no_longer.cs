using Compze.DbPool.Service._private.Instances;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.DbPool.Service.InternalSpecifications.Lending;

///<summary>A database the service prepares for a reservation that found none ready, and that waits for it no longer: it was lent another, or<br/>
/// refused. The specification holds a lock in the database, which the first statement of the schema waits for: so the service prepares it<br/>
/// until <see cref="LetThePreparationGoOnAsync"/>, and any other database at once.</summary>
public abstract class A_database_being_prepared_for_a_reservation_that_waits_no_longer : DbPoolServiceSpecification
{
   const string ReservationName = "declared";
   const string Table = "declared_by_the_pool";

   readonly List<Task> _reservationsUnderWay = [];
   LeakedConnection? _holdingUpThePreparation;
   string _beingPrepared = "";

   IDbPool NewPoolDeclaring(string table)
   {
      var pool = NewPool();
      pool.DeclareSchema(ReservationName, [Instance.StatementWaitingForTheLockOfATest, TheSqlInstance.StatementCreating(table)]);
      return pool;
   }

   ///<summary>The connection string of the database a new pool declaring <paramref name="table"/> reserves, once the service lends it one.</summary>
   Task<string> ReservedByANewPoolDeclaring(string table = Table) => UnderWay(ConnectionStringOfTheDatabaseLentAsync(NewPoolDeclaring(table), ReservationName));

   ///<summary><paramref name="reservation"/>, which the specification waits for before it returns its pools, whatever becomes of it.</summary>
   Task<string> UnderWay(Task<string> reservation)
   {
      _reservationsUnderWay.Add(reservation);
      return reservation;
   }

   ///<summary>Has the service own one database, empty, ready and free, whose preparation waits until <see cref="LetThePreparationGoOnAsync"/>.</summary>
   async Task HoldUpThePreparationOfAnEmptyDatabaseAsync()
   {
      var pool = NewPoolOfAnOlderClient();
      _beingPrepared = await pool.ConnectionStringForAsync("returned empty");
      await pool.ReturnAsync();
      await SnapshotOnceTheInstanceAsync(it => StateOfTheDatabaseIn(it) == PoolDatabaseState.Ready);
      _holdingUpThePreparation = await Instance.ConnectionHoldingALockItTookInAsync(_beingPrepared);
   }

   PoolDatabaseState StateOfTheDatabaseIn(SqlInstanceSnapshot instance) => instance.Databases.Single(it => it.Name == Instance.DatabaseNamed(_beingPrepared)).State;

   async Task LetThePreparationGoOnAsync()
   {
      if(_holdingUpThePreparation is {} holdingItUp) await holdingItUp.DisposeAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      await LetThePreparationGoOnAsync();
      await Task.WhenAll(_reservationsUnderWay).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
      await base.DisposeAsyncInternal();
   }

   public class as_it_was_lent_a_returned_one : A_database_being_prepared_for_a_reservation_that_waits_no_longer
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var holderOfTheOnlyOneWithTheTable = NewPoolDeclaring(Table);
         await ConnectionStringOfTheDatabaseLentAsync(holderOfTheOnlyOneWithTheTable, ReservationName);
         await HoldUpThePreparationOfAnEmptyDatabaseAsync();
         var startedThePreparation = ReservedByANewPoolDeclaring();
         await SnapshotOnceTheInstanceAsync(it => it.RequestsWaiting == 1 && StateOfTheDatabaseIn(it) == PoolDatabaseState.Preparing);
         holderOfTheOnlyOneWithTheTable.Dispose();
         await startedThePreparation;
      }

      [PCT] public async Task a_reservation_that_declares_another_schema_is_lent_one_prepared_for_it_meanwhile()
      {
         const string anotherTable = "declared_by_another_pool";
         (await Instance.HasTableAsync(await ReservedByANewPoolDeclaring(anotherTable), anotherTable)).Must().BeTrue();
      }

      public class then_another_reservation_declares_the_same_schema : as_it_was_lent_a_returned_one
      {
         Task<string> _reservation = null!;
         SqlInstanceSnapshot _whileItWaits = null!;

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            _reservation = ReservedByANewPoolDeclaring();
            _whileItWaits = await SnapshotOnceTheInstanceAsync(it => it.RequestsWaiting == 1);
         }

         [PCT] public void the_service_prepares_no_other_database_for_it() => _whileItWaits.Databases.Count(it => it.State == PoolDatabaseState.Preparing).Must().Be(1);

         [PCT] public async Task it_is_lent_the_database_once_that_is_prepared()
         {
            await LetThePreparationGoOnAsync();
            Instance.DatabaseNamed(await _reservation).Must().Be(Instance.DatabaseNamed(_beingPrepared));
         }

         [PCT] public async Task a_third_reservation_that_declares_it_meanwhile_is_lent_one_prepared_for_it() =>
            Instance.DatabaseNamed(await ReservedByANewPoolDeclaring()).Must().NotBe(Instance.DatabaseNamed(_beingPrepared));

         ///<summary>The statement of the schema that creates the table fails, as the database has one of that name already.</summary>
         public class and_the_preparation_fails : then_another_reservation_declares_the_same_schema
         {
            string _reserved = "";

            protected override async Task InitializeAsyncInternal()
            {
               await base.InitializeAsyncInternal();
               await Instance.CreateTableAsync(_beingPrepared, Table);
               await LetThePreparationGoOnAsync();
               _reserved = await _reservation;
            }

            [PCT] public void it_is_lent_another_database() => Instance.DatabaseNamed(_reserved).Must().NotBe(Instance.DatabaseNamed(_beingPrepared));
            [PCT] public async Task the_database_it_is_lent_has_the_table() => (await Instance.HasTableAsync(_reserved, Table)).Must().BeTrue();
         }
      }
   }

   ///<summary>The service refuses it as its pool was returned while it waited.</summary>
   public class as_it_was_refused : A_database_being_prepared_for_a_reservation_that_waits_no_longer
   {
      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         await HoldUpThePreparationOfAnEmptyDatabaseAsync();
         var pool = NewPoolOfAnOlderClient();
         var startedThePreparation = UnderWay(pool.ConnectionStringForAsync(ReservationName, Instance.StatementWaitingForTheLockOfATest, TheSqlInstance.StatementCreating(Table)));
         await SnapshotOnceTheInstanceAsync(it => it.RequestsWaiting == 1 && StateOfTheDatabaseIn(it) == PoolDatabaseState.Preparing);
         await pool.ReturnAsync();
         await Assert.ThrowsAnyAsync<Exception>(() => startedThePreparation);
      }

      public class then_another_reservation_declares_the_same_schema : as_it_was_refused
      {
         Task<string> _reservation = null!;
         SqlInstanceSnapshot _whileItWaits = null!;

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            _reservation = ReservedByANewPoolDeclaring();
            _whileItWaits = await SnapshotOnceTheInstanceAsync(it => it.RequestsWaiting == 1);
         }

         [PCT] public void the_service_prepares_no_other_database_for_it() => _whileItWaits.Databases.Count(it => it.State == PoolDatabaseState.Preparing).Must().Be(1);

         [PCT] public async Task it_is_lent_the_database_once_that_is_prepared()
         {
            await LetThePreparationGoOnAsync();
            Instance.DatabaseNamed(await _reservation).Must().Be(Instance.DatabaseNamed(_beingPrepared));
         }
      }
   }
}
