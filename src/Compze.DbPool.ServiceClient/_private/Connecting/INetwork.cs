using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>What <see cref="BlockingConnect"/> needs of the network. Its calls block until they succeed or throw a <see cref="SocketException"/>. A<br/>
/// specification passes one of its own to have a connect fail as no specification can make the operating system fail it, such as when no<br/>
/// port is free.</summary>
interface INetwork
{
   ///<summary>The network of the operating system that this process runs on.</summary>
   static INetwork OperatingSystem { get; } = System.OperatingSystem.IsWindows() ? new WindowsNetwork()
                                              : System.OperatingSystem.IsLinux() ? new LinuxNetwork()
                                              : new OperatingSystemNetwork();

   ///<summary>Looks up the addresses of <paramref name="host"/>.</summary>
   IPAddress[] GetAddresses(DnsEndPoint host);

   ///<summary>Connects <paramref name="socket"/>, a blocking one, to <paramref name="address"/>.</summary>
   void Connect(Socket socket, IPEndPoint address);

   ///<summary>What is known to bring about the <paramref name="error"/> of a connect to <paramref name="address"/>, where the operating system's own<br/>
   /// message doesn't tell, such as <c>no port is free on this machine</c>. Null when nothing is known. It needn't be the cause.</summary>
   string? FindPossibleCause(SocketError error, IPEndPoint address);
}
