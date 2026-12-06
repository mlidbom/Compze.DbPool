namespace Compze.DbPool._internal;

///<summary>Thrown by an <see cref="IDbPool"/>'s <see cref="IDisposable.Dispose"/> when connections the pool opened were still open: the pool<br/>
/// closed them, and returned their databases, but whoever used them still meant to, or forgot to close them. Either is a bug: another pool<br/>
/// is lent the database next, and a session left open, holding a lock, would keep its users waiting.</summary>
sealed class ConnectionsLeftOpenException : Exception
{
   internal ConnectionsLeftOpenException(IReadOnlyCollection<object> connectionsLeftOpen)
      : base($"This DbPool was disposed while {connectionsLeftOpen.Count} connection(s) it opened were still open, and closed them: {string.Join("; ", connectionsLeftOpen)}. Close each connection before disposing the pool.") {}
}
