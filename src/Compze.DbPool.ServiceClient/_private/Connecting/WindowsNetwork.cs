using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The network of Windows.</summary>
sealed class WindowsNetwork : OperatingSystemNetwork
{
   ///<summary>Windows returns <see cref="SocketError.NoBufferSpaceAvailable"/> when every port is in use, and<br/>
   /// <see cref="SocketError.AddressAlreadyInUse"/> when each is in use for a connection to the same address, as one that waits out its close is.</summary>
   ///<remarks>Neither shows that no port was free: Windows documents the first for a lack of buffer space too, and a defect of its port tracker<br/>
   /// brings it about while thousands of ports are free.</remarks>
   public override string? FindPossibleCause(SocketError error, IPEndPoint address) => error switch
   {
      SocketError.NoBufferSpaceAvailable => "no port is free on this machine",
      SocketError.AddressAlreadyInUse    => NoPortIsFreeForTheAddress,
      _                                  => null
   };
}
