using System.Net;
using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Listening;

///<summary>The connection a pool's request came over, as what answers the request sees it: answering an <see cref="OpenPool"/>, the service<br/>
/// holds the connection open until the client ends it, and takes the pool back once it does, as the client's process ends.</summary>
sealed class ConnectionOfARequest
{
   ///<summary>What to do once the connection ends, set while the request is answered, before the answer is written: read by the listener<br/>
   /// once it has the answer.</summary>
   Action? _whenItEnds;

   ///<summary>The connection from <paramref name="from"/>, the client's end, to <paramref name="to"/>, the service's.</summary>
   internal ConnectionOfARequest(IPEndPoint from, IPEndPoint to) => ComesFromThisMachine = IsLocal(from.Address, to.Address);

   ///<summary>Whether the client's end is on the service's machine: it has the address that the client connected to, or a loopback address.<br/>
   /// A connection between two processes of one machine leaves from the address it goes to, whichever of the machine's addresses that is.</summary>
   internal bool ComesFromThisMachine { get; }

   ///<summary>Whether the connection holds the pool open, once the request is answered, until the client ends it.</summary>
   internal bool IsHeldOpen => _whenItEnds != null;

   ///<summary>Holds the connection open, once the request is answered, until the client ends it, and has <paramref name="whenItEnds"/> called<br/>
   /// then: also when the connection ends before the answer reached the client, but not when the service stops.</summary>
   internal void HoldOpenUntilItEnds(Action whenItEnds) => _whenItEnds = whenItEnds;

   ///<summary>Tells whoever holds the connection open that it ended.</summary>
   internal void Ended() => _whenItEnds?.Invoke();

   ///<summary>Whether a connection from <paramref name="from"/> to <paramref name="to"/> is between two processes of one machine. An IPv4 address<br/>
   /// reaches a listener of IPv6 and IPv4 alike mapped to IPv6, at both ends.</summary>
   static bool IsLocal(IPAddress from, IPAddress to) => IPAddress.IsLoopback(Unmapped(from)) || Unmapped(from).Equals(Unmapped(to));

   static IPAddress Unmapped(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;
}
