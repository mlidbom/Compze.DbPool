using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Instances;

///<summary>The SQL instances a service owns, at most one of each <see cref="SqlEngine"/>, as its configuration names them: what answers each<br/>
/// request of a pool, at the instance of the engine the request names.</summary>
sealed class OwnedSqlInstances : IAsyncDisposable
{
   readonly IReadOnlyDictionary<SqlEngine, OwnedSqlInstance> _byEngine;

   internal OwnedSqlInstances(DbPoolServiceConfiguration configuration)
   {
      _byEngine = ServedSqlInstance.EachConfiguredIn(configuration).ToDictionary(it => it.Engine, it => new OwnedSqlInstance(it, configuration));
   }

   ///<summary>Completes once the service owns each instance, or has found it unreachable for now: see <see cref="OwnedSqlInstance.Started"/>.</summary>
   ///<exception cref="AnotherServiceOwnsTheInstanceException">Another service owns one of the instances.</exception>
   internal Task StartedAsync() => Task.WhenAll(_byEngine.Values.Select(it => it.Started));

   ///<summary>The answer to <paramref name="request"/>, which came over <paramref name="connection"/>, once the instance it names has served it,<br/>
   /// or refused it.</summary>
   internal async Task<AnswerOfTheDbPoolService> AnswerAsync(RequestOfAPool request, ConnectionOfARequest connection) => request switch
   {
      OpenPool open           => await OpenPoolAsync(open, connection).caf(),
      ReserveDatabase reserve => await ReserveAsync(reserve).caf(),
      ReturnPool @return      => await ReturnAsync(@return).caf(),
      JoinReservation join    => await JoinAsync(join).caf(),
      _                       => throw new ArgumentOutOfRangeException(nameof(request), request, "The DbPool service's protocol has four requests.")
   };

   Task<PoolOpened> OpenPoolAsync(OpenPool request, ConnectionOfARequest connection) =>
      _byEngine.TryGetValue(request.Engine, out var instance)
         ? instance.OpenPoolAsync(request, connection)
         : Task.FromResult(PoolOpened.Refused(NoInstanceOf(request.Engine)));

   Task<DatabaseReserved> ReserveAsync(ReserveDatabase request) =>
      _byEngine.TryGetValue(request.Engine, out var instance)
         ? instance.ReserveAsync(request.PoolId, request.ReservationName, Schema.Of(request.SchemaStatements), request.DatabasesItsProcessKeepsConnectionsTo.ToHashSet())
         : Task.FromResult(DatabaseReserved.Refused(NoInstanceOf(request.Engine)));

   Task<DatabaseReserved> JoinAsync(JoinReservation request) =>
      _byEngine.TryGetValue(request.Engine, out var instance)
         ? instance.JoinAsync(request.PoolId, request.SharingPoolId, request.ReservationName)
         : Task.FromResult(DatabaseReserved.Refused(NoInstanceOf(request.Engine)));

   Task<PoolReturned> ReturnAsync(ReturnPool request) =>
      _byEngine.TryGetValue(request.Engine, out var instance) ? instance.ReturnAsync(request.PoolId) : Task.FromResult(PoolReturned.Refused(NoInstanceOf(request.Engine)));

   ///<summary>A snapshot of each instance, in the order of <see cref="SqlEngine"/>, each taken between two pieces of its work: see<br/>
   /// <see cref="OwnedSqlInstance.SnapshotAsync"/>.</summary>
   internal async Task<IReadOnlyList<SqlInstanceSnapshot>> SnapshotAsync() =>
      await Task.WhenAll(_byEngine.OrderBy(it => it.Key).Select(it => it.Value.SnapshotAsync())).caf();

   static string NoInstanceOf(SqlEngine engine) => $"The DbPool service owns no {engine} instance: its configuration names none.";

   public async ValueTask DisposeAsync() => await Task.WhenAll(_byEngine.Values.Select(it => it.DisposeAsync().AsTask())).caf();
}
