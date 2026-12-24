using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Threading;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.DbPool.Tests.WithAnExhaustedThreadPool;

///<summary>The synchronous <see cref="IReservedDatabase.OpenConnection"/> of a pool's database, run while the thread pool is exhausted<br/>
/// (<see cref="ExhaustedThreadPool"/>): a call that finishes needs no thread-pool thread. One that waits for one stalls whenever the<br/>
/// thread pool is busy, as it is under load, and a test's database reservation with it.</summary>
[Collection(nameof(NonParallelCollection))]
public class The_DbPool : DbPoolTestBase
{
   const string ReservationName = "reserved-while-the-thread-pool-is-exhausted";

   ///<summary>Longer than the 10 seconds <see cref="ExhaustedThreadPool"/> gives a call by default: resetting a database takes seconds on a<br/>
   /// busy database server.</summary>
   static readonly WaitTimeout PatienceForReservingAndResettingADatabase = WaitTimeout.Seconds(30);

   [PCT] public void the_first_synchronous_OpenConnection_of_a_reservation_name_reserves_and_resets_a_database_and_opens_a_connection_to_it() =>
      ExhaustedThreadPool.RunDumpingTheProcessOnTimeout(() => GetDatabaseName(ReservationName, Pool), PatienceForReservingAndResettingADatabase).Must().Be(GetDatabaseName(ReservationName, Pool));

   public class after_a_first_OpenConnection_of_a_reservation_name : The_DbPool
   {
      readonly string _database;

      public after_a_first_OpenConnection_of_a_reservation_name() => _database = GetDatabaseName(ReservationName, Pool);

      [PCT] public void a_synchronous_OpenConnection_of_the_same_name_opens_a_connection_to_the_same_database() =>
         ExhaustedThreadPool.RunDumpingTheProcessOnTimeout(() => GetDatabaseName(ReservationName, Pool)).Must().Be(_database);
   }
}
