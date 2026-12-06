using Compze.Must;
using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Resets;

///<summary>What the service's ending of the sessions still holding locks in a returned database ends, asked to end one by its id: the<br/>
/// session it selected may have ended since, and its id gone to another, such as a test's that connected to the test's own database a<br/>
/// moment later and took a lock there. SQL Server gives a new session the id of an ended one at once: in a Compze CI run, the service<br/>
/// ended a test's session that way (CI run 47523048602). It ends only a user session that holds a lock in the database right then.</summary>
public class Ending_a_session_by_its_id_in_a_returned_database : DbPoolServiceSpecification
{
   string _returned = "", _ofAnotherPool = "";
   ServedSqlInstance _served = null!;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _returned = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "the returned database");
      _ofAnotherPool = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "another pool's database");
      _served = Instance.Served();
   }

   async Task<bool> EndsInTheReturnedDatabaseAsync(long sessionId) =>
      await _served.TryToEndTheSessionIfItStillHoldsALockInAsync(sessionId, Instance.DatabaseNamed(_returned), TestContext.Current.CancellationToken);

   [PCT] public async Task a_session_holding_a_lock_there_is_ended()
   {
      await using var holding = await Instance.ConnectionHoldingALockItTookInAsync(_returned);
      (await EndsInTheReturnedDatabaseAsync(holding.Session.Id)).Must().BeTrue();
      (await Instance.HasEndedWithinAsync(holding.Session, TimeSpan.FromSeconds(10))).Must().BeTrue();
   }

   [PCT] public async Task a_session_connected_there_that_holds_no_lock_is_left_running()
   {
      await using var idle = await Instance.IdleConnectionToAsync(_returned);
      (await EndsInTheReturnedDatabaseAsync(idle.Session.Id)).Must().BeFalse();
      (await Instance.HasEndedWithinAsync(idle.Session, TimeSpan.Zero)).Must().BeFalse();
   }

   [PCT] public async Task a_session_holding_a_lock_in_another_database_is_left_running()
   {
      await using var elsewhere = await Instance.ConnectionHoldingALockItTookInAsync(_ofAnotherPool);
      (await EndsInTheReturnedDatabaseAsync(elsewhere.Session.Id)).Must().BeFalse();
      (await Instance.HasEndedWithinAsync(elsewhere.Session, TimeSpan.Zero)).Must().BeFalse();
   }

   [PCT] public async Task one_of_the_servers_own_sessions_is_left_running_and_nothing_fails() =>
      (await EndsInTheReturnedDatabaseAsync(await Instance.IdOfOneOfTheServersOwnSessionsAsync())).Must().BeFalse();
}
