using Compze.Must;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Tests.Reservations;

public class A_pool_that_has_held_a_database_past_the_end_of_its_reservation : UniversalTestBase
{
   static readonly TimeSpan ReservationLength = TimeSpan.FromSeconds(2);
   const string ReservationName = "held past the end of its reservation";

   readonly IDbPool _pool = DbPoolTestBase.CreatePool(ReservationLength);

   public A_pool_that_has_held_a_database_past_the_end_of_its_reservation() => _pool.DatabaseFor(ReservationName).OpenConnection().Dispose();

   protected override async Task InitializeAsyncInternal() => await Task.Delay(ReservationLength + TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);

   [PCT] public void throws_an_exception_naming_the_reservation_when_disposed() =>
      Invoking(_pool.Dispose).Must().Throw<Exception>().Which.Message.Must().Contain(ReservationName);

   protected override Task DisposeAsyncInternal()
   {
      _pool.Dispose();
      return Task.CompletedTask;
   }
}
