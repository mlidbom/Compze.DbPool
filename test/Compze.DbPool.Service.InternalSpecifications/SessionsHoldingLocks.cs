using System.Data.Common;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>Open connections of their own to an instance, whose sessions hold locks, as the sessions of the tests of a busy server do, until it is<br/>
/// disposed.</summary>
sealed class SessionsHoldingLocks : IAsyncDisposable
{
   readonly IReadOnlyList<DbConnection> _connections;

   internal SessionsHoldingLocks(IReadOnlyList<DbConnection> connections) => _connections = connections;

   public async ValueTask DisposeAsync()
   {
      foreach(var connection in _connections) await connection.DisposeAsync();
   }
}
