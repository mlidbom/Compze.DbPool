using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.ServersThatDontAnswer;

///<summary>The service owns two MySQL servers. The commits of the first wait for the disk, and the second, whose commits don't, answers only<br/>
/// after a pool that asks for <see cref="CommitDurability.Fastest"/> has opened on the first. From then on, the service lends the pools that<br/>
/// open databases of the second.</summary>
public class A_service_whose_MySQL_server_that_commits_fastest_doesnt_answer_at_first : DbPoolServiceSpecification
{
   AProxyInFrontOfASqlServer _second = null!;
   CommitDurability _lentAtFirst, _lentToThePoolThatAskedForDelayed, _lentToTheSamePoolAfterwards, _lentToAPoolOpenedAfterwards;

   protected override bool OwnsTheSecondMySqlServer => true;

   protected override TheSqlInstance AnotherInstanceAsTheServiceReachesIt => field ??= SecondMySqlServer!.ReachedAt(_second.Address, connectTimeout: TimeSpan.FromMinutes(1));

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.MySql, "Only of MySQL does a service own two servers.");
      Assert.SkipUnless(await SecondMySqlServer!.CommitDurabilityAsTheServerIsAsync() == CommitDurability.Delayed, "The commits of the second MySQL server wait for the disk.");
      _second = AProxyInFrontOfASqlServer.ThatDoesntAnswer(SecondMySqlServer.WhereItListens);
      await base.InitializeAsyncInternal();

      var pool = NewPool();
      _lentAtFirst = await CommitDurabilityOfTheDatabaseLentAsync(pool, "reserved while the second server doesn't answer");
      var askingForDelayed = CommitDurabilityOfTheDatabaseLentAsync(NewPool(durability: CommitDurability.Delayed), "waits for the second server");
      _second.AnswersAgain();
      _lentToThePoolThatAskedForDelayed = await askingForDelayed;
      _lentToTheSamePoolAfterwards = await CommitDurabilityOfTheDatabaseLentAsync(pool, "reserved once the service owns the second server");
      _lentToAPoolOpenedAfterwards = await CommitDurabilityOfTheDatabaseLentAsync(NewPool(), "the first reservation of a pool opened then");
   }

   protected override async Task DisposeAsyncInternal()
   {
      await base.DisposeAsyncInternal();
      if(_second is {} second) await second.DisposeAsync();
   }

   async Task<CommitDurability> CommitDurabilityOfTheDatabaseLentAsync(IDbPool pool, string reservationName)
   {
      await using var connection = await pool.GetDatabase(reservationName).OpenConnectionAsync();
      return await Instance.CommitDurabilityOfAsync(connection);
   }

   [PCT] public void lends_the_pool_databases_of_the_first_server_also_once_the_second_answers()
   {
      _lentAtFirst.Must().Be(CommitDurability.Full);
      _lentToTheSamePoolAfterwards.Must().Be(CommitDurability.Full);
   }

   [PCT] public void lends_a_pool_that_asked_for_Delayed_a_database_of_the_second_once_it_answers() => _lentToThePoolThatAskedForDelayed.Must().Be(CommitDurability.Delayed);

   [PCT] public void lends_a_pool_opened_once_the_second_answers_a_database_of_it() => _lentToAPoolOpenedAfterwards.Must().Be(CommitDurability.Delayed);
}
