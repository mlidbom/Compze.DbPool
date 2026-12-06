using System.Transactions;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Lending;

public class A_pool_reserving_from_the_service : DbPoolServiceSpecification
{
   public class that_reserved_two_reservation_names_and_then_the_first_one_again : A_pool_reserving_from_the_service
   {
      string _first = "", _second = "", _firstAgain = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var pool = NewPool();
         _first = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(pool, "first"));
         _second = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(pool, "second"));
         _firstAgain = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(pool, "first"));
      }

      [PCT] public void the_two_names_were_given_different_databases() => _second.Must().NotBe(_first);
      [PCT] public void the_first_name_was_given_the_same_database_again() => _firstAgain.Must().Be(_first);
   }

   ///<summary>A test's first connection may open inside a transaction of its own, as when the code under test opens its first connection<br/>
   /// inside one. The reservation is no part of that transaction.</summary>
   public class whose_first_reservation_is_made_inside_a_transaction : A_pool_reserving_from_the_service
   {
      string _reserved = "";

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var pool = NewPool();
         using var transaction = new TransactionScope(TransactionScopeOption.Required, TransactionScopeAsyncFlowOption.Enabled);
         _reserved = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(pool, "reserved inside a transaction"));
      }

      [PCT] public void it_is_given_a_database_of_the_service() => _reserved.Must().Satisfy(it => it.StartsWith($"{PoolName}_", StringComparison.Ordinal));
   }

   ///<summary>The service may create one database only, so the pool that reserves after the return is given the returned one, once the<br/>
   /// service has reset it.</summary>
   public class after_another_pool_wrote_a_table_into_the_only_database_and_returned_it : A_pool_reserving_from_the_service
   {
      const string Table = "written_by_another_pool";
      string _written = "", _reserved = "";

      protected override int MaximumNumberOfDatabases => 1;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var writer = NewPool();
         _written = await ConnectionStringOfTheDatabaseLentAsync(writer, "written");
         await Instance.CreateTableAsync(_written, Table);
         writer.Dispose();
         _reserved = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved after the return");
      }

      [PCT] public void it_is_given_the_returned_database() => Instance.DatabaseNamed(_reserved).Must().Be(Instance.DatabaseNamed(_written));
      [PCT] public async Task the_database_holds_no_table() => (await Instance.HasTableAsync(_reserved, Table)).Must().BeFalse();
   }

   ///<summary>The service may create one database only.</summary>
   public class while_another_pool_holds_the_only_database : A_pool_reserving_from_the_service
   {
      Task<string> _reservation = Task.FromResult("");
      readonly CancellationTokenSource _reservationCancellation = new();
      IDbPool _holder = null!;
      string _held = "";

      protected override int MaximumNumberOfDatabases => 1;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _holder = NewPool();
         _held = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(_holder, "held"));
         var waiter = NewPool();
         _reservation = ConnectionStringOfTheDatabaseLentAsync(waiter, "waits for the held database", _reservationCancellation.Token);
         await Task.Delay(TimeSpan.FromSeconds(1));
      }

      ///<summary>Cancels the reservation, should it still wait, and waits for it to end, before the pools are returned: the holder's return would<br/>
      /// otherwise end the wait, and the waiter's connection could be open as its pool is disposed.</summary>
      protected override async Task DisposeAsyncInternal()
      {
         await _reservationCancellation.CancelAsync();
         await Task.WhenAny(_reservation);
         await base.DisposeAsyncInternal();
         _reservationCancellation.Dispose();
      }

      [PCT] public void its_reservation_waits() => _reservation.IsCompleted.Must().BeFalse();

      public class and_its_reservation_is_cancelled : while_another_pool_holds_the_only_database
      {
         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            await _reservationCancellation.CancelAsync();
         }

         [PCT] public async Task the_reservation_ends_with_an_OperationCanceledException_of_its_token() =>
            (await InvokingAsync(() => _reservation.WaitAsync(TimeSpan.FromSeconds(10))).Must().ThrowAsync<OperationCanceledException>())
           .Which.CancellationToken.Must().Be(_reservationCancellation.Token);
      }

      public class and_the_other_pool_returns_it : while_another_pool_holds_the_only_database
      {
         string _reserved = "";

         protected override async Task InitializeAsyncInternal()
         {
            await base.InitializeAsyncInternal();
            _holder.Dispose();
            _reserved = Instance.DatabaseNamed(await _reservation.WaitAsync(TimeSpan.FromSeconds(30)));
         }

         [PCT] public void the_reservation_is_given_the_returned_database() => _reserved.Must().Be(_held);
      }
   }
}
