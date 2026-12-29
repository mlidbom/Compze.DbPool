using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The network of Linux.</summary>
sealed class LinuxNetwork : OperatingSystemNetwork
{
   ///<summary>Linux returns <see cref="SocketError.AddressNotAvailable"/> when each port is in use for a connection to the same address, and also for<br/>
   /// every connect to an IPv6 address where IPv6 is turned off, as to <c>localhost</c>'s <c>::1</c>.</summary>
   public override string? FindPossibleCause(SocketError error, IPEndPoint address) =>
      error != SocketError.AddressNotAvailable ? null
      : address.AddressFamily == AddressFamily.InterNetworkV6 ? $"IPv6 is turned off, or {NoPortIsFreeForTheAddress}"
      : NoPortIsFreeForTheAddress;
}
