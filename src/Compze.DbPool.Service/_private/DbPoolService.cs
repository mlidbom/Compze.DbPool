using System.Net;
using System.Reflection;
using Compze.DbPool.Service._private.Instances;
using Compze.DbPool.Service._private.Listening;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private;

///<summary>The DbPool service, running: it owns the SQL instances its <see cref="DbPoolServiceConfiguration"/> names, one of each engine, and<br/>
/// lends their databases to the DbPools of every machine that can reach it, at its <see cref="Address"/>, the one address a pool is<br/>
/// configured with.</summary>
///<remarks>It owns an instance by holding a lock there, on a connection of its own, so that no two services lend the same databases, on<br/>
/// whatever addresses they reach the instance. It keeps the reservations in memory: a service that starts resets each database of its pool<br/>
/// that it finds, and lends it again once empty, even one that a test still holds.</remarks>
sealed class DbPoolService : IAsyncDisposable
{
   readonly DbPoolServiceConfiguration _configuration;
   readonly OwnedSqlInstances _instances;
   readonly DbPoolServiceListener _listener;
   readonly DateTime _runningSince = DateTime.UtcNow;

   DbPoolService(DbPoolServiceConfiguration configuration, OwnedSqlInstances instances)
   {
      _configuration = configuration;
      _instances = instances;
      _listener = new DbPoolServiceListener(configuration.WhereItListens, AnswerAsync);
   }

   ///<summary>Starts the service as <paramref name="configuration"/> says: first its ownership of each SQL instance, then its listener. An<br/>
   /// instance it can't reach yet, as when its server hasn't started, it goes on trying to own in the background.</summary>
   ///<exception cref="AnotherServiceOwnsTheInstanceException">Another service owns one of the instances: a SQL instance has one service.</exception>
   internal static async Task<DbPoolService> StartAsync(DbPoolServiceConfiguration configuration)
   {
#pragma warning disable CA2000 // Disposed below when the start fails, and by the service it is handed to otherwise.
      var instances = new OwnedSqlInstances(configuration.AssertValid());
#pragma warning restore CA2000
      try
      {
         await instances.StartedAsync().caf();
         return new DbPoolService(configuration, instances);
      }
      catch
      {
         await instances.DisposeAsync().caf();
         throw;
      }
   }

   ///<summary>The address the pools reach the service at, which a test project's build property <c>CompzeDbPoolService</c> points them at: the<br/>
   /// configured <see cref="DbPoolServiceConfiguration.ListenOn"/>, and the port it listens at, the configured one, or the one the operating<br/>
   /// system picked for port 0.</summary>
   internal IPEndPoint Address => new(_configuration.ListenOn, _listener.Port);

   ///<summary>Completes when the service has stopped taking requests: when it is disposed, or on a failure of its listener, which it then holds.</summary>
   internal Task Stopped => _listener.Stopped;

   ///<summary>The version of the service's package, such as <c>0.27.0-alpha+a1b2c3d</c>: its assembly's informational version, which the build<br/>
   /// gives the package's version, and the commit it was built from.</summary>
   static string Version => typeof(DbPoolService).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                         ?? throw new InvalidOperationException("The DbPool service's assembly has no informational version.");

   ///<summary>What the service is doing now: see <see cref="DbPoolServiceSnapshot"/>. Each instance is taken between two pieces of its work,<br/>
   /// so that what the snapshot shows of it is consistent, and the lending goes on meanwhile.</summary>
   internal async Task<DbPoolServiceSnapshot> SnapshotAsync()
   {
      var instances = await _instances.SnapshotAsync().caf();
      return new DbPoolServiceSnapshot
      {
         TakenAt = DateTime.UtcNow,
         Version = Version,
         MachineName = Environment.MachineName,
         RunningSince = _runningSince,
         Address = Address.ToString(),
         Configuration = _configuration.Snapshot(),
         Instances = instances
      };
   }

   ///<summary>The answer to <paramref name="request"/>, which came over <paramref name="connection"/>: a pool's answered by the instance it names.</summary>
   async Task<AnswerOfTheDbPoolService> AnswerAsync(DbPoolServiceRequest request, ConnectionOfARequest connection) => request switch
   {
      RequestOfAPool ofAPool => await _instances.AnswerAsync(ofAPool, connection).caf(),
      TakeSnapshot           => SnapshotTaken.Of(await SnapshotAsync().caf()),
      _                      => throw new ArgumentOutOfRangeException(nameof(request), request, "The DbPool service's protocol has the requests of a pool and TakeSnapshot.")
   };

   ///<summary>Stops the service: it takes no more requests, refuses those still waiting, answers those it was answering, and gives up its<br/>
   /// ownership of each instance, whose lock it releases. The databases stay on the instances, for the next service to own them to reset<br/>
   /// and lend.</summary>
   public async ValueTask DisposeAsync()
   {
      await _listener.StopAcceptingAsync().caf();
      await _instances.DisposeAsync().caf();
      await _listener.DisposeAsync().caf();
   }
}
