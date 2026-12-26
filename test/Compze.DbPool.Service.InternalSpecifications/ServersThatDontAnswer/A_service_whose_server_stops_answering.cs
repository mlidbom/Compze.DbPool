using System.Diagnostics;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.ServersThatDontAnswer;

///<summary>The service owns the instance, and has lent a database there, when the server stops answering it, on the connections it has as on<br/>
/// new ones: each second, the service asks the server whether it still holds its lock, and now gets no answer.</summary>
public class A_service_whose_server_stops_answering : DbPoolServiceSpecification
{
   AProxyInFrontOfASqlServer _server = null!;
   string _nameOfTheDatabaseLent = "";

   protected override TheSqlInstance InstanceAsTheServiceReachesIt => field ??= Instance.ReachedAt(_server.Address, connectTimeout: TimeSpan.FromMinutes(1));

   protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(10);

   protected override async Task InitializeAsyncInternal()
   {
      _server = AProxyInFrontOfASqlServer.ThatAnswers(Instance.WhereItListens);
      await base.InitializeAsyncInternal();
      _nameOfTheDatabaseLent = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "held as the server stops answering"));
      _server.StopsAnswering();
      await Task.Delay(TimeSpan.FromSeconds(3)); //The service asks the server each second.
   }

   protected override async Task DisposeAsyncInternal()
   {
      _server.AnswersAgain();
      await base.DisposeAsyncInternal();
      await _server.DisposeAsync();
   }

   public class asked_for_a_snapshot : A_service_whose_server_stops_answering
   {
      SqlInstanceSnapshot _snapshot = null!;
      TimeSpan _answerTook;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var asking = Stopwatch.StartNew();
         _snapshot = await SnapshotOfTheInstanceAsync();
         _answerTook = asking.Elapsed;
      }

      [PCT] public void answers_at_once_that_the_database_is_lent()
      {
         _answerTook.Must().BeLessThan(TimeSpan.FromSeconds(1));
         _snapshot.Databases.Single(it => it.Reservation != null).Name.Must().Be(_nameOfTheDatabaseLent);
      }
   }

   ///<summary>No database is ready, so the service has to create one for the pool.</summary>
   public class asked_for_another_database : A_service_whose_server_stops_answering
   {
      string _refusal = "";
      TimeSpan _refusalTook;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var asking = Stopwatch.StartNew();
         _refusal = (await InvokingAsync(() => NewPool().GetDatabase("asked for while the server doesn't answer").OpenConnectionAsync()).Must().ThrowAsync<Exception>()).Which.Message;
         _refusalTook = asking.Elapsed;
      }

      [PCT] public void refuses_it_after_the_10_seconds_a_pool_waits_saying_that_one_was_being_created()
      {
         _refusalTook.Must().BeLessThan(TimeSpan.FromSeconds(15));
         _refusal.Must().Contain("was ready within 10 seconds").Contain("1 being created or set up");
      }
   }

   public class that_is_stopped : A_service_whose_server_stops_answering
   {
      TimeSpan _stopTook;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var stopping = Stopwatch.StartNew();
         await StopTheServiceAsync();
         _stopTook = stopping.Elapsed;
      }

      ///<summary>Starts the service again, for the pool that holds the database to return it to.</summary>
      protected override async Task DisposeAsyncInternal()
      {
         _server.AnswersAgain();
         await StartTheServiceAsync();
         await base.DisposeAsyncInternal();
      }

      [PCT] public void has_stopped_long_before_its_statements_and_connections_time_out() => _stopTook.Must().BeLessThan(TimeSpan.FromSeconds(20));
   }

   public class and_answers_again : A_service_whose_server_stops_answering
   {
      SqlInstanceSnapshot _afterwards = null!;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _server.AnswersAgain();
         await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved once the server answers again");
         _afterwards = await SnapshotOfTheInstanceAsync();
      }

      [PCT] public void still_lends_the_database_to_the_pool_that_held_it_and_lends_others() =>
         _afterwards.Databases.Where(it => it.Reservation != null).Select(it => it.Name).ToList().Must().Contain(_nameOfTheDatabaseLent).HaveCount(2);
   }
}
