using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The network of any operating system.</summary>
class OperatingSystemNetwork : INetwork
{
   ///<summary>A possible cause: ports may be free for connections to other addresses.</summary>
   protected const string NoPortIsFreeForTheAddress = "no port of this machine is free for another connection to that address";

   public IPAddress[] GetAddresses(DnsEndPoint host) => Dns.GetHostAddresses(host.Host, host.AddressFamily);

   public void Connect(Socket socket, IPEndPoint address) => socket.Connect(address);

   public virtual string? FindPossibleCause(SocketError error, IPEndPoint address) => null;
}
