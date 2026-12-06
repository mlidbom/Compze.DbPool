using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Tests.Connections;

///<summary>A consumer's connection settings limit the driver's pool of a database to two sessions, as Compze's do for a pool of its own. Its<br/>
/// borrower opens two connections at once, and the server ends the session of the first while it is open, as a cancelled command can break<br/>
/// one: its next statement fails, and the driver discards it as it is closed. Then the pool is disposed. Before it returns the database, the<br/>
/// process has the server reset each session used that the driver still has: once it holds as many connections as the driver's pool may, it<br/>
/// has had every one, and gives up on the discarded session rather than wait for a third.</summary>
///<remarks>SqlClient would open a new session for the next statement in place of the ended one, unless told not to: <c>ConnectRetryCount</c> 0.</remarks>
public class A_database_whose_drivers_pool_holds_two_sessions_at_most_one_of_which_the_driver_discarded : DbPoolTestBase
{
   const int MostSessions = 2;
   readonly Exception? _whatTheDisposalThrew;

   public A_database_whose_drivers_pool_holds_two_sessions_at_most_one_of_which_the_driver_discarded()
   {
      using var observer = Pool.DatabaseFor("observes the other pool's sessions").OpenConnection();
      using var pool = CreatePool();
      var database = WithConnectionSettings(pool.DatabaseFor("two sessions at most"), it =>
      {
         it[MaxPoolSizeKeyword] = MostSessions;
         if(TestEnv.SqlLayer == SqlLayer.MsSql) it["ConnectRetryCount"] = 0;
      });
      var connections = Enumerable.Range(0, MostSessions).Select(_ => database.OpenConnection()).ToList();
      SessionsOfTheServer.EndTheSession(SessionsOfTheServer.SessionOf(connections[0]), observer);
      Record.Exception(() => SessionsOfTheServer.SessionOf(connections[0])).Must().NotBeNull();
      connections.ForEach(it => it.Dispose());
      _whatTheDisposalThrew = Record.Exception(pool.Dispose); //Disposing it again, as the scope ends, does nothing.
   }

   static string MaxPoolSizeKeyword => TestEnv.SqlLayer == SqlLayer.MsSql ? "Max Pool Size" : "Maximum Pool Size";

   [PCT] public void the_pool_is_disposed_without_an_exception() => _whatTheDisposalThrew.Must().BeNull();
}
