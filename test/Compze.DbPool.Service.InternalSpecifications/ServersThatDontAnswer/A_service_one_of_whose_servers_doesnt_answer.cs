using System.Diagnostics;
using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;

namespace Compze.DbPool.Service.InternalSpecifications.ServersThatDontAnswer;

///<summary>The service owns the instances of two engines, and the server of the other than the specification's doesn't answer as the service<br/>
/// starts, on a connection that times out after a minute.</summary>
public class A_service_one_of_whose_servers_doesnt_answer : DbPoolServiceSpecification
{
   AProxyInFrontOfASqlServer _serverOfTheOtherEngine = null!;
   TimeSpan _databaseLentAfter;

   protected override TheSqlInstance AnotherInstanceAsTheServiceReachesIt => field ??= OfTheOtherEngine.ReachedAt(_serverOfTheOtherEngine.Address, connectTimeout: TimeSpan.FromMinutes(1));

   TheSqlInstance OfTheOtherEngine => TheSqlInstance.Of(Instance.Layer == SqlLayer.PgSql ? SqlLayer.MySql : SqlLayer.PgSql);

   protected override async Task InitializeAsyncInternal()
   {
      _serverOfTheOtherEngine = AProxyInFrontOfASqlServer.ThatDoesntAnswer(OfTheOtherEngine.WhereItListens);
      var starting = Stopwatch.StartNew();
      await base.InitializeAsyncInternal();
      await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "lent while the other engine's server doesn't answer");
      _databaseLentAfter = starting.Elapsed;
   }

   protected override async Task DisposeAsyncInternal()
   {
      _serverOfTheOtherEngine.AnswersAgain();
      await base.DisposeAsyncInternal();
      await _serverOfTheOtherEngine.DisposeAsync();
   }

   [PCT] public void lends_the_databases_of_its_other_server_long_before_the_connection_times_out() => _databaseLentAfter.Must().BeLessThan(TimeSpan.FromSeconds(20));
}
