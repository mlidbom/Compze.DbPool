using System.Diagnostics;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.ServersThatDontAnswer;

///<summary>The service connects to its SQL server, which neither lets it in nor refuses it, as a server too busy to answer. The connection<br/>
/// times out after a minute, longer than any pool waits for an answer of the service's.</summary>
public class A_service_started_while_its_server_doesnt_answer : DbPoolServiceSpecification
{
   AProxyInFrontOfASqlServer _server = null!;
   TimeSpan _startTook;

   protected override TheSqlInstance InstanceAsTheServiceReachesIt => field ??= Instance.ReachedAt(_server.Address, connectTimeout: TimeSpan.FromMinutes(1));

   protected override async Task InitializeAsyncInternal()
   {
      _server = AProxyInFrontOfASqlServer.ThatDoesntAnswer(Instance.WhereItListens);
      var starting = Stopwatch.StartNew();
      await base.InitializeAsyncInternal();
      _startTook = starting.Elapsed;
   }

   protected override async Task DisposeAsyncInternal()
   {
      _server.AnswersAgain();
      await base.DisposeAsyncInternal();
      await _server.DisposeAsync();
   }

   [PCT] public void has_started_long_before_the_connection_times_out() => _startTook.Must().BeLessThan(TimeSpan.FromSeconds(20));

   ///<summary>The status command and the web pages show what the snapshot holds.</summary>
   public class asked_for_a_snapshot : A_service_started_while_its_server_doesnt_answer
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

      [PCT] public void answers_at_once_that_it_waits_for_the_server_to_let_it_in()
      {
         _answerTook.Must().BeLessThan(TimeSpan.FromSeconds(1));
         _snapshot.WhyNotOwned.Must().Contain("for the server to let it in");
      }
   }

   public class asked_for_a_database : A_service_started_while_its_server_doesnt_answer
   {
      string _refusal = "";
      TimeSpan _refusalTook;

      protected override TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(2);

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var asking = Stopwatch.StartNew();
         _refusal = (await InvokingAsync(() => NewPool().GetDatabase("asked for while the server doesn't answer").OpenConnectionAsync()).Must().ThrowAsync<Exception>()).Which.Message;
         _refusalTook = asking.Elapsed;
      }

      [PCT] public void refuses_it_after_the_2_seconds_a_pool_waits_saying_that_it_waits_for_the_server_to_let_it_in()
      {
         _refusalTook.Must().BeLessThan(TimeSpan.FromSeconds(10));
         _refusal.Must().Contain("The DbPool service doesn't own").Contain("for the server to let it in");
      }
   }

   ///<summary>The pool asks for its commits to wait for the disk as the server's do, which the service hasn't read yet: so it can't yet know<br/>
   /// that this instance is the one to lend from.</summary>
   public class asked_by_a_pool_that_names_a_commit_durability : A_service_started_while_its_server_doesnt_answer
   {
      CommitDurability _asked, _lent;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         _asked = await Instance.CommitDurabilityAsTheServerIsAsync();
         var opening = NewPool(durability: _asked).GetDatabase("asked for while the server doesn't answer").OpenConnectionAsync();
         await Task.Delay(TimeSpan.FromSeconds(1));
         _server.AnswersAgain();
         await using var connection = await opening;
         _lent = await Instance.CommitDurabilityOfAsync(connection);
      }

      [PCT] public void lends_it_a_database_that_commits_so_once_the_server_answers() => _lent.Must().Be(_asked);
   }

   public class that_is_stopped : A_service_started_while_its_server_doesnt_answer
   {
      TimeSpan _stopTook;

      protected override async Task InitializeAsyncInternal()
      {
         await base.InitializeAsyncInternal();
         var stopping = Stopwatch.StartNew();
         await StopTheServiceAsync();
         _stopTook = stopping.Elapsed;
      }

      [PCT] public void has_stopped_long_before_the_connection_times_out() => _stopTook.Must().BeLessThan(TimeSpan.FromSeconds(20));

      ///<summary>A driver may go on opening the connection the service gave up: it is then let in here.</summary>
      [PCT] public async Task takes_no_lock_once_the_server_answers()
      {
         _server.AnswersAgain();
         await _server.HasNoConnectionAsync();
         (await Instance.SessionHoldingTheLockOfAsync(PoolName)).Must().BeNull();
      }
   }
}
