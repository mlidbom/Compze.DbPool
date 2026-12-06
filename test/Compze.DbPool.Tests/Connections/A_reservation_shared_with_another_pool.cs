using Compze.Must;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Tests.Connections;

///<summary>A pool shares the reservation of one of its databases, which another pool joins, as a process a test starts joins the test's: the<br/>
/// pools here are of one process, as the service tells no process from another.</summary>
public class A_reservation_shared_with_another_pool : UniversalTestBase
{
   const string ReservationName = "shared with another pool";

   readonly IDbPool _sharing = DbPoolTestBase.CreatePool();
   readonly IDbPool _joining = DbPoolTestBase.CreatePool();
   readonly SharedReservation _shared;

   public A_reservation_shared_with_another_pool() => _shared = _sharing.DatabaseFor(ReservationName).SharedWithAnotherProcess();

   protected override void DisposeInternal()
   {
      _joining.Dispose();
      _sharing.Dispose();
   }

   static string NameOfTheDatabaseOf(IReservedDatabase database)
   {
      using var connection = database.OpenConnection();
      return connection.Database;
   }

   [PCT] public void its_text_reads_as_the_same_reservation() => SharedReservation.Parse(_shared.ToString()).Must().Be(_shared);

   [PCT] public void the_pool_that_joins_it_opens_connections_to_the_shared_database() =>
      NameOfTheDatabaseOf(_joining.DatabaseFor(_shared)).Must().Be(NameOfTheDatabaseOf(_sharing.DatabaseFor(ReservationName)));

   public class while_the_pool_that_joined_it_is_open : A_reservation_shared_with_another_pool
   {
      public while_the_pool_that_joined_it_is_open() => NameOfTheDatabaseOf(_joining.DatabaseFor(_shared));

      [PCT] public void disposing_the_pool_that_shared_it_throws_saying_that_a_pool_that_joined_it_is_still_open() =>
         Invoking(_sharing.Dispose).Must().Throw<Exception>().Which.Message.Must().Contain("joined");
   }

   public class once_the_pool_that_joined_it_is_disposed : A_reservation_shared_with_another_pool
   {
      public once_the_pool_that_joined_it_is_disposed()
      {
         NameOfTheDatabaseOf(_joining.DatabaseFor(_shared));
         _joining.Dispose();
      }

      [PCT] public void disposing_the_pool_that_shared_it_throws_nothing() => _sharing.Dispose();
   }
}
