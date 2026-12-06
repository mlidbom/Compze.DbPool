using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.SessionsOfTheService;

///<summary>A pool that declared a table is lent a database the service set up with it and checked; its borrower writes a row into the table,<br/>
/// and the pool returns the database, whose tables the service checks, and which it empties and lends to the next pool declaring the same:<br/>
/// the service may create one database only. On SQL Server and MySQL the service works in a database on a session to the master database,<br/>
/// switched into it and back out. A PostgreSQL session can't switch databases: the service works in one on a session of its own there, which<br/>
/// it keeps idle there for its next work, rather than starting one for each step.</summary>
public class A_database_lent_with_a_table_returned_and_lent_again : DbPoolServiceSpecification
{
   const string ReservationName = "declared";
   const string Table = "declared_by_the_pool";

   string _lentFirst = "", _lentNext = "";
   IReadOnlyList<SqlSession> _sessionsOfTheServiceOnceSetUp = [], _sessionsOfTheServiceOnceEmptied = [];

   protected override int MaximumNumberOfDatabases => 1;

   protected string DatabaseName => Instance.DatabaseNamed(_lentFirst);

   ///<summary>What happens while the first pool holds the database, once its borrower has written a row into the table.</summary>
   protected virtual Task WhileTheFirstPoolHoldsItAsync() => Task.CompletedTask;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _lentFirst = await ConnectionStringOfTheDatabaseLentAsync(NewPoolDeclaringTheTable(), ReservationName);
      _sessionsOfTheServiceOnceSetUp = await Instance.SessionsOfTheServiceConnectedToAsync(DatabaseName);
      await Instance.InsertARowIntoAsync(_lentFirst, Table);
      await WhileTheFirstPoolHoldsItAsync();
      await ReturnThePoolsAsync();
      _lentNext = await ConnectionStringOfTheDatabaseLentAsync(NewPoolDeclaringTheTable(), ReservationName);
      _sessionsOfTheServiceOnceEmptied = await Instance.SessionsOfTheServiceConnectedToAsync(DatabaseName);
   }

   IDbPool NewPoolDeclaringTheTable()
   {
      var pool = NewPool();
      pool.DeclareSchema(ReservationName, [TheSqlInstance.StatementCreating(Table)]);
      return pool;
   }

   protected bool TheNextPoolWasLentIt => Instance.DatabaseNamed(_lentNext) == DatabaseName;

   protected async Task<long> RowsLeftInTheTableAsync() => await Instance.RowsInAsync(_lentNext, Table);

   [PCT] public void the_next_pool_declaring_the_same_is_lent_it() => Instance.DatabaseNamed(_lentNext).Must().Be(DatabaseName);

   [PCT] public async Task the_service_emptied_it_before_lending_it_again() => (await RowsLeftInTheTableAsync()).Must().Be(0L);

   [PCT] public void on_SQL_Server_and_MySQL_no_session_of_the_service_is_left_connected_to_it()
   {
      Assert.SkipWhen(Instance.Layer == SqlLayer.PgSql, "A PostgreSQL session can't switch databases: the service keeps one of its own in the database.");
      new { OnceSetUp = _sessionsOfTheServiceOnceSetUp.Count, OnceEmptied = _sessionsOfTheServiceOnceEmptied.Count }.Must().Satisfy(it => it.OnceSetUp == 0 && it.OnceEmptied == 0);
   }

   [PCT] public void on_PostgreSQL_the_service_set_it_up_checked_it_and_emptied_it_on_one_session_of_its_own_which_stays_connected_to_it()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.PgSql, "SQL Server's and MySQL's sessions switch databases: the service works in a database on one that switches back out.");
      new { OnceSetUp = _sessionsOfTheServiceOnceSetUp.Select(it => it.Identity).ToList(), OnceEmptied = _sessionsOfTheServiceOnceEmptied.Select(it => it.Identity).ToList() }
        .Must().Satisfy(it => it.OnceSetUp.Count == 1 && it.OnceEmptied.SequenceEqual(it.OnceSetUp));
   }

   ///<summary>While the first pool holds the database, its borrower ends every session in it, the service's idle one among them, as Compze's<br/>
   /// specifications of a lost session do: Npgsql would hand the service's ended session out as it is, and the service's check of the<br/>
   /// database's tables would fail, and retire it.</summary>
   public class whose_borrower_ended_every_session_of_the_service_connected_to_it : A_database_lent_with_a_table_returned_and_lent_again
   {
      IReadOnlyList<SqlSession> _ended = [];
      bool _eachEndedWithinTenSeconds;

      protected override async Task WhileTheFirstPoolHoldsItAsync()
      {
         _ended = await Instance.SessionsOfTheServiceConnectedToAsync(DatabaseName);
         foreach(var session in _ended) await Instance.EndAsync(session);
         _eachEndedWithinTenSeconds = (await Task.WhenAll(_ended.Select(it => Instance.HasEndedWithinAsync(it, TimeSpan.FromSeconds(10))))).All(ended => ended);
      }

      [PCT] public void the_next_pool_declaring_the_same_is_lent_it_too() =>
         new { TheNextPoolWasLentIt, EachEndedWithinTenSeconds = _eachEndedWithinTenSeconds }.Must().Satisfy(it => it.TheNextPoolWasLentIt && it.EachEndedWithinTenSeconds);

      [PCT] public async Task the_service_emptied_it_before_lending_it_again_too() => (await RowsLeftInTheTableAsync()).Must().Be(0L);

      [PCT] public void on_PostgreSQL_the_service_checked_and_emptied_it_on_a_new_session_of_its_own()
      {
         Assert.SkipUnless(Instance.Layer == SqlLayer.PgSql, "SQL Server's and MySQL's sessions switch databases: the service keeps none in a database.");
         new { Ended = _ended.Select(it => it.Identity).ToList(), OnceEmptied = _sessionsOfTheServiceOnceEmptied.Select(it => it.Identity).ToList() }
           .Must().Satisfy(it => it.Ended.Count == 1 && it.OnceEmptied.Count == 1 && !it.Ended.Contains(it.OnceEmptied[0]));
      }
   }

   ///<summary>The service keeps an idle session in a database for a second: so that its idle sessions leave room for the test processes'<br/>
   /// sessions under the server's limit, the driver closes one once idle that long.</summary>
   public class with_the_service_keeping_an_idle_session_in_a_database_for_a_second : A_database_lent_with_a_table_returned_and_lent_again
   {
      IReadOnlyList<SqlSession> _leftConnected = [];

      protected override TimeSpan HowLongTheServiceKeepsAnIdleSessionInADatabase => TimeSpan.FromSeconds(1);

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _leftConnected = await Instance.SessionsOfTheServiceLeftConnectedToAsync(DatabaseName, patience: TimeSpan.FromSeconds(10));
      }

      [PCT] public void no_session_of_the_service_stays_connected_to_it_for_ten_seconds() => _leftConnected.Select(it => it.Identity).ToList().Must().BeEmpty();
   }
}
