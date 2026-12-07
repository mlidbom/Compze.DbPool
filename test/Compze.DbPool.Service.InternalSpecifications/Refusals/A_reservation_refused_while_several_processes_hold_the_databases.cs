using System.Diagnostics;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.ServiceClient._private;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Refusals;

///<summary>A service at capacity with pools of this process, pools reporting processes on other machines, and a client old enough<br/>
/// to omit the process. The service learns who holds its databases only from the requests over the wire.</summary>
public class A_reservation_refused_while_several_processes_hold_the_databases : DbPoolServiceSpecification
{
   protected override int MaximumNumberOfDatabases => 10;
   protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(2);

   [PCT] public async Task it_names_the_three_largest_holders_sums_the_others_and_counts_unidentified_clients_separately()
   {
      var poolConnections = new List<ConnectionToTheService>();
      try
      {
         await ReserveAsAsync(new(201, "Worker", "FIRST"), "one");
         await ReserveAsAsync(new(202, "Worker", "FIRST"), "one");
         await ReserveAsAsync(new(101, "Runner", "WEST"), "one", "two");
         await ReserveAsAsync(new(101, "Runner", "EAST"), "one", "two");
         await NewPoolOfAnOlderClient().ConnectionStringForAsync("unidentified holder");

         var pool = NewPool();
         await ConnectionStringOfTheDatabaseLentAsync(pool, "first");
         await ConnectionStringOfTheDatabaseLentAsync(pool, "second");
         ConnectionStringOfTheDatabaseLent(NewPool(), "third");

         var refusal = (await InvokingAsync(() => NewPool().DatabaseFor("waits for a database").OpenConnectionAsync()).Must().ThrowAsync<Exception>()).Which.Message;
         using var process = Process.GetCurrentProcess();
         refusal.Must().Contain($"10 databases were reserved out of a maximum of 10. {process.ProcessName} (process {process.Id} on {Environment.MachineName}) holds 3 in 2 pools.")
                .Contain("Runner (process 101 on WEST) holds 2 in 1 pool.")
                .Contain("Runner (process 101 on EAST) holds 2 in 1 pool.")
                .Contain("2 other processes hold 2 in 2 pools. Clients that didn't identify their process hold 1 in 1 pool.")
                .NotContain("Worker");
      }
      finally
      {
         foreach(var connection in poolConnections) await connection.DisposeAsync();
      }

      async Task ReserveAsAsync(ClientProcess openedBy, params IReadOnlyList<string> reservationNames)
      {
         var service = DbPoolServiceClient.Of(ConfiguredDbPoolService.OfThisProcess);
         var engine = Instance.Served().Engine;
         var poolId = Guid.CreateVersion7();
         var cancellation = TestContext.Current.CancellationToken;
         poolConnections.Add(await service.OpenPoolAsync(new OpenPool(engine, poolId, TimeSpan.FromMinutes(2), openedBy: openedBy), cancellation));
         foreach(var reservation in reservationNames)
            await service.ExchangeAsync(new ReserveDatabase(engine, poolId, reservation, []), cancellation);
      }
   }
}
