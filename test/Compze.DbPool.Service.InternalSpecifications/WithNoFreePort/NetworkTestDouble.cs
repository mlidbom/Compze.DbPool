using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Compze.DbPool.ServiceClient._private.Connecting;

namespace Compze.DbPool.Service.InternalSpecifications.WithNoFreePort;

///<summary>Connects as a specification has it connect, such as finding no free port: a real shortage would cost every process on the machine its<br/>
/// connections. Each host has the addresses it was created with.</summary>
sealed class NetworkTestDouble : INetwork
{
   readonly Connecting _connect;
   readonly IPAddress[] _addresses;

   internal NetworkTestDouble(Connecting connect, params IPAddress[] addresses)
   {
      _connect = connect;
      _addresses = addresses;
   }

   public IPAddress[] GetAddresses(DnsEndPoint host) => _addresses;

   public void Connect(Socket socket, IPEndPoint address) => _connect(socket, address);

   ///<summary>Connects <paramref name="socket"/> to <paramref name="address"/>, or throws what the operating system would.</summary>
   internal delegate void Connecting(Socket socket, IPEndPoint address);

   internal static Connecting Succeeds => INetwork.OperatingSystem.Connect;

   ///<summary>What Windows throws while every port is in use.</summary>
   internal static Connecting FindsNoFreePort => Throws(SocketError.NoBufferSpaceAvailable);

   internal static Connecting IsRefused => Throws(SocketError.ConnectionRefused);

   ///<summary>Blocks for longer than the specifications wait for a connect, and then times out, as the operating system has it.</summary>
   internal static Connecting IsNeverAnswered => (_, _) =>
   {
      Thread.Sleep(TimeSpan.FromSeconds(10));
      throw new SocketException((int)SocketError.TimedOut);
   };

   internal static Connecting Throws(SocketError error) => (_, _) => throw new SocketException((int)error);

   ///<summary>The connects in turn: the first as the first of <paramref name="inTurn"/>, and each after the last as the last.</summary>
   internal static Connecting InTurn(params Connecting[] inTurn)
   {
      var connects = 0;
      return (socket, address) => inTurn[Math.Min(Interlocked.Increment(ref connects), inTurn.Length) - 1](socket, address);
   }

   ///<summary>Each connect that starts within <paramref name="period"/> from now as <paramref name="first"/>, and each later one as <paramref name="then"/>.</summary>
   internal static Connecting For(TimeSpan period, Connecting first, Connecting then)
   {
      var startedAt = Stopwatch.GetTimestamp();
      return (socket, address) => (Stopwatch.GetElapsedTime(startedAt) < period ? first : then)(socket, address);
   }

   ///<summary>Each connect to <paramref name="address"/> as <paramref name="there"/>, and each to another as <paramref name="elsewhere"/>.</summary>
   internal static Connecting At(IPAddress address, Connecting there, Connecting elsewhere) =>
      (socket, connectTo) => (connectTo.Address.Equals(address) ? there : elsewhere)(socket, connectTo);
}
