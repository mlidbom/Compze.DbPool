using System.Data.Common;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Tests.Connections;

///<summary>A connection to a database of a pool has its session take locks that outlive the connection, a lock the session holds until it ends,<br/>
/// as Compze's process locks are taken, and a transaction begun in SQL, and is closed, back into the provider's pool, which keeps the session<br/>
/// as it is, locks and all. Then the pool is disposed: before it returns the database, the process has the server reset the session, on SQL<br/>
/// Server, whose sessions it keeps for its next borrower of the database, and ends it, on PostgreSQL and MySQL, whose sessions it keeps none of.</summary>
public class A_session_left_holding_locks_by_a_connection_closed_into_the_drivers_pool : UniversalTestBase
{
   readonly IDbPool _observersPool = DbPoolTestBase.CreatePool();
   readonly DbConnection _observer;
   readonly long _locksHeldOnceThePoolWasDisposed;

   public A_session_left_holding_locks_by_a_connection_closed_into_the_drivers_pool()
   {
      _observer = _observersPool.DatabaseFor("observes the locks of the other pool's session").OpenConnection();
      using var pool = DbPoolTestBase.CreatePool();
      long session;
      using(var connection = pool.DatabaseFor("left holding locks").OpenConnection())
      {
         session = SessionsOfTheServer.SessionOf(connection);
         SessionsOfTheServer.TakeLocksThatOutliveTheConnection(connection);
      }

      pool.Dispose();
      _locksHeldOnceThePoolWasDisposed = SessionsOfTheServer.LocksHeldOnceTheyAreNoneBy(session, _observer);
   }

   protected override void DisposeInternal()
   {
      _observer.Dispose();
      _observersPool.Dispose();
   }

   [PCT] public void the_session_holds_no_lock_once_the_pool_is_disposed() => _locksHeldOnceThePoolWasDisposed.Must().Be(0L);
}
