namespace Compze.DbPool.ServiceClient._private.Connecting;

///<summary>The lookup of the DbPool service's host name did not finish in the time allowed for the connection.</summary>
sealed class NameResolutionTimeoutException(string host, TimeSpan patience)
   : TimeoutException($"Timed out resolving '{host}' after {patience.TotalSeconds:0.#} seconds.");
