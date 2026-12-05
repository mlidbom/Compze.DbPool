using System.Data.Common;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>An open connection of its own to a database, as a test may leak one past the pool that lent it the database, until it is disposed.<br/>
/// Disposing it again does nothing.</summary>
sealed class LeakedConnection : IAsyncDisposable
{
   readonly DbConnection _connection;
   bool _disposed;

   internal LeakedConnection(DbConnection connection, SqlSession session)
   {
      _connection = connection;
      Session = session;
   }

   ///<summary>The session of the connection.</summary>
   internal SqlSession Session { get; }

   public async ValueTask DisposeAsync()
   {
      if(_disposed) return;
      _disposed = true;
      await _connection.DisposeAsync();
   }
}
