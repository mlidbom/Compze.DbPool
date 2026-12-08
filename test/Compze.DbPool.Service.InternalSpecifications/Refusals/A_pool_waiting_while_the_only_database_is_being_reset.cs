using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Refusals;

///<summary>A pool returned the only database, but a transaction outside the pool holds a table lock that keeps its reset from finishing.</summary>
public class A_pool_waiting_while_the_only_database_is_being_reset : DbPoolServiceSpecification
{
   protected override int MaximumNumberOfDatabases => 1;
   protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(2);

   [PCT] public async Task the_refusal_says_no_database_is_reserved_and_one_is_being_reset()
   {
      const string table = "held_during_the_reset";
      //review: this first lending waits at most HowLongAPoolWaits, 2 seconds, for the service to create the only database. SQL Server
      //   LocalDB on a GitHub Windows runner took longer under the whole suite's load, and this failed (CI run 48156075917).
      //   A_pool_waiting_for_a_database_while_the_only_one_is_held and A_reservation_refused_while_several_processes_hold_the_databases
      //   give the creation of theirs the same 2 seconds.
      var connectionString = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "returned with a table");
      await Instance.CreateTableAsync(connectionString, table);
      await using var holdingTheLock = await Instance.OpenTransactionHoldingALockOnAsync(connectionString, table);
      await ReturnThePoolsAsync();

      var refusal = (await InvokingAsync(() => NewPool().DatabaseFor("waits for the reset").OpenConnectionAsync()).Must().ThrowAsync<Exception>()).Which.Message;
      refusal.Must().Contain("0 databases were reserved out of a maximum of 1. At the deadline the service counted 1 being reset.");
   }
}
