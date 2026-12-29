using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The network of an operating system none of whose errors shows that a connect failed on this machine, such as Linux.</summary>
class OperatingSystemNetwork : INetwork
{
   public IPAddress[] GetAddresses(DnsEndPoint host) => Dns.GetHostAddresses(host.Host, host.AddressFamily);

   public void Connect(Socket socket, IPEndPoint address) => socket.Connect(address);

   ///<summary>False: what Linux returns when no port is free, <see cref="SocketError.AddressNotAvailable"/>, it also returns for a connect to an IPv6<br/>
   /// address where IPv6 is turned off, as to <c>localhost</c>'s <c>::1</c>. Were that a local failure, a process that finds no service there would<br/>
   /// go on trying, and not say how to start one.</summary>
   public virtual bool IsLocalFailure(SocketException failure) => false;
}
