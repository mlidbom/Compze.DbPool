using System.Net;
using System.Net.Sockets;
using Compze.DbPool.ServiceClient._private.Connecting;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.Service.InternalSpecifications.FailingConnects;

///<summary>A network whose connects and lookups do what a specification has them do, such as fail as when no port is free: a real shortage of ports<br/>
/// would cost every process on the machine its connections. It knows of its errors what the network of Windows, or of Linux, knows of them,<br/>
/// whichever operating system it runs on.</summary>
sealed class NetworkTestDouble : INetwork
{
   readonly INetwork _operatingSystem;
   readonly Func<IPAddress[]> _lookUp;
   readonly ConnectBehavior _connect;
   readonly IThreadShared<List<Socket>> _sockets = IThreadShared.New(new List<Socket>());

   NetworkTestDouble(INetwork operatingSystem, ConnectBehavior connect, Func<IPAddress[]> lookUp)
   {
      _operatingSystem = operatingSystem;
      _connect = connect;
      _lookUp = lookUp;
   }

   ///<summary>One of Windows, on which each host has <paramref name="addresses"/>.</summary>
   internal static NetworkTestDouble OfWindows(ConnectBehavior connect, params IPAddress[] addresses) => new(new WindowsNetwork(), connect, () => addresses);

   ///<summary>One of Linux, on which each host has <paramref name="addresses"/>.</summary>
   internal static NetworkTestDouble OfLinux(ConnectBehavior connect, params IPAddress[] addresses) => new(new LinuxNetwork(), connect, () => addresses);

   ///<summary>One whose lookups go as <paramref name="lookUp"/> has it, and whose connects never get their turn.</summary>
   internal static NetworkTestDouble WhoseLookups(Func<IPAddress[]> lookUp) => new(new OperatingSystemNetwork(), Throws(SocketError.SocketError), lookUp);

   public IPAddress[] GetAddresses(DnsEndPoint host) => _lookUp();

   public void Connect(Socket socket, IPEndPoint address)
   {
      _sockets.Locked(it => it.Add(socket));
      _connect(socket, address);
   }

   ///<summary>The socket of each connect so far.</summary>
   internal IReadOnlyList<Socket> Sockets => _sockets.Locked(it => it.ToList());

   public string? FindPossibleCause(SocketError error, IPEndPoint address) => _operatingSystem.FindPossibleCause(error, address);

   ///<summary>Connects <paramref name="socket"/> to <paramref name="address"/>, or throws what the operating system would.</summary>
   internal delegate void ConnectBehavior(Socket socket, IPEndPoint address);

   internal static ConnectBehavior Succeeds => INetwork.OperatingSystem.Connect;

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
