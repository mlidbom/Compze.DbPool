using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>What <see cref="BlockingConnect"/> needs of the network: calls that block until they succeed or throw a<br/>
/// <see cref="SocketException"/>. A specification passes one of its own to have a connect fail as no specification can make the operating<br/>
/// system fail it, such as for want of a free port.</summary>
interface INetwork
{
   ///<summary>The network as the operating system offers it.</summary>
   static INetwork OperatingSystem { get; } = new OperatingSystemNetwork();

   ///<summary>Looks up the addresses of <paramref name="host"/>.</summary>
   IPAddress[] GetAddresses(DnsEndPoint host);

   ///<summary>Connects <paramref name="socket"/>, a blocking one, to <paramref name="address"/>.</summary>
   void Connect(Socket socket, IPEndPoint address);

   sealed class OperatingSystemNetwork : INetwork
   {
      public IPAddress[] GetAddresses(DnsEndPoint host) => Dns.GetHostAddresses(host.Host, host.AddressFamily);
      public void Connect(Socket socket, IPEndPoint address) => socket.Connect(address);
   }
}
