using System.Net;
using System.Net.Sockets;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.ServiceClient._private.Connecting;
using Compze.Must;
using Compze.xUnitBDD;
using static Compze.DbPool.Service.InternalSpecifications.FailingConnects.NetworkTestDouble;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.FailingConnects;

///<summary>A <see cref="BlockingConnect"/> whose first connect failed.</summary>
public static class A_blocking_connect
{
   static readonly IPEndPoint Service = new(IPAddress.Loopback, 7531);

   ///<summary>For a connect that ends long before its patience does.</summary>
   static readonly TimeSpan LongPatience = TimeSpan.FromSeconds(30);

   static ConnectBehavior FindsNoFreePort => Throws(SocketError.NoBufferSpaceAvailable);

   static Exception WhatItThrows(ConnectBehavior connect, TimeSpan patience) =>
      Invoking(() => BlockingConnect.To(OfWindows(connect), Service, patience, CancellationToken.None).Dispose()).Must().Throw<Exception>().Which;

   public class whose_second_connect_is_never_answered
   {
      ///<summary>One second is too short to say that nothing answers.</summary>
      [XF] public void says_after_a_second_how_the_first_failed() =>
         WhatItThrows(InTurn(FindsNoFreePort, IsNeverAnswered), patience: TimeSpan.FromSeconds(1)).Message.Must().Contain($"The connect to {Service} failed with NoBufferSpaceAvailable");

      [XF] public void says_after_five_seconds_that_the_address_gave_no_answer() =>
         WhatItThrows(InTurn(FindsNoFreePort, IsNeverAnswered), patience: TimeSpan.FromSeconds(5)).Message.Must().StartWith($"{Service} gave no answer within ");
   }

   public class whose_second_connect_succeeds
   {
      ///<summary>As when Windows' port tracker fails the first connect, while thousands of ports are free: see<br/>
      /// windows-port-tracker-fails-a-random-port in dev_docs/hacks-and-fragile-ways.md.</summary>
      [XF] public void returns_that_ones_socket()
      {
         using var listener = TcpListener.StartNew(new IPEndPoint(IPAddress.Loopback, 0));
         using var connected = BlockingConnect.To(OfWindows(InTurn(FindsNoFreePort, Succeeds)), listener.LocalEndpoint, LongPatience, CancellationToken.None);
         connected.RemoteEndPoint.Must().Be(listener.LocalEndpoint);
      }
   }

   public class cancelled_while_its_connects_fail
   {
      [XF] public void throws_an_OperationCanceledException()
      {
         using var cancelledSoon = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
         Invoking(() => BlockingConnect.To(OfWindows(FindsNoFreePort), Service, LongPatience, cancelledSoon.Token).Dispose()).Must().Throw<OperationCanceledException>();
      }
   }

   public class whose_second_connect_throws_what_no_failed_connect_does
   {
      [XF] public void throws_that_at_once() =>
         WhatItThrows(InTurn(FindsNoFreePort, (_, _) => throw new InvalidOperationException("a bug")), LongPatience).Must(it => it is InvalidOperationException);
   }

   ///<summary>Once it has ended, however it did, no connect of it goes on: each socket is closed, but the one that it returned.</summary>
   public class once_it_has_ended
   {
      static readonly IPAddress[] TwoAddresses = [IPAddress.IPv6Loopback, IPAddress.Loopback];

      static void LeavesNothingBehind(NetworkTestDouble network, Socket? returned = null)
      {
         var connects = network.Sockets.Count;
         Thread.Sleep(TimeSpan.FromMilliseconds(500)); //Longer than the pause between two connects.
         network.Sockets.Must(all => all.Count == connects && all.All(it => it.SafeHandle.IsClosed == (it != returned)));
      }

      static NetworkTestDouble ItThrows<TException>(NetworkTestDouble network, TimeSpan patience, CancellationToken cancellationToken = default) where TException : Exception
      {
         Invoking(() => BlockingConnect.To(network, new DnsEndPoint("dbpool-service.invalid", 7531), patience, cancellationToken).Dispose()).Must().Throw<TException>();
         return network;
      }

      [XF] public void as_every_address_refused_it_leaves_nothing_behind() =>
         LeavesNothingBehind(ItThrows<ConnectFailedException>(OfWindows(IsRefused, TwoAddresses), LongPatience));

      [XF] public void as_its_patience_ended_it_leaves_nothing_behind() =>
         LeavesNothingBehind(ItThrows<ConnectFailedException>(OfWindows(At(IPAddress.Loopback, FindsNoFreePort, elsewhere: IsNeverAnswered), TwoAddresses), patience: TimeSpan.FromSeconds(1)));

      [XF] public void as_it_was_cancelled_it_leaves_nothing_behind()
      {
         using var cancelledSoon = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
         LeavesNothingBehind(ItThrows<OperationCanceledException>(OfWindows(At(IPAddress.Loopback, FindsNoFreePort, elsewhere: IsNeverAnswered), TwoAddresses), LongPatience, cancelledSoon.Token));
      }

      ///<summary>The first address connects at once, but its connect returns only after the second address has had its turn and connected.</summary>
      [XF] public void as_both_addresses_connected_it_leaves_only_the_connection_that_it_returned()
      {
         using var listener = TcpListener.StartNew(new IPEndPoint(IPAddress.IPv6Any, 0));
         var network = OfWindows(At(IPAddress.IPv6Loopback, (socket, address) =>
         {
            Succeeds(socket, address);
            Thread.Sleep(TimeSpan.FromMilliseconds(600));
         }, elsewhere: Succeeds), TwoAddresses);
         using var returned = BlockingConnect.To(network, new DnsEndPoint("dbpool-service.invalid", ((IPEndPoint)listener.LocalEndpoint).Port), LongPatience, CancellationToken.None);
         LeavesNothingBehind(network, returned);
      }
   }
}
