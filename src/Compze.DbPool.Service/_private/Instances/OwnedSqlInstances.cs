using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Instances;

///<summary>The SQL instances a service owns, as its configuration names them: what answers each request of a pool, at the instance of the<br/>
/// engine the request names whose commits can be as the request's pool asks. One PostgreSQL and one SQL Server instance at most, which set<br/>
/// the durability for each database or session. A MySQL server sets it for every database on it, so a service may own several MySQL<br/>
/// instances, set up differently: the first that commits <see cref="CommitDurability.Delayed"/> answers the pools that ask for<br/>
/// <see cref="CommitDurability.Fastest"/>, and the first configured when none does.</summary>
sealed class OwnedSqlInstances : IAsyncDisposable
{
   ///<summary>The instances in the order of <see cref="SqlEngine"/>, and of the configuration within an engine.</summary>
   readonly IReadOnlyList<OwnedSqlInstance> _instances;

   internal OwnedSqlInstances(DbPoolServiceConfiguration configuration) =>
      _instances = [..ServedSqlInstance.EachConfiguredIn(configuration).Select(it => new OwnedSqlInstance(it, configuration))];

   ///<summary>Completes once the service owns each instance, or has found it unreachable for now: see <see cref="OwnedSqlInstance.Started"/>.</summary>
   ///<exception cref="AnotherServiceOwnsTheInstanceException">Another service owns one of the instances.</exception>
   internal Task StartedAsync() => Task.WhenAll(_instances.Select(it => it.Started));

   ///<summary>The answer to <paramref name="request"/>, which came over <paramref name="connection"/>, once the instance that answers it has<br/>
   /// served it, or refused it: or the service's refusal, when none of its instances can.</summary>
   internal async Task<AnswerOfTheDbPoolService> AnswerAsync(RequestOfAPool request, ConnectionOfARequest connection)
   {
      if(InstanceAnswering(request) is not {} instance) return RefusalOf(request, WhyNoInstanceAnswers(request));
      return request switch
      {
         OpenPool open           => await instance.OpenPoolAsync(open, connection).caf(),
         ReserveDatabase reserve => await instance.ReserveAsync(reserve.PoolId, reserve.Durability, reserve.ReservationName, Schema.Of(reserve.SchemaStatements),
                                                                reserve.DatabasesItsProcessKeepsConnectionsTo.ToHashSet()).caf(),
         ReturnPool @return      => await instance.ReturnAsync(@return.PoolId).caf(),
         JoinReservation join    => await instance.JoinAsync(join.PoolId, join.SharingPoolId, join.ReservationName).caf(),
         _                       => throw new ArgumentOutOfRangeException(nameof(request), request, "The DbPool service's protocol has four requests.")
      };
   }

   ///<summary>The instance that answers <paramref name="request"/>: of the engine it names, the first whose commits can be as the pool asks.<br/>
   /// For a pool that asks for <see cref="CommitDurability.Fastest"/>, the first that lends it <see cref="CommitDurability.Delayed"/>, else the<br/>
   /// first configured. Null when there is none.</summary>
   OwnedSqlInstance? InstanceAnswering(RequestOfAPool request) => request.Durability == CommitDurability.Fastest
                                                                     ? InstancesOf(request.Engine).FirstOrDefault(it => it.LendsTheFastestDelayed) ?? InstancesOf(request.Engine).FirstOrDefault()
                                                                     : InstancesOf(request.Engine).FirstOrDefault(it => it.Honors(request.Durability));

   IEnumerable<OwnedSqlInstance> InstancesOf(SqlEngine engine) => _instances.Where(it => it.Engine == engine);

   ///<summary>Why no instance answers <paramref name="request"/>: the configuration names none of its engine, or none commits as its pool asks.</summary>
   string WhyNoInstanceAnswers(RequestOfAPool request)
   {
      var ofTheEngine = InstancesOf(request.Engine).ToList();
      if(ofTheEngine.Count == 0) return $"The DbPool service owns no {request.Engine} instance: its configuration names none.";
      return $"The DbPool service on {Environment.MachineName} owns no {request.Engine} instance whose commits can be {request.Durability}, as the pool asks: " +
             $"{string.Join("; ", ofTheEngine.Select(it => it.DescribedWithItsCommitDurability()))}.{HowToHaveTheOther(request.Engine)}";
   }

   ///<summary>How a service of <paramref name="engine"/> comes to lend databases committing as a pool asks, where its server decides for every<br/>
   /// database.</summary>
   static string HowToHaveTheOther(SqlEngine engine) => engine == SqlEngine.MySql
      ? " A MySQL server sets how its commits wait for the disk for every database on it: a second MySQL server, set up the other way, and named in the service's configuration beside the first, lends the pools that ask for the other. Compze.DbPool.Service's README tells how."
      : "";

   static AnswerOfTheDbPoolService RefusalOf(RequestOfAPool request, string why) => request switch
   {
      OpenPool                            => PoolOpened.Refused(why),
      ReserveDatabase or JoinReservation  => DatabaseReserved.Refused(why),
      ReturnPool                          => PoolReturned.Refused(why),
      _                                   => throw new ArgumentOutOfRangeException(nameof(request), request, "The DbPool service's protocol has four requests.")
   };

   ///<summary>A snapshot of each instance, in the order of <see cref="SqlEngine"/>, and of the configuration within an engine, each taken between<br/>
   /// two pieces of its work: see <see cref="OwnedSqlInstance.SnapshotAsync"/>.</summary>
   internal async Task<IReadOnlyList<SqlInstanceSnapshot>> SnapshotAsync() => await Task.WhenAll(_instances.Select(it => it.SnapshotAsync())).caf();

   public async ValueTask DisposeAsync() => await Task.WhenAll(_instances.Select(it => it.DisposeAsync().AsTask())).caf();
}
