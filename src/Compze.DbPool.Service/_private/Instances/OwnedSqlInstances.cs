using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.Threading;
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

   ///<summary><see cref="DbPoolServiceConfiguration.HowLongAPoolWaits"/>.</summary>
   readonly TimeSpan _patienceOfARequest;

   ///<summary>What a request waits on for the service to read how the commits of the instances wait for the disk.</summary>
   readonly IAwaitableMonitor _commitDurabilities = IAwaitableMonitor.New();

   readonly CancellationTokenSource _stopping = new();

   ///<summary>The token of <see cref="_stopping"/>, which a request that comes as the service stops may ask for once that is disposed.</summary>
   readonly CancellationToken _stopped;

   internal OwnedSqlInstances(DbPoolServiceConfiguration configuration)
   {
      _patienceOfARequest = configuration.HowLongAPoolWaits;
      _stopped = _stopping.Token;
      _instances = [..ServedSqlInstance.EachConfiguredIn(configuration).Select(it => new OwnedSqlInstance(it, configuration, _commitDurabilities))];
   }

   ///<summary>Completes once the service owns each instance, or has given up waiting for it for now: see <see cref="OwnedSqlInstance.Started"/>.</summary>
   ///<exception cref="AnotherServiceOwnsTheInstanceException">Another service owns one of the instances.</exception>
   internal Task StartedAsync() => Task.WhenAll(_instances.Select(it => it.Started));

   ///<summary>The answer to <paramref name="request"/>, which came over <paramref name="connection"/>, once the instance that answers it has<br/>
   /// served it, or refused it: or the service's refusal, when none of its instances can.</summary>
   internal async Task<AnswerOfTheDbPoolService> AnswerAsync(RequestOfAPool request, ConnectionOfARequest connection)
   {
      var deadline = DateTime.UtcNow + _patienceOfARequest;
      OwnedSqlInstance? answering;
      try
      {
         answering = await InstanceAnsweringAsync(request, deadline).caf();
      }
      catch(OperationCanceledException) when(_stopped.IsCancellationRequested)
      {
         return RefusalOf(request, "The DbPool service is stopping.");
      }

      if(answering is not {} instance) return RefusalOf(request, WhyNoInstanceAnswers(request));
      return request switch
      {
         OpenPool open           => await instance.OpenPoolAsync(open, connection, deadline).caf(),
         ReserveDatabase reserve => await instance.ReserveAsync(reserve.PoolId, reserve.Durability, reserve.ReservationName, Schema.Of(reserve.SchemaStatements),
                                                                reserve.DatabasesItsProcessKeepsConnectionsTo.ToHashSet(), deadline).caf(),
         ReturnPool @return      => await instance.ReturnAsync(@return.PoolId, deadline).caf(),
         JoinReservation join    => await instance.JoinAsync(join.PoolId, join.SharingPoolId, join.ReservationName, deadline).caf(),
         _                       => throw new ArgumentOutOfRangeException(nameof(request), request, "The DbPool service's protocol has four requests.")
      };
   }

   ///<summary>The instance that answers <paramref name="request"/>, of the engine it names: the one its pool is open on, and otherwise the first<br/>
   /// whose commits can be as the pool asks. For a pool that asks for <see cref="CommitDurability.Fastest"/>, the first that lends it<br/>
   /// <see cref="CommitDurability.Delayed"/>, else the first configured. Null when there is none.</summary>
   ///<remarks>The service knows how an instance's commits wait only once it has owned it. While it hasn't owned each instance, a request that none<br/>
   /// of the others can answer waits, until its <paramref name="deadline"/>: then the first that the service hasn't owned refuses it, and says<br/>
   /// why it isn't. One that asks for <see cref="CommitDurability.Fastest"/> doesn't wait: any instance will do. The pool may then have opened<br/>
   /// on another instance than one that asks a moment later would, so the requests of an open pool go to the instance it is open on.</remarks>
   async Task<OwnedSqlInstance?> InstanceAnsweringAsync(RequestOfAPool request, DateTime deadline)
   {
      var ofTheEngine = InstancesOf(request.Engine).ToList();
      foreach(var instance in ofTheEngine)
         if(await instance.KnowsAsync(request.PoolId).caf())
            return instance;

      //bug: A pool that joins a shared reservation may open on another instance than the pool that shares it, and its JoinReservation is then
      //   refused. It takes two pools that ask for CommitDurability.Fastest, two MySQL servers, the one that commits Delayed configured second,
      //   and the service first owning that one between the openings of the two pools. The service can't route the pool that joins to the
      //   other's instance, as OpenPool doesn't say that it will join. To fix it, OpenPool would name the pool whose reservation it will join,
      //   a change of the protocol, and the pool would open on the instance that knows that one.
      if(request.Durability == CommitDurability.Fastest) return ofTheEngine.FirstOrDefault(it => it.LendsTheFastestDelayed) ?? ofTheEngine.FirstOrDefault();

      await _commitDurabilities.TryAwaitAsync(() => FirstHonoringIt() is not null || FirstNeverOwned() is null, _stopped, TimeLeft()).caf();
      return FirstHonoringIt() ?? FirstNeverOwned();

      OwnedSqlInstance? FirstHonoringIt() => ofTheEngine.Find(it => it.Honors(request.Durability));
      OwnedSqlInstance? FirstNeverOwned() => ofTheEngine.Find(it => it.ServerCommitDurability is null);
      WaitTimeout TimeLeft() => new(TimeSpan.FromTicks(Math.Max(0, (deadline - DateTime.UtcNow).Ticks)));
   }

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

   public async ValueTask DisposeAsync()
   {
      await _stopping.CancelAsync().caf();
      await Task.WhenAll(_instances.Select(it => it.DisposeAsync().AsTask())).caf();
      _stopping.Dispose();
   }
}
