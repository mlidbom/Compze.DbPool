using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Service.InternalSpecifications.Durability;

///<summary>A pool asks for its databases to commit otherwise than the one MySQL server its service owns is set up: a MySQL server sets it for<br/>
/// every database on it, so the service refuses the pool, naming itself and the server it lacks, rather than lend it a database that commits<br/>
/// otherwise than it asked. A setup error, to fix by giving the service a second MySQL server.</summary>
public class A_pool_asking_for_a_commit_durability_no_MySQL_server_of_its_service_has : DbPoolServiceSpecification
{
   string _refusal = "";

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.MySql, "SQL Server and PostgreSQL commit as each pool asks: only a MySQL server sets it for every database.");
      await base.InitializeAsyncInternal();
      var otherwise = await Instance.CommitDurabilityAsTheServerIsAsync() == CommitDurability.Full ? CommitDurability.Delayed : CommitDurability.Full;
      _refusal = (await InvokingAsync(() => NewPool(durability: otherwise).GetDatabase("asking otherwise").OpenConnectionAsync()).Must().ThrowAsync<Exception>()).Which.Message;
   }

   [PCT] public void the_reservation_is_refused_naming_the_service() => _refusal.Must().Contain($"The DbPool service on {Environment.MachineName} owns no MySql instance whose commits can be");

   [PCT] public void the_refusal_names_the_MySQL_server_it_owns_and_how_its_commits_wait() =>
      _refusal.Must().Contain($"MySQL at {new MySqlConnector.MySqlConnectionStringBuilder(Instance.MasterConnectionString).Server}").Contain("innodb_flush_log_at_trx_commit");

   [PCT] public void the_refusal_says_that_a_second_MySQL_server_set_up_the_other_way_would_lend_it() => _refusal.Must().Contain("a second MySQL server, set up the other way");
}
