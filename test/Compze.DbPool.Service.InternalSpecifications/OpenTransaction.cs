using System.Data.Common;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>A transaction left open on a connection of its own, holding its locks, until it is disposed: that closes the connection, which<br/>
/// rolls the transaction back. Disposing it again does nothing.</summary>
sealed class OpenTransaction : IAsyncDisposable
{
   readonly DbConnection _connection;
   readonly DbTransaction _transaction;
   readonly Func<Task<bool>> _hasTheSessionEnded;
   bool _disposed;

   ///<param name="hasTheSessionEnded">Whether the server has ended <paramref name="session"/>, as a specification may have the service do.</param>
   internal OpenTransaction(DbConnection connection, DbTransaction transaction, SqlSession session, Func<Task<bool>> hasTheSessionEnded)
   {
      _connection = connection;
      _transaction = transaction;
      Session = session;
      _hasTheSessionEnded = hasTheSessionEnded;
   }

   ///<summary>The session of the transaction's connection.</summary>
   internal SqlSession Session { get; }

   public async ValueTask DisposeAsync()
   {
      if(_disposed) return;
      _disposed = true;
      var theServerEndedTheSession = await _hasTheSessionEnded();
      try
      {
         await _connection.DisposeAsync();
         await _transaction.DisposeAsync();
      }
      //MySqlConnector rolls the transaction back as it closes the connection, and fails to, with a MySqlException, when the server ended
      //the session: the connection is gone all the same.
      catch(DbException) when(theServerEndedTheSession) {}
   }
}
