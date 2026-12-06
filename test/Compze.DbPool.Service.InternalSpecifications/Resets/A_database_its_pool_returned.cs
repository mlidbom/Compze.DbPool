using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>A pool returns the database it held: the service resets it, and lends it to the next pool that reserves. The service may create<br/>
/// one database only, so the next pool waits for that one.</summary>
public class A_database_its_pool_returned : DbPoolServiceSpecification
{
   string _returned = "", _reservedNext = "";
   IReadOnlyList<SqlSession> _sessionsOfTheServiceConnectedToIt = [];

   protected override int MaximumNumberOfDatabases => 1;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _returned = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "returned");
      await ReturnThePoolsAsync();
      _reservedNext = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved next");
      _sessionsOfTheServiceConnectedToIt = await Instance.SessionsOfTheServiceConnectedToAsync(Instance.DatabaseNamed(_reservedNext));
   }

   [PCT] public void is_lent_to_the_next_pool_that_reserves() => Instance.DatabaseNamed(_reservedNext).Must().Be(Instance.DatabaseNamed(_returned));

   [PCT] public void on_SQL_Server_and_MySQL_no_session_of_the_service_is_left_connected_to_it_once_the_service_has_reset_it()
   {
      Assert.SkipWhen(Instance.Layer == SqlLayer.PgSql, "A PostgreSQL session can't switch databases: the service keeps one of its own in the database.");
      _sessionsOfTheServiceConnectedToIt.Must().BeEmpty();
   }

   [PCT] public void on_PostgreSQL_one_session_of_the_service_stays_connected_to_it_once_the_service_has_reset_it()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.PgSql, "SQL Server's and MySQL's sessions switch databases: the service resets a database on one that switches back out.");
      _sessionsOfTheServiceConnectedToIt.Must().HaveCount(1);
   }
}
