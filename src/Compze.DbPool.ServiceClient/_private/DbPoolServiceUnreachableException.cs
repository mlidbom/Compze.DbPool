namespace Compze.DbPool.ServiceClient._private;

///<summary>A pool could not reach the DbPool service it was configured to reserve its databases from, for as long as it waits for it: the<br/>
/// process had found the service, which then stayed away, or the connects to it failed on this machine, as when no port is free.</summary>
sealed class DbPoolServiceUnreachableException : Exception
{
   internal DbPoolServiceUnreachableException(string message, Exception? cause = null) : base(message, cause) {}
}
