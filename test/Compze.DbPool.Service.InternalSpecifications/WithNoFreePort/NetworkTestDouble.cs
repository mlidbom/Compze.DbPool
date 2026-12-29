using System.Net;
using System.Net.Sockets;
using Compze.DbPool.ServiceClient._private.Connecting;

namespace Compze.DbPool.Service.InternalSpecifications.WithNoFreePort;

///<summary>The network of Windows, whose connects do what a specification has them do, such as fail as when no port is free: a real shortage of<br/>
/// ports would cost every process on the machine its connections. Each host has the addresses that the network was created with. It runs on<br/>
/// every operating system, so that the specifications do.</summary>
sealed class NetworkTestDouble : INetwork
{
   static readonly WindowsNetwork Windows = new();

   readonly ConnectBehavior _connect;
   readonly IPAddress[] _addresses;

   internal NetworkTestDouble(ConnectBehavior connect, params IPAddress[] addresses)
   {
      _connect = connect;
      _addresses = addresses;
   }

   public IPAddress[] GetAddresses(DnsEndPoint host) => _addresses;

   public void Connect(Socket socket, IPEndPoint address) => _connect(socket, address);

   public bool IsLocalFailure(SocketException failure) => Windows.IsLocalFailure(failure);

   ///<summary>Connects <paramref name="socket"/> to <paramref name="address"/>, or throws what the operating system would.</summary>
   internal delegate void ConnectBehavior(Socket socket, IPEndPoint address);

   internal static ConnectBehavior Succeeds => INetwork.OperatingSystem.Connect;

   ///<summary>What Windows throws while every port is in use.</summary>
   internal static ConnectBehavior FindsNoFreePort => Throws(SocketError.NoBufferSpaceAvailable);

   internal static ConnectBehavior IsRefused => Throws(SocketError.ConnectionRefused);

   ///<summary>Blocks for longer than the specifications wait for a connect, and then times out, as the operating system has it.</summary>
   internal static ConnectBehavior IsNeverAnswered => (_, _) =>
   {
      Thread.Sleep(TimeSpan.FromSeconds(10));
      throw new SocketException((int)SocketError.TimedOut);
   };

   internal static ConnectBehavior Throws(SocketError error) => (_, _) => throw new SocketException((int)error);

   ///<summary>The connects in turn: the first as the first of <paramref name="inTurn"/>, and each after the last as the last.</summary>
   internal static ConnectBehavior InTurn(params ConnectBehavior[] inTurn)
   {
      var connects = 0;
      return (socket, address) => inTurn[Math.Min(Interlocked.Increment(ref connects), inTurn.Length) - 1](socket, address);
   }

   ///<summary>Each connect to <paramref name="address"/> as <paramref name="there"/>, and each to another as <paramref name="elsewhere"/>.</summary>
   internal static ConnectBehavior At(IPAddress address, ConnectBehavior there, ConnectBehavior elsewhere) =>
      (socket, connectTo) => (connectTo.Address.Equals(address) ? there : elsewhere)(socket, connectTo);
}
