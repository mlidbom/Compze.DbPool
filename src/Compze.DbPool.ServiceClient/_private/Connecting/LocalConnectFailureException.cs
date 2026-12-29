using System.Net;
using System.Net.Sockets;

namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The connects to the DbPool service failed on this machine, as when it has no free port, for the time allowed for the connection. That<br/>
/// doesn't show whether the service runs.</summary>
sealed class LocalConnectFailureException : Exception
{
   ///<param name="service">Where the service is.</param>
   ///<param name="patience">The time allowed for the connection.</param>
   ///<param name="failure">What the last connect that failed so threw.</param>
   internal LocalConnectFailureException(EndPoint service, TimeSpan patience, SocketException failure)
      : base($"Connecting to {service} failed on this machine, with {failure.SocketErrorCode}, and didn't succeed within {patience.TotalSeconds:0.#} seconds: {failure.Message}", failure) =>
      Failure = failure;

   ///<summary>What the last connect that failed on this machine threw.</summary>
   internal SocketException Failure { get; }
}
