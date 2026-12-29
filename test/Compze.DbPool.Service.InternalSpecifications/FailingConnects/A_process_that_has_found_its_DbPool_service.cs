using System.Net;
using System.Net.Sockets;
using Compze.DbPool.ServiceClient._private;
using Compze.Must;
using Compze.xUnitBDD;
using static Compze.DbPool.Service.InternalSpecifications.FailingConnects.NetworkTestDouble;

namespace Compze.DbPool.Service.InternalSpecifications.FailingConnects;

///<summary>A process has found its DbPool service, and then its connects fail: a request goes on for the 30 seconds that it waits for a service that<br/>
/// is unreachable, and then says how they failed.</summary>
public class A_process_that_has_found_its_DbPool_service : ISharesOneScenario
{
   static readonly TimeSpan PatienceWithAnUnreachableService = TimeSpan.FromSeconds(30);

   static ConnectBehavior FindsNoFreePort => Throws(SocketError.NoBufferSpaceAvailable);

   readonly Task<Outcomes> _outcomes = ISharesOneScenario.BuildOnce(async () =>
   {
      await using var service = await DbPoolService.StartAsync(new DbPoolServiceConfiguration { ListenOn = IPAddress.Loopback, Port = 0, PoolName = "spec_failing_connects" });
      var port = service.Address.Port;
      var synchronous = await NewClientThatFoundTheServiceAsync(port, OfWindows(InTurn(Succeeds, FindsNoFreePort), IPAddress.Loopback));
      var asynchronous = await NewClientThatFoundTheServiceAsync(port, OfWindows(InTurn(Succeeds, FindsNoFreePort), IPAddress.Loopback));
      var refusedOnce = await NewClientThatFoundTheServiceAsync(port, OfWindows(InTurn(Succeeds, IsRefused, FindsNoFreePort), IPAddress.Loopback));
      var withIPv6TurnedOff = await NewClientThatFoundTheServiceAsync(port, OfLinux(At(IPAddress.Loopback, InTurn(Succeeds, IsRefused, IsRefused, IsRefused, Succeeds), elsewhere: Throws(SocketError.AddressNotAvailable)),
                                                                                    IPAddress.IPv6Loopback, IPAddress.Loopback));

      //Beside each other, as a request takes 30 seconds.
      var withNoFreePort = PoolOpening.BothWaysAsync(synchronous, asynchronous);
      var refusedAndThenWithNoFreePort = PoolOpening.AsynchronousAsync(refusedOnce);
      return new Outcomes(restartedWithIPv6TurnedOff: await PoolOpening.AsynchronousAsync(withIPv6TurnedOff),
                          withNoFreePort: await withNoFreePort,
                          refusedAndThenWithNoFreePort: await refusedAndThenWithNoFreePort);
   });

   ///<summary>A client whose first connect reached the specification's service, which owns no SQL instance and refused its request.</summary>
   static async Task<DbPoolServiceClient> NewClientThatFoundTheServiceAsync(int port, NetworkTestDouble network)
   {
      var client = PoolOpening.NewClient($"localhost:{port}", network);
      (await PoolOpening.AsynchronousAsync(client)).Must(it => it.Thrown == nameof(DbPoolServiceRefusedException));
      return client;
   }

   [XF] public async Task a_request_with_no_free_port_says_that_the_service_has_been_unreachable_and_how_the_connects_failed() =>
      (await _outcomes).WithNoFreePort.Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceUnreachableException)
                                                              && it.Message.Contains("has been unreachable for ", StringComparison.Ordinal)
                                                              && it.Message.Contains(" failed with NoBufferSpaceAvailable, as can happen when no port is free on this machine: ", StringComparison.Ordinal)));

   [XF] public async Task it_says_how_to_start_a_service_if_none_runs() =>
      (await _outcomes).WithNoFreePort.Must(all => all.All(it => it.Message.Contains("If no DbPool service runs, start one on this machine", StringComparison.Ordinal)));

   [XF] public async Task it_keeps_trying_for_30_seconds() =>
      (await _outcomes).WithNoFreePort.Must(all => all.All(it => it.Took >= PatienceWithAnUnreachableService - TimeSpan.FromSeconds(1) && it.Took < PatienceWithAnUnreachableService + TimeSpan.FromSeconds(5)));

   [XF] public async Task a_request_that_was_refused_and_then_had_no_free_port_says_both() =>
      (await _outcomes).RefusedAndThenWithNoFreePort.Must(it => it.Message.Contains(" refused the connection. Then connecting to ", StringComparison.Ordinal)
                                                             && it.Message.Contains(" failed with NoBufferSpaceAvailable", StringComparison.Ordinal));

   ///<summary>The connects to <c>::1</c> go on failing, which shows nothing of the service, and 127.0.0.1 refuses until the service is back.</summary>
   [XF] public async Task on_Linux_with_IPv6_turned_off_a_request_gets_the_answer_of_a_service_that_restarts() =>
      (await _outcomes).RestartedWithIPv6TurnedOff.Must(it => it.Thrown == nameof(DbPoolServiceRefusedException) && it.Took < PatienceWithAnUnreachableService);

   ///<summary>How the requests ended.</summary>
   sealed class Outcomes
   {
      internal Outcomes(IReadOnlyList<PoolOpening> withNoFreePort, PoolOpening refusedAndThenWithNoFreePort, PoolOpening restartedWithIPv6TurnedOff)
      {
         WithNoFreePort = withNoFreePort;
         RefusedAndThenWithNoFreePort = refusedAndThenWithNoFreePort;
         RestartedWithIPv6TurnedOff = restartedWithIPv6TurnedOff;
      }

      ///<summary>A synchronous request and an asynchronous one, each of whose connects found no free port.</summary>
      internal IReadOnlyList<PoolOpening> WithNoFreePort { get; }

      ///<summary>A request whose first connect was refused, and whose later ones found no free port.</summary>
      internal PoolOpening RefusedAndThenWithNoFreePort { get; }

      ///<summary>A request to a service that restarts, at a host name one of whose two addresses can't be connected to.</summary>
      internal PoolOpening RestartedWithIPv6TurnedOff { get; }
   }
}
