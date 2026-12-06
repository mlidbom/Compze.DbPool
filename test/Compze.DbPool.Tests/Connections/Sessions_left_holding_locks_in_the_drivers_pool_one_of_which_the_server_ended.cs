using System.Data.Common;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.XUnit;

namespace Compze.DbPool.Tests.Connections;

///<summary>Three connections to a database of a pool, open at once, each have their session take locks that outlive the connection, and are<br/>
/// closed, back into the provider's pool. Then the server ends the second session while it sits idle in the pool, as a server's administrator<br/>
/// may, and the pool is disposed. Before it returns the database, the process has the server reset each session the driver still has.</summary>
///<remarks>A driver doesn't always hand out each idle session before it opens a new one: SqlClient and MySqlConnector replace an ended session<br/>
/// with a new one as they come to it, before the idle sessions after it, and Npgsql hands it out as it is, which fails its first statement.<br/>
/// The second of three sessions closed is the one each driver comes to before the last idle one.</remarks>
public class Sessions_left_holding_locks_in_the_drivers_pool_one_of_which_the_server_ended : UniversalTestBase
{
   const int Sessions = 3;
   const int TheOneTheServerEnds = 1;

   readonly IDbPool _observersPool = DbPoolTestBase.CreatePool();
   readonly DbConnection _observer;
   readonly IReadOnlyList<long> _locksHeldByTheOthersOnceThePoolWasDisposed;

   public Sessions_left_holding_locks_in_the_drivers_pool_one_of_which_the_server_ended()
   {
      _observer = _observersPool.DatabaseFor("observes the locks of the other pool's sessions").OpenConnection();
      using var pool = DbPoolTestBase.CreatePool();
      var database = pool.DatabaseFor("left holding locks");
      var connections = Enumerable.Range(0, Sessions).Select(_ => database.OpenConnection()).ToList();
      var sessions = connections.Select(SessionsOfTheServer.SessionOf).ToList();
      for(var number = 0; number < Sessions; number++) SessionsOfTheServer.TakeLocksThatOutliveTheConnection(connections[number], number);
      connections.ForEach(it => it.Dispose());

      SessionsOfTheServer.EndTheSession(sessions[TheOneTheServerEnds], _observer);
      pool.Dispose();
      _locksHeldByTheOthersOnceThePoolWasDisposed = [..sessions.Where((_, number) => number != TheOneTheServerEnds).Select(it => SessionsOfTheServer.LocksHeldOnceTheyAreNoneBy(it, _observer))];
   }

   protected override void DisposeInternal()
   {
      _observer.Dispose();
      _observersPool.Dispose();
   }

   [PCT] public void the_other_sessions_hold_no_lock_once_the_pool_is_disposed() => _locksHeldByTheOthersOnceThePoolWasDisposed.Must().SequenceEqual([0L, 0L]);
}
