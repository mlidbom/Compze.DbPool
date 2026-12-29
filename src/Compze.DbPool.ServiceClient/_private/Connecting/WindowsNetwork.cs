using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The network of Windows.</summary>
sealed class WindowsNetwork : OperatingSystemNetwork
{
   ///<summary>Whether <paramref name="failure"/> is what Windows returns when every port is in use,<br/>
   /// <see cref="SocketError.NoBufferSpaceAvailable"/>, or when each is in use for a connection to the same address, as one that waits out its<br/>
   /// close is, <see cref="SocketError.AddressAlreadyInUse"/>.</summary>
   ///<remarks>Neither shows that no port was free: Windows documents the first for a lack of buffer space too, and a defect of its port tracker<br/>
   /// brings it about while thousands of ports are free.</remarks>
   public override bool IsLocalFailure(SocketException failure) => failure.SocketErrorCode is SocketError.NoBufferSpaceAvailable or SocketError.AddressAlreadyInUse;
}
