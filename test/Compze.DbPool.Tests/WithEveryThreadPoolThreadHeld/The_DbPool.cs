using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Threading;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.DbPool.Tests.WithEveryThreadPoolThreadHeld;

///<summary>The synchronous <see cref="IReservedDatabase.OpenConnection"/> of a pool's database, run while every thread-pool thread is held<br/>
/// (<see cref="EveryThreadPoolThreadHeld"/>): a call that finishes needs no pool thread. One that waits for one stalls whenever the<br/>
/// pool is busy, as it is under load, and a test's database reservation with it.</summary>
[Collection(nameof(NonParallelCollection))]
public class The_DbPool : DbPoolTestBase
{
   const string ReservationName = "reserved-while-every-thread-pool-thread-is-held";

   ///<summary>Longer than <see cref="EveryThreadPoolThreadHeld.PatienceForACallThatNeedsNoPoolThread"/>: resetting a database takes seconds on a<br/>
   /// busy database server.</summary>
   static readonly TimeSpan PatienceForReservingAndResettingADatabase = TimeSpan.FromSeconds(30);

   [PCT] public void the_first_synchronous_OpenConnection_of_a_reservation_name_reserves_and_resets_a_database_and_opens_a_connection_to_it() =>
      EveryThreadPoolThreadHeld.Run(() => NameOfTheDatabaseFor(ReservationName, Pool), PatienceForReservingAndResettingADatabase).Must().Be(NameOfTheDatabaseFor(ReservationName, Pool));

   public class after_a_first_OpenConnection_of_a_reservation_name : The_DbPool
   {
      readonly string _database;

      public after_a_first_OpenConnection_of_a_reservation_name() => _database = NameOfTheDatabaseFor(ReservationName, Pool);

      [PCT] public void a_synchronous_OpenConnection_of_the_same_name_opens_a_connection_to_the_same_database() =>
         EveryThreadPoolThreadHeld.Run(() => NameOfTheDatabaseFor(ReservationName, Pool)).Must().Be(_database);
   }
}
