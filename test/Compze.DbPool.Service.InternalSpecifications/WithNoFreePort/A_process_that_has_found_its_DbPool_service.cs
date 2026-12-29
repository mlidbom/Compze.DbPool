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

   readonly Task<Outcomes> _outcomes = ISharesOneScenario.BuildOnce(async () =>
   {
      var synchronousWithNoFreePort = await NewClientThatFoundTheServiceAsync(FindsNoFreePort);
      var asynchronousWithNoFreePort = await NewClientThatFoundTheServiceAsync(FindsNoFreePort);
      var refusedAndThenWithNoFreePort = await NewClientThatFoundTheServiceAsync(IsRefused, FindsNoFreePort);

      //Beside each other, as each request takes 30 seconds.
      var withNoFreePort = PoolOpening.BothWaysAsync(synchronousWithNoFreePort, asynchronousWithNoFreePort);
      return new Outcomes(refusedAndThenWithNoFreePort: await PoolOpening.AsynchronousAsync(refusedAndThenWithNoFreePort), withNoFreePort: await withNoFreePort);
   });

   ///<summary>A client whose first connect reached a service, which owns no SQL instance and refused its request, and whose later connects go as<br/>
   /// <paramref name="afterwards"/> has it.</summary>
   static async Task<DbPoolServiceClient> NewClientThatFoundTheServiceAsync(params ConnectBehavior[] afterwards)
   {
      await using var service = await DbPoolService.StartAsync(new DbPoolServiceConfiguration { ListenOn = IPAddress.Loopback, Port = 0, PoolName = "spec_no_free_port" });
      var client = PoolOpening.NewClient(service.Address.ToString(), new NetworkTestDouble(InTurn([Succeeds, ..afterwards])));
      (await PoolOpening.AsynchronousAsync(client)).Must(it => it.Thrown == nameof(DbPoolServiceRefusedException));
      return client;
   }

   [XF] public async Task a_request_with_no_free_port_says_that_the_service_has_been_unreachable_and_how_the_connects_failed() =>
      (await _outcomes).WithNoFreePort.Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceUnreachableException)
                                                     && it.Message.Contains("has been unreachable for ", StringComparison.Ordinal)
                                                     && it.Message.Contains(" seconds: connecting to", StringComparison.Ordinal)
                                                     && it.Message.Contains("It failed with NoBufferSpaceAvailable, as when no port is free, which doesn't show whether the service runs", StringComparison.Ordinal)));

   [XF] public async Task it_doesnt_say_how_to_start_a_service() =>
      (await _outcomes).WithNoFreePort.Must(all => all.All(it => !it.Message.Contains("compze-dbpool-service run", StringComparison.Ordinal)));

   [XF] public async Task it_keeps_trying_for_30_seconds() =>
      (await _outcomes).WithNoFreePort.Must(all => all.All(it => it.Took >= PatienceWithAnUnreachableService - TimeSpan.FromSeconds(1) && it.Took < PatienceWithAnUnreachableService + TimeSpan.FromSeconds(5)));

   [XF] public async Task a_request_that_was_refused_and_then_had_no_free_port_says_both() =>
      (await _outcomes).RefusedAndThenWithNoFreePort.Must(it => it.Message.Contains(" seconds: nothing listens at", StringComparison.Ordinal)
                                                    && it.Message.Contains(". Then connecting to", StringComparison.Ordinal)
                                                    && !it.Message.Contains("compze-dbpool-service run", StringComparison.Ordinal));

   ///<summary>How the requests ended.</summary>
   sealed class Outcomes
   {
      internal Outcomes(IReadOnlyList<PoolOpening> withNoFreePort, PoolOpening refusedAndThenWithNoFreePort)
      {
         WithNoFreePort = withNoFreePort;
         RefusedAndThenWithNoFreePort = refusedAndThenWithNoFreePort;
      }

      ///<summary>A synchronous request and an asynchronous one, each of whose connects found no free port.</summary>
      internal IReadOnlyList<PoolOpening> WithNoFreePort { get; }

      ///<summary>A request whose first connect was refused, and whose later ones found no free port.</summary>
      internal PoolOpening RefusedAndThenWithNoFreePort { get; }
   }
}
