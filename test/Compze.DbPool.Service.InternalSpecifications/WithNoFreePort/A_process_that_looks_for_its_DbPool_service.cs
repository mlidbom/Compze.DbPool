using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Compze.DbPool.ServiceClient;
using Compze.DbPool.ServiceClient._private;
using Compze.Must;
using Compze.xUnitBDD;
using static Compze.DbPool.Service.InternalSpecifications.WithNoFreePort.NetworkTestDouble;

namespace Compze.DbPool.Service.InternalSpecifications.WithNoFreePort;

///<summary>A process looks for its DbPool service for the first time while its machine has no free port to connect from, which doesn't show<br/>
/// whether the service runs. So it goes on for the 5 seconds that the search may take, and then throws an exception that says so, not a<br/>
/// <see cref="DbPoolServiceNotFoundException"/>, whose consumers start a service or stop trying. The facts hold for a synchronous request<br/>
/// and an asynchronous one alike.</summary>
public static class A_process_that_looks_for_its_DbPool_service
{
   const string ServiceAddress = "127.0.0.2:7531";

   static readonly TimeSpan PatienceWhileFindingTheService = TimeSpan.FromSeconds(5);

   public class with_no_free_port_for_as_long_as_it_looks : ISharesOneScenario
   {
      ///<summary>The requests are made beside each other, as each takes 5 seconds.</summary>
      readonly Task<IReadOnlyList<PoolOpening>[]> _openings = ISharesOneScenario.BuildOnce(() => Task.WhenAll(PoolOpening.FirstOfNewClientsAsync(ServiceAddress, () => Throws(SocketError.NoBufferSpaceAvailable)),
                                                                                                             PoolOpening.FirstOfNewClientsAsync(ServiceAddress, () => Throws(SocketError.AddressAlreadyInUse))));

      ///<summary>Those whose connects throw what Windows returns while open connections, or listeners, hold every port.</summary>
      async Task<IReadOnlyList<PoolOpening>> WithEveryPortInUseAsync() => (await _openings)[0];

      ///<summary>Those whose connects throw what Windows returns while connections to the service's address that wait out their close hold every port:<br/>
      /// the ports are free for a connection to another address.</summary>
      async Task<IReadOnlyList<PoolOpening>> WithEveryPortInUseForTheServicesAddressAsync() => (await _openings)[1];

      async Task<IReadOnlyList<PoolOpening>> AllAsync() => [..(await _openings).SelectMany(it => it)];

      [XF] public async Task it_throws_a_DbPoolServiceUnreachableException() =>
         (await AllAsync()).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceUnreachableException)));

      [XF] public async Task it_keeps_trying_for_the_5_seconds_that_the_search_may_take() =>
         (await AllAsync()).Must(all => all.All(it => it.Took >= PatienceWhileFindingTheService - TimeSpan.FromMilliseconds(100) && it.Took < PatienceWhileFindingTheService + TimeSpan.FromSeconds(3)));

      [XF] public async Task with_every_port_in_use_the_message_says_how_the_connects_failed_and_that_no_free_port_can_be_why_and_not_how_to_start_a_service() =>
         (await WithEveryPortInUseAsync()).Must(all => all.All(it => WithNoNumberOfSeconds(it.Message) == MessageAfter(SocketError.NoBufferSpaceAvailable)));

      [XF] public async Task with_every_port_in_use_for_the_services_address_the_message_says_the_same_with_the_other_error() =>
         (await WithEveryPortInUseForTheServicesAddressAsync()).Must(all => all.All(it => WithNoNumberOfSeconds(it.Message) == MessageAfter(SocketError.AddressAlreadyInUse)));

      static string MessageAfter(SocketError error) =>
         "The DbPool service could not be reached: connecting to 127.0.0.2:7531, which the project's setting CompzeDbPoolService names, failed on this machine, and didn't succeed within N seconds. "
       + $"It failed with {error}, as when no port is free, which doesn't show whether the service runs: {new SocketException((int)error).Message}";

      ///<summary>The number is 5, or a little less when the machine was slow to start the first connect.</summary>
      static string WithNoNumberOfSeconds(string message) => Regex.Replace(message, @"within \d+(?:\D\d+)? seconds", "within N seconds");
   }

   public class that_gets_a_port_while_it_looks_where_nothing_listens : ISharesOneScenario
   {
      readonly Task<IReadOnlyList<PoolOpening>> _openings =
         ISharesOneScenario.BuildOnce(() => PoolOpening.FirstOfNewClientsAsync(ServiceAddress, () => InTurn(FindsNoFreePort, FindsNoFreePort, FindsNoFreePort, IsRefused)));

      [XF] public async Task it_throws_a_DbPoolServiceNotFoundException_saying_that_nothing_listens_there() =>
         (await _openings).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceNotFoundException) && it.Message.Contains($"nothing listens at {ServiceAddress}", StringComparison.Ordinal)));

      [XF] public async Task it_throws_before_the_search_would_end() =>
         (await _openings).Must(all => all.All(it => it.Took < PatienceWhileFindingTheService));
   }

   public class that_gets_a_port_while_it_looks_where_the_service_listens : ISharesOneScenario
   {
      readonly Task<IReadOnlyList<PoolOpening>> _openings = ISharesOneScenario.BuildOnce(async () =>
      {
         await using var service = await DbPoolService.StartAsync(new DbPoolServiceConfiguration { ListenOn = IPAddress.Loopback, Port = 0, PoolName = "spec_no_free_port" });
         return await PoolOpening.FirstOfNewClientsAsync(service.Address.ToString(), () => InTurn(FindsNoFreePort, FindsNoFreePort, FindsNoFreePort, Succeeds));
      });

      ///<summary>The specification's service owns no SQL instance, so its answer is a refusal.</summary>
      [XF] public async Task it_gets_the_services_answer() =>
         (await _openings).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceRefusedException)));
   }
}
