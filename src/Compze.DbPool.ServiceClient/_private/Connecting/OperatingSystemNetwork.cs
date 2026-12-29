using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The network of any operating system.</summary>
class OperatingSystemNetwork : INetwork
{
   protected const string NoPortIsFree = "no port is free on this machine";

   public IPAddress[] GetAddresses(DnsEndPoint host) => Dns.GetHostAddresses(host.Host, host.AddressFamily);

   public void Connect(Socket socket, IPEndPoint address) => socket.Connect(address);

   public virtual string? FindPossibleCause(SocketError error, IPEndPoint address) => null;
}
