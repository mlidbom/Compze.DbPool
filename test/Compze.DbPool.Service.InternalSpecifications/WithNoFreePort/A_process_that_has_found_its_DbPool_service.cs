using System.Net;
using Compze.DbPool.ServiceClient._private;
using Compze.Must;
using Compze.xUnitBDD;
using static Compze.DbPool.Service.InternalSpecifications.WithNoFreePort.NetworkTestDouble;

namespace Compze.DbPool.Service.InternalSpecifications.WithNoFreePort;

///<summary>A process has found its DbPool service, and then its machine has no free port to connect from: a request goes on for the 30 seconds that<br/>
/// it waits for a service that is unreachable, and then says why, and not how to start a service, which may run.</summary>
public class A_process_that_has_found_its_DbPool_service : ISharesOneScenario
{
   static readonly TimeSpan PatienceWithAnUnreachableService = TimeSpan.FromSeconds(30);

   readonly Task<IReadOnlyList<PoolOpening>> _withNoFreePort;
   readonly Task<PoolOpening> _refusedAndThenWithNoFreePort;

   ///<summary>The requests are made beside each other, as each takes 30 seconds.</summary>
   public A_process_that_has_found_its_DbPool_service()
   {
      _withNoFreePort = ISharesOneScenario.BuildOnce(async () =>
      {
         DbPoolServiceClient[] clients = [await NewClientThatFoundTheServiceAsync(FindsNoFreePort), await NewClientThatFoundTheServiceAsync(FindsNoFreePort)];
         var next = 0;
         return await PoolOpening.BothWaysAsync(() => clients[next++]);
      });
      _refusedAndThenWithNoFreePort = ISharesOneScenario.BuildOnce(async () => await PoolOpening.AsynchronousAsync(await NewClientThatFoundTheServiceAsync(IsRefused, FindsNoFreePort)));
   }

   ///<summary>A client whose first connect reached a service, which owns no SQL instance and refused its request, and whose later connects go as<br/>
   /// <paramref name="afterwards"/> has it.</summary>
   static async Task<DbPoolServiceClient> NewClientThatFoundTheServiceAsync(params Connecting[] afterwards)
   {
      await using var service = await DbPoolService.StartAsync(new DbPoolServiceConfiguration { ListenOn = IPAddress.Loopback, Port = 0, PoolName = "spec_no_free_port" });
      var client = PoolOpening.NewClient(service.Address.ToString(), new NetworkTestDouble(InTurn([Succeeds, ..afterwards])));
      (await PoolOpening.AsynchronousAsync(client)).Must(it => it.Thrown == nameof(DbPoolServiceRefusedException));
      return client;
   }

   [XF] public async Task a_request_with_no_free_port_says_that_the_service_has_been_unreachable_for_30_seconds_and_how_the_connects_failed() =>
      (await _withNoFreePort).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceUnreachableException)
                                                     && it.Message.Contains("has been unreachable for 30 seconds: connecting to", StringComparison.Ordinal)
                                                     && it.Message.Contains("It failed with NoBufferSpaceAvailable, as when no port is free, which doesn't show whether the service runs", StringComparison.Ordinal)));

   [XF] public async Task it_doesnt_say_how_to_start_a_service() =>
      (await _withNoFreePort).Must(all => all.All(it => !it.Message.Contains("compze-dbpool-service run", StringComparison.Ordinal)));

   [XF] public async Task it_keeps_trying_for_30_seconds() =>
      (await _withNoFreePort).Must(all => all.All(it => it.Took >= PatienceWithAnUnreachableService - TimeSpan.FromSeconds(1) && it.Took < PatienceWithAnUnreachableService + TimeSpan.FromSeconds(5)));

   [XF] public async Task a_request_that_was_refused_and_then_had_no_free_port_says_both() =>
      (await _refusedAndThenWithNoFreePort).Must(it => it.Message.Contains("has been unreachable for 30 seconds: nothing listens at", StringComparison.Ordinal)
                                                    && it.Message.Contains(". Then connecting to", StringComparison.Ordinal)
                                                    && !it.Message.Contains("compze-dbpool-service run", StringComparison.Ordinal));
}
