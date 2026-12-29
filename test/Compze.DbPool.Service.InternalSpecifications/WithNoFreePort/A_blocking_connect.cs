using System.Net;
using System.Net.Sockets;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.ServiceClient._private.Connecting;
using Compze.Must;
using Compze.xUnitBDD;
using static Compze.DbPool.Service.InternalSpecifications.WithNoFreePort.NetworkTestDouble;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.WithNoFreePort;

///<summary>A <see cref="BlockingConnect"/> to a service whose machine has one address, or two, while this machine has no free port for a connection<br/>
/// to one of them: what it throws once its patience ends says what the connects showed, whatever the order they ended in.</summary>
public static class A_blocking_connect
{
   static readonly IPAddress FirstAddress = IPAddress.IPv6Loopback;
   static readonly IPAddress SecondAddress = IPAddress.Loopback;

   ///<summary>Too short for a connect to show that nothing answers: that takes 3 seconds.</summary>
   static readonly TimeSpan ShortPatience = TimeSpan.FromSeconds(1);

   ///<summary>For a connect that ends long before its patience does.</summary>
   static readonly TimeSpan LongPatience = TimeSpan.FromSeconds(30);

   static Exception WhatItThrows(ConnectBehavior connect, TimeSpan patience, params IPAddress[] addresses) =>
      Invoking(() => BlockingConnect.To(new NetworkTestDouble(connect, addresses), new DnsEndPoint("dbpool-service.invalid", 7531), patience, CancellationToken.None).Dispose()).Must().Throw<Exception>().Which;

   public class with_no_free_port_for_one_of_two_addresses
   {
      static Exception WhatItThrowsWhenTheOther(ConnectBehavior other, IPAddress withoutAPort) =>
         WhatItThrows(At(withoutAPort, FindsNoFreePort, elsewhere: other), ShortPatience, FirstAddress, SecondAddress);

      [XF] public void throws_a_LocalConnectFailureException_when_the_second_refuses() => WhatItThrowsWhenTheOther(IsRefused, withoutAPort: FirstAddress).Must(it => it is LocalConnectFailureException);
      [XF] public void throws_a_LocalConnectFailureException_when_the_first_refuses() => WhatItThrowsWhenTheOther(IsRefused, withoutAPort: SecondAddress).Must(it => it is LocalConnectFailureException);
      [XF] public void throws_a_LocalConnectFailureException_when_the_second_never_answers() => WhatItThrowsWhenTheOther(IsNeverAnswered, withoutAPort: FirstAddress).Must(it => it is LocalConnectFailureException);
      [XF] public void throws_a_LocalConnectFailureException_when_the_first_never_answers() => WhatItThrowsWhenTheOther(IsNeverAnswered, withoutAPort: SecondAddress).Must(it => it is LocalConnectFailureException);
   }

   public class that_gets_a_port
   {
      [XF] public void a_second_before_its_patience_ends_and_no_answer_throws_a_LocalConnectFailureException() =>
         WhatItThrows(InTurn(FindsNoFreePort, IsNeverAnswered), ShortPatience, FirstAddress).Must(it => it is LocalConnectFailureException);

      [XF] public void five_seconds_before_its_patience_ends_and_no_answer_throws_a_TimeoutException() =>
         WhatItThrows(InTurn(FindsNoFreePort, IsNeverAnswered), patience: TimeSpan.FromSeconds(5), FirstAddress).Must(it => it is TimeoutException);

      ///<summary>The other address refused before, while this one had no port.</summary>
      [XF] public void and_is_refused_at_its_last_address_throws_that_it_was_refused() =>
         WhatItThrows(At(FirstAddress, InTurn(FindsNoFreePort, FindsNoFreePort, IsRefused), elsewhere: IsRefused), LongPatience, FirstAddress, SecondAddress)
           .Must(it => it is SocketException { SocketErrorCode: SocketError.ConnectionRefused });

      ///<summary>As when Windows' port tracker fails the first connect, while thousands of ports are free: see<br/>
      /// windows-port-tracker-fails-a-random-port in dev_docs/hacks-and-fragile-ways.md.</summary>
      [XF] public void with_its_second_connect_returns_that_ones_socket()
      {
         using var listener = TcpListener.StartNew(new IPEndPoint(IPAddress.Loopback, 0));
         using var connected = BlockingConnect.To(new NetworkTestDouble(InTurn(FindsNoFreePort, Succeeds)), listener.LocalEndpoint, LongPatience, CancellationToken.None);
         connected.RemoteEndPoint.Must().Be(listener.LocalEndpoint);
      }
   }

   public class cancelled_while_it_waits_for_a_free_port
   {
      [XF] public void throws_an_OperationCanceledException()
      {
         using var cancelledSoon = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
         Invoking(() => BlockingConnect.To(new NetworkTestDouble(FindsNoFreePort), new IPEndPoint(FirstAddress, 7531), LongPatience, cancelledSoon.Token).Dispose()).Must().Throw<OperationCanceledException>();
      }
   }
}
