using System.Net;
using System.Net.Sockets;
using Compze.DbPool.ServiceClient;
using Compze.DbPool.ServiceClient._private;
using Compze.Must;
using Compze.xUnitBDD;
using Xunit;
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

   public abstract class with_no_free_port_for_as_long_as_it_looks : ISharesOneScenario
   {
      readonly SocketError _whatTheConnectsThrow;
      readonly Task<IReadOnlyList<PoolOpening>> _openings;

      protected with_no_free_port_for_as_long_as_it_looks(SocketError whatTheConnectsThrow)
      {
         _whatTheConnectsThrow = whatTheConnectsThrow;
         _openings = ISharesOneScenario.BuildOnce(() => PoolOpening.FirstOfNewClientsAsync(ServiceAddress, () => Throws(whatTheConnectsThrow)));
      }

      [Fact] public async Task it_throws_a_DbPoolServiceUnreachableException() =>
         (await _openings).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceUnreachableException)));

      [Fact] public async Task the_message_says_how_the_connects_failed_and_that_no_free_port_can_be_why_and_not_how_to_start_a_service() =>
         (await _openings).Must(all => all.All(it => it.Message == "The DbPool service could not be reached: connecting to 127.0.0.2:7531, which the project's setting CompzeDbPoolService names, "
                                                                 + $"failed on this machine, and didn't succeed within 5 seconds. It failed with {_whatTheConnectsThrow}, as when no port is free, "
                                                                 + $"which doesn't show whether the service runs: {new SocketException((int)_whatTheConnectsThrow).Message}"));

      [Fact] public async Task it_keeps_trying_for_the_5_seconds_that_the_search_may_take() =>
         (await _openings).Must(all => all.All(it => it.Took >= PatienceWhileFindingTheService - TimeSpan.FromMilliseconds(100) && it.Took < PatienceWhileFindingTheService + TimeSpan.FromSeconds(3)));

      ///<summary>As when open connections, or listeners, hold every port.</summary>
      public class as_every_port_is_in_use() : with_no_free_port_for_as_long_as_it_looks(SocketError.NoBufferSpaceAvailable);

      ///<summary>As when many connections to the service wait out their close: their ports are free for a connection to another address.</summary>
      public class as_every_port_is_in_use_for_a_connection_to_the_services_address() : with_no_free_port_for_as_long_as_it_looks(SocketError.AddressAlreadyInUse);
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
