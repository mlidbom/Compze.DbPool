using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;

namespace Compze.DbPool.Service.InternalSpecifications.ServersThatDontAnswer;

///<summary>The service owns the instance, and has lent a database there, when the server lets no new connection in, as SQL Server does while<br/>
/// the processors are full: the service's logins time out, while its ownership connection, which holds the lock, goes on.</summary>
public class A_service_whose_server_lets_no_new_connection_in : DbPoolServiceSpecification
{
   AProxyInFrontOfASqlServer _server = null!;
   string _nameOfTheDatabaseLent = "";
   SqlInstanceSnapshot _afterwards = null!;

   protected override TheSqlInstance InstanceAsTheServiceReachesIt => field ??= Instance.ReachedAt(_server.Address, connectTimeout: TimeSpan.FromSeconds(2));

   protected override async Task InitializeAsyncInternal()
   {
      _server = AProxyInFrontOfASqlServer.ThatAnswers(Instance.WhereItListens);
      await base.InitializeAsyncInternal();
      _nameOfTheDatabaseLent = Instance.DatabaseNamed(await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "held while the server lets no new connection in"));
      _server.KeepsOnlyTheOwnershipConnection();
      await _server.TheServiceHasGivenUpAsync(connections: 2);
      _afterwards = await SnapshotOfTheInstanceAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      _server.AnswersAgain();
      await base.DisposeAsyncInternal();
      await _server.DisposeAsync();
   }

   [PCT] public void still_owns_the_instance_once_two_of_its_logins_have_timed_out() => _afterwards.WhyNotOwned.Must().BeNull();

   [PCT] public void still_lends_the_database_to_the_pool_that_holds_it() => _afterwards.Databases.Single(it => it.Reservation != null).Name.Must().Be(_nameOfTheDatabaseLent);
}
