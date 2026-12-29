using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.ServiceClient;
using Compze.DbPool.ServiceClient._private;
using Compze.Must;
using Compze.xUnitBDD;
using static Compze.DbPool.Service.InternalSpecifications.FailingConnects.NetworkTestDouble;

namespace Compze.DbPool.Service.InternalSpecifications.FailingConnects;

///<summary>A process looks for its DbPool service for the first time, and its connects fail. It throws a <see cref="DbPoolServiceNotFoundException"/>,<br/>
/// whose consumers start a service or stop trying, only when what it met means that it found no service. It goes on through any other failure<br/>
/// for the 5 seconds that the search may take, and then throws another exception. The message of either says what happened at each address of<br/>
/// the service's machine, and no more. The facts hold for a synchronous request and an asynchronous one alike.</summary>
public static class A_process_that_looks_for_its_DbPool_service
{
   const string AtAnAddress = "127.0.0.2:7531";
   const string AtAHostName = "dbpool-service.invalid:7531";

   static readonly TimeSpan PatienceWhileFindingTheService = TimeSpan.FromSeconds(5);
   static readonly IPAddress[] TwoAddresses = [IPAddress.IPv6Loopback, IPAddress.Loopback];

   static string OperatingSystemMessage(SocketError error) => $"{new SocketException((int)error).Message.TrimEnd('.')}.";

   ///<summary>With each number of seconds from 4 to 6 as 5: it is a little less when the machine was slow to start a connect, and a little more<br/>
   /// when it was slow to end the wait.</summary>
   static string WithWholePatience(string message) =>
      Regex.Replace(message, @"within (\d+)(?:\D\d+)? seconds", it => int.Parse(it.Groups[1].Value, CultureInfo.InvariantCulture) is >= 4 and <= 6 ? "within 5 seconds" : it.Value);

   public class where_every_address_refuses : ISharesOneScenario
   {
      readonly Task<IReadOnlyList<PoolOpening>> _openings = ISharesOneScenario.BuildOnce(() => PoolOpening.FirstOfNewClientsAsync(AtAHostName, () => OfWindows(IsRefused, TwoAddresses)));

