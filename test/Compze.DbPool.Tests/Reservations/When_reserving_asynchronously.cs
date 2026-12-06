using System.Data;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Tests.Reservations;

public class When_reserving_asynchronously : DbPoolTestBase
{
   const string ReservedSynchronouslyFirst = "reserved synchronously first";
   readonly string _reservedSynchronously;

   public When_reserving_asynchronously() => _reservedSynchronously = NameOfTheDatabaseFor(ReservedSynchronouslyFirst, Pool);

   [PCT] public async Task a_name_reserved_synchronously_before_is_given_the_same_database() =>
      (await NameOfTheDatabaseForAsync(ReservedSynchronouslyFirst, Pool)).Must().Be(_reservedSynchronously);

   [PCT] public async Task different_names_are_given_different_databases() =>
      (await NameOfTheDatabaseForAsync("first", Pool)).Must().NotBe(await NameOfTheDatabaseForAsync("second", Pool));

   [PCT] public async Task a_connection_to_the_database_opens()
   {
      await using var connection = await Pool.DatabaseFor("reserved asynchronously").OpenConnectionAsync(TestContext.Current.CancellationToken);
      connection.State.Must().Be(ConnectionState.Open);
   }
}