      [XF] public async Task it_throws_a_DbPoolServiceNotFoundException() =>
         (await _openings).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceNotFoundException)));

      [XF] public async Task the_message_says_that_each_address_refused_the_connection() =>
         (await _openings).Must(all => all.All(it => it.Message.StartsWith($"No DbPool service was found: connecting to {AtAHostName}, which the project's setting CompzeDbPoolService names, failed. "
                                                                         + "[::1]:7531 refused the connection. 127.0.0.1:7531 refused the connection. ", StringComparison.Ordinal)));

      [XF] public async Task the_message_says_how_to_start_a_service_if_none_runs() =>
         (await _openings).Must(all => all.All(it => it.Message.Contains("If no DbPool service runs, start one on this machine", StringComparison.Ordinal)));

      [XF] public async Task it_throws_before_the_search_would_end() =>
         (await _openings).Must(all => all.All(it => it.Took < PatienceWhileFindingTheService));
   }

   ///<summary>The requests of all cases are made beside each other, as each takes 5 seconds.</summary>
   public class that_learns_nothing_of_the_service : ISharesOneScenario
   {
      readonly Task<IReadOnlyDictionary<string, IReadOnlyList<PoolOpening>>> _openings = ISharesOneScenario.BuildOnce(OpenAllAsync);

      static async Task<IReadOnlyDictionary<string, IReadOnlyList<PoolOpening>>> OpenAllAsync()
      {
         var openings = new Dictionary<string, Task<IReadOnlyList<PoolOpening>>>
                        {
                           [nameof(with_every_port_of_Windows_in_use)] = PoolOpening.FirstOfNewClientsAsync(AtAnAddress, () => OfWindows(Throws(SocketError.NoBufferSpaceAvailable))),
                           [nameof(with_every_port_of_Windows_in_use_for_the_services_address)] = PoolOpening.FirstOfNewClientsAsync(AtAnAddress, () => OfWindows(Throws(SocketError.AddressAlreadyInUse))),
                           [nameof(with_every_port_of_Linux_in_use_for_the_services_address)] = PoolOpening.FirstOfNewClientsAsync(AtAnAddress, () => OfLinux(Throws(SocketError.AddressNotAvailable))),
                           [nameof(on_Linux_with_IPv6_turned_off_where_the_other_address_refuses)] =
                              PoolOpening.FirstOfNewClientsAsync(AtAHostName, () => OfLinux(At(IPAddress.IPv6Loopback, Throws(SocketError.AddressNotAvailable), elsewhere: IsRefused), TwoAddresses)),
                           [nameof(on_Windows_with_no_free_port_for_one_address_where_the_other_refuses)] =
                              PoolOpening.FirstOfNewClientsAsync(AtAHostName, () => OfWindows(At(IPAddress.IPv6Loopback, IsRefused, elsewhere: Throws(SocketError.AddressAlreadyInUse)), TwoAddresses)),
                           [nameof(with_the_network_unreachable)] = PoolOpening.FirstOfNewClientsAsync(AtAnAddress, () => OfWindows(Throws(SocketError.NetworkUnreachable))),
                           [nameof(where_nothing_answers)] = PoolOpening.FirstOfNewClientsAsync(AtAnAddress, () => OfWindows(IsNeverAnswered)),
                           [nameof(where_one_address_refuses_and_the_other_never_answers)] =
                              PoolOpening.FirstOfNewClientsAsync(AtAHostName, () => OfWindows(At(IPAddress.IPv6Loopback, IsNeverAnswered, elsewhere: IsRefused), TwoAddresses)),
                           [nameof(whose_lookups_of_the_machines_name_fail_for_now)] = PoolOpening.FirstOfNewClientsAsync(AtAHostName, () => WhoseLookups(() => throw new SocketException((int)SocketError.TryAgain)))
                        };
         var ended = new Dictionary<string, IReadOnlyList<PoolOpening>>();
         foreach(var (named, opening) in openings) ended[named] = await opening;
         return ended;
      }

      [XF] public async Task it_throws_a_DbPoolServiceUnreachableException_in_each_case() =>
         (await _openings).Must(all => all.Values.All(both => both.All(it => it.Thrown == nameof(DbPoolServiceUnreachableException))));

      [XF] public async Task it_keeps_trying_for_the_5_seconds_that_the_search_may_take_in_each_case() =>
         (await _openings).Must(all => all.Values.All(both => both.All(it => it.Took >= PatienceWhileFindingTheService - TimeSpan.FromMilliseconds(100) && it.Took < PatienceWhileFindingTheService + TimeSpan.FromSeconds(3))));

      [XF] public async Task the_message_says_in_each_case_how_to_start_a_service_if_none_runs() =>
         (await _openings).Must(all => all.Values.All(both => both.All(it => it.Message.Contains(" That doesn't show whether a DbPool service runs there. ", StringComparison.Ordinal)
                                                                          && it.Message.Contains("If no DbPool service runs, start one on this machine", StringComparison.Ordinal))));

      [XF] public Task with_every_port_of_Windows_in_use() => TheMessageSaysAsync(
         nameof(with_every_port_of_Windows_in_use), AtAnAddress,
         $"The connect to {AtAnAddress} failed with NoBufferSpaceAvailable, as can happen when no port is free on this machine: {OperatingSystemMessage(SocketError.NoBufferSpaceAvailable)}");

      [XF] public Task with_every_port_of_Windows_in_use_for_the_services_address() => TheMessageSaysAsync(
         nameof(with_every_port_of_Windows_in_use_for_the_services_address), AtAnAddress,
         $"The connect to {AtAnAddress} failed with AddressAlreadyInUse, as can happen when no port of this machine is free for another connection to that address: {OperatingSystemMessage(SocketError.AddressAlreadyInUse)}");

      [XF] public Task with_every_port_of_Linux_in_use_for_the_services_address() => TheMessageSaysAsync(
         nameof(with_every_port_of_Linux_in_use_for_the_services_address), AtAnAddress,
         $"The connect to {AtAnAddress} failed with AddressNotAvailable, as can happen when no port of this machine is free for another connection to that address: {OperatingSystemMessage(SocketError.AddressNotAvailable)}");

      [XF] public Task on_Linux_with_IPv6_turned_off_where_the_other_address_refuses() => TheMessageSaysAsync(
         nameof(on_Linux_with_IPv6_turned_off_where_the_other_address_refuses), AtAHostName,
         $"The connect to [::1]:7531 failed with AddressNotAvailable, as can happen when IPv6 is turned off, or no port of this machine is free for another connection to that address: {OperatingSystemMessage(SocketError.AddressNotAvailable)} 127.0.0.1:7531 refused the connection.");

      [XF] public Task on_Windows_with_no_free_port_for_one_address_where_the_other_refuses() => TheMessageSaysAsync(
         nameof(on_Windows_with_no_free_port_for_one_address_where_the_other_refuses), AtAHostName,
         $"[::1]:7531 refused the connection. The connect to 127.0.0.1:7531 failed with AddressAlreadyInUse, as can happen when no port of this machine is free for another connection to that address: {OperatingSystemMessage(SocketError.AddressAlreadyInUse)}");

      [XF] public Task with_the_network_unreachable() => TheMessageSaysAsync(
         nameof(with_the_network_unreachable), AtAnAddress,
         $"The connect to {AtAnAddress} failed with NetworkUnreachable: {OperatingSystemMessage(SocketError.NetworkUnreachable)}");

      [XF] public Task where_nothing_answers() => TheMessageSaysAsync(
         nameof(where_nothing_answers), AtAnAddress,
         $"{AtAnAddress} gave no answer within 5 seconds.");

      [XF] public Task where_one_address_refuses_and_the_other_never_answers() => TheMessageSaysAsync(
         nameof(where_one_address_refuses_and_the_other_never_answers), AtAHostName,
         "[::1]:7531 gave no answer within 5 seconds. 127.0.0.1:7531 refused the connection.");

      [XF] public Task whose_lookups_of_the_machines_name_fail_for_now() => TheMessageSaysAsync(
         nameof(whose_lookups_of_the_machines_name_fail_for_now), AtAHostName,
         $"The lookup of the name dbpool-service.invalid failed with TryAgain: {OperatingSystemMessage(SocketError.TryAgain)}");

      ///<summary>Asserts that both requests of the case <paramref name="named"/> say just <paramref name="whatHappened"/> before the advice.</summary>
      async Task TheMessageSaysAsync(string named, string service, string whatHappened)
      {
         var expected = $"The DbPool service could not be reached: connecting to {service}, which the project's setting CompzeDbPoolService names, didn't succeed within 5 seconds. {whatHappened} That doesn't show";
         (await _openings)[named].Must(both => both.All(it => WithWholePatience(it.Message).StartsWith(expected, StringComparison.Ordinal)));
      }
   }

   ///<summary>As a port forwarder with nothing behind it does.</summary>
   public class where_each_connection_is_accepted_and_ended : ISharesOneScenario
   {
      readonly Task<Openings> _openings = ISharesOneScenario.BuildOnce(async () =>
      {
         await using var listener = new ListenerEndingEachConnection();
         var service = listener.Address;

         //Each request takes 200 milliseconds at least, so that the 14th connect has less than the 3 seconds that show that nothing answers.
         var connectsThatTheListenerAccepts = Enumerable.Repeat(Succeeds, 13);
         var toTheEnd = PoolOpening.FirstOfNewClientsAsync(service, () => OfWindows(Succeeds));
         return new Openings(untilTheLastIsNeverAnswered: await PoolOpening.FirstOfNewClientsAsync(service, () => OfWindows(InTurn([..connectsThatTheListenerAccepts, IsNeverAnswered]))),
                             toTheEnd: await toTheEnd);
      });

      [XF] public async Task it_throws_a_DbPoolServiceUnreachableException_saying_that_the_connection_was_made_and_ended() =>
         (await _openings).ToTheEnd.Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceUnreachableException)
                                                          && it.Message.StartsWith("No DbPool service answered: the connection to ", StringComparison.Ordinal)
                                                          && it.Message.Contains(" ended before an answer came: ", StringComparison.Ordinal)));

      [XF] public async Task it_keeps_trying_for_the_5_seconds_that_the_search_may_take() =>
         (await _openings).ToTheEnd.Must(all => all.All(it => it.Took >= PatienceWhileFindingTheService - TimeSpan.FromMilliseconds(300) && it.Took < PatienceWhileFindingTheService + TimeSpan.FromSeconds(3)));

      [XF] public async Task it_says_the_same_when_the_last_connect_had_too_little_time_to_be_answered() =>
         (await _openings).UntilTheLastIsNeverAnswered.Must(all => all.All(it => it.Message.StartsWith("No DbPool service answered: the connection to ", StringComparison.Ordinal)));

      ///<summary>How the requests ended.</summary>
      sealed class Openings
      {
         internal Openings(IReadOnlyList<PoolOpening> toTheEnd, IReadOnlyList<PoolOpening> untilTheLastIsNeverAnswered)
         {
            ToTheEnd = toTheEnd;
            UntilTheLastIsNeverAnswered = untilTheLastIsNeverAnswered;
         }

         internal IReadOnlyList<PoolOpening> ToTheEnd { get; }
         internal IReadOnlyList<PoolOpening> UntilTheLastIsNeverAnswered { get; }
      }

      sealed class ListenerEndingEachConnection : IAsyncDisposable
      {
         readonly TcpListener _listener = TcpListener.StartNew(new IPEndPoint(IPAddress.Loopback, 0));
         readonly CancellationTokenSource _stopping = new();
         readonly Task _ending;

         internal ListenerEndingEachConnection() => _ending = Task.Run(EndEachConnectionAsync);

         internal string Address => ((IPEndPoint)_listener.LocalEndpoint).ToString();

         async Task EndEachConnectionAsync()
         {
            try
            {
               while(true) (await _listener.AcceptSocketAsync(_stopping.Token)).Dispose();
            }
            catch(OperationCanceledException) when(_stopping.IsCancellationRequested) {}
         }

         public async ValueTask DisposeAsync()
         {
            await _stopping.CancelAsync();
            await _ending;
            _listener.Dispose();
            _stopping.Dispose();
         }
      }
   }

   public class whose_connects_fail_until_one_is_refused : ISharesOneScenario
   {
      readonly Task<IReadOnlyList<PoolOpening>> _openings = ISharesOneScenario.BuildOnce(() =>
      {
         var noFreePort = Throws(SocketError.NoBufferSpaceAvailable);
         return PoolOpening.FirstOfNewClientsAsync(AtAnAddress, () => OfWindows(InTurn(noFreePort, noFreePort, noFreePort, IsRefused)));
      });

      [XF] public async Task it_throws_a_DbPoolServiceNotFoundException_saying_only_that_the_connection_was_refused() =>
         (await _openings).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceNotFoundException) && it.Message.Contains($"failed. {AtAnAddress} refused the connection. The PostgreSQL", StringComparison.Ordinal)));

      [XF] public async Task it_throws_before_the_search_would_end() =>
         (await _openings).Must(all => all.All(it => it.Took < PatienceWhileFindingTheService));
   }

   public class whose_connects_fail_until_one_succeeds : ISharesOneScenario
   {
      readonly Task<IReadOnlyList<PoolOpening>> _openings = ISharesOneScenario.BuildOnce(async () =>
      {
         await using var service = await DbPoolService.StartAsync(new DbPoolServiceConfiguration { ListenOn = IPAddress.Loopback, Port = 0, PoolName = "spec_failing_connects" });
         var noFreePort = Throws(SocketError.NoBufferSpaceAvailable);
         return await PoolOpening.FirstOfNewClientsAsync(service.Address.ToString(), () => OfWindows(InTurn(noFreePort, noFreePort, noFreePort, Succeeds)));
      });

      ///<summary>The specification's service owns no SQL instance, so its answer is a refusal.</summary>
      [XF] public async Task it_gets_the_services_answer() =>
         (await _openings).Must(all => all.All(it => it.Thrown == nameof(DbPoolServiceRefusedException)));
   }
}
