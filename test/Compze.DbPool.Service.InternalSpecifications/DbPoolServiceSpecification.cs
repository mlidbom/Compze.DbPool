using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.Tests.Infrastructure;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.Threading.ResourceAccess;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>A specification of the DbPool service, which runs a service of its own on the SQL instance of the engine it runs on, under a pool<br/>
/// name of its own: so that it touches no database of another service, nor of another run of the specifications. While it runs, the pools<br/>
/// of this process reserve from it, and when it ends, it drops everything the service left on the instance.</summary>
///<remarks>The first specification of a run that owns an instance says which, in the run's output (<see cref="TheSqlInstance.Description"/>):<br/>
/// the environment's master connection strings may name another machine's servers.<br/>
/// A run killed before a specification ended leaves that specification's pool on the instance: the first specification of each<br/>
/// engine in a run drops the pools of the specifications that no service owns (<see cref="TheSqlInstance.DropThePoolsOfKilledRunsAsync"/>).<br/>
/// The specifications of a run go one at a time, so none of this run's is between two services of its own meanwhile.</remarks>
public abstract class DbPoolServiceSpecification : UniversalTestBase
{
   ///<summary>The master connection strings of the instances this run's specifications have owned.</summary>
   static readonly IThreadShared<HashSet<string>> InstancesOwnedInThisRun = IThreadShared.New(new HashSet<string>());

   readonly List<IDbPool> _pools = [];
   readonly List<PoolOfAnOlderClient> _poolsOfOlderClients = [];
   readonly List<PoolReportingItsProcessAs> _poolsReportingTheirProcesses = [];
   readonly List<DbPoolService> _otherServices = [];
   DbPoolService? _service;
   int _port;

   protected TheSqlInstance Instance { get; } = TheSqlInstance.OfTheEngineTheSpecificationRunsOn();

   ///<summary>The <see cref="Instance"/> as the specification's service reaches it: directly, unless the specification puts a proxy between.</summary>
   protected virtual TheSqlInstance InstanceAsTheServiceReachesIt => Instance;

   ///<summary>On MySQL, whether the specification's service owns <see cref="TheSqlInstance.TheSecondMySqlServer"/> too, after the first: not<br/>
   /// unless the specification needs it, for a pool that asks for the commit durability the first lacks.</summary>
   protected virtual bool OwnsTheSecondMySqlServer => false;

   ///<summary>The second MySQL server, when the specification's service owns it: see <see cref="OwnsTheSecondMySqlServer"/>. Else null.</summary>
   protected TheSqlInstance? SecondMySqlServer => field ??= OwnsTheSecondMySqlServer && Instance.Layer == SqlLayer.MySql ? TheSqlInstance.TheSecondMySqlServer() : null;

   ///<summary>An instance the specification's service owns besides, as it reaches it: the <see cref="SecondMySqlServer"/>, if any, directly, unless<br/>
   /// the specification puts a proxy between, or names an instance of another engine.</summary>
   protected virtual TheSqlInstance? AnotherInstanceAsTheServiceReachesIt => SecondMySqlServer;

   ///<summary>A pool name of the specification's own, short enough that PostgreSQL keeps the whole name of the service's ownership connection,<br/>
   /// which it cuts at 63 characters: the lock's name, the machine's and the process id.</summary>
   protected string PoolName { get; } = $"spec_{Guid.NewGuid():N}"[..13];

   protected virtual int MaximumNumberOfDatabases => 100;

   protected virtual TimeSpan HowLongAPoolWaits => TimeSpan.FromSeconds(30);

   ///<summary>The port of the specification's service's web page: none unless the specification needs one, 0 for one the operating system picks.</summary>
   protected virtual int? WebPagePort => null;

   ///<summary>Whether a pool whose process runs on Windows on this machine connects to SQL Server as its Windows account: not unless the<br/>
   /// specification needs it, as no service does unless its configuration says so.</summary>
   protected virtual bool MicrosoftSqlWindowsAuthenticationOnThisMachine => false;

   ///<summary>The folder in which the service creates the files of its SQL Server databases: the instance's default folder unless the<br/>
   /// specification needs another, as no service does unless its configuration says so.</summary>
   protected virtual string? MicrosoftSqlDatabaseFolder => null;

   ///<summary>How long a reservation waits for a database its process keeps connections to: the default every service a consumer starts has,<br/>
   /// unless the specification needs another.</summary>
   protected virtual TimeSpan HowLongAReservationWaitsForADatabaseItsProcessKeeps => DbPoolServiceBuiltInSettings.Default.HowLongAReservationWaitsForADatabaseItsProcessKeeps;

   ///<summary>How long the service keeps an idle session of its own in a PostgreSQL database: the default every service a consumer starts has,<br/>
   /// unless the specification needs another.</summary>
   protected virtual TimeSpan HowLongTheServiceKeepsAnIdleSessionInADatabase => DbPoolServiceBuiltInSettings.Default.HowLongTheServiceKeepsAnIdleSessionInADatabase;

   ///<summary>The specification's service's settings that no configuration file holds: its pool name, its wait for a database a process keeps,<br/>
   /// and how long it keeps an idle session in a database.</summary>
   DbPoolServiceBuiltInSettings BuiltInSettings => new(PoolName, HowLongAReservationWaitsForADatabaseItsProcessKeeps, HowLongTheServiceKeepsAnIdleSessionInADatabase);

   protected override async Task InitializeAsyncInternal()
   {
      foreach(var instance in InstancesOfTheService)
         if(InstancesOwnedInThisRun.Locked(it => it.Add(instance.MasterConnectionString))) await FirstOwnedInThisRunAsync(instance);
      await StartTheServiceAsync();
   }

   ///<summary>Says which instance the run's specifications own, in the run's output, as an xUnit diagnostic message, and drops the pools of<br/>
   /// killed runs from it.</summary>
   static async Task FirstOwnedInThisRunAsync(TheSqlInstance instance)
   {
      TestContext.Current.SendDiagnosticMessage($"The specifications' services own {instance.Description}.");
      await instance.DropThePoolsOfKilledRunsAsync();
   }

   ///<summary>Starts the specification's service, at the port it had before when it is restarted, and points the pools of this process at it.</summary>
   protected async Task StartTheServiceAsync()
   {
      _service = await DbPoolService.StartAsync(ConfigurationOfTheService());
      _port = _service.Address.Port;
      PointThePoolsAt(_service.Address);
   }

   ///<summary>The configuration the specification's service starts with, at the port it had before, if any.</summary>
   private protected DbPoolServiceConfiguration ConfigurationOfTheService() =>
      InstanceAsTheServiceReachesIt.ConfigurationOwningThis(BuiltInSettings, _port, MaximumNumberOfDatabases, HowLongAPoolWaits, WebPagePort,
                                                                MicrosoftSqlWindowsAuthenticationOnThisMachine, MicrosoftSqlDatabaseFolder, AnotherInstanceAsTheServiceReachesIt);

   protected async Task RestartTheServiceAsync()
   {
      await StopTheServiceAsync();
      await StartTheServiceAsync();
   }

   ///<summary>Stops the specification's service: nothing listens at its address until <see cref="StartTheServiceAsync"/> starts it again.</summary>
   protected async Task StopTheServiceAsync()
   {
      await TheService.DisposeAsync();
      _service = null;
   }

   ///<summary>Where the specification's service listens.</summary>
   protected IPEndPoint ServiceAddress => TheService.Address;

   ///<summary>Where a browser opens the specification's service's web page: see <see cref="WebPagePort"/>.</summary>
   protected Uri WebPage => TheService.WebPage ?? throw new InvalidOperationException($"The specification's service has no web page: its {nameof(WebPagePort)} is null.");

   DbPoolService TheService => _service ?? throw new InvalidOperationException("The specification's service isn't running.");

   ///<summary>The specification's <see cref="Instance"/> as its service has it now.</summary>
   private protected async Task<SqlInstanceSnapshot> SnapshotOfTheInstanceAsync() =>
      (await TheService.SnapshotAsync()).Instances.Single(it => it.Server == InstanceAsTheServiceReachesIt.Served().Description);

   ///<summary>Returns the first snapshot of the <see cref="Instance"/> that satisfies <paramref name="condition"/>, which something under way in<br/>
   /// the service brings about: throws when none has within a minute.</summary>
   private protected async Task<SqlInstanceSnapshot> SnapshotOnceTheInstanceAsync(Func<SqlInstanceSnapshot, bool> condition, [CallerArgumentExpression(nameof(condition))] string whatItWaitsFor = "")
   {
      var patience = TimeSpan.FromMinutes(1);
      var waiting = Stopwatch.StartNew();
      while(true)
      {
         var snapshot = await SnapshotOfTheInstanceAsync();
         if(condition(snapshot)) return snapshot;
         if(waiting.Elapsed > patience) throw new TimeoutException($"The service's instance didn't come to satisfy {whatItWaitsFor} within {patience.TotalSeconds} seconds: {snapshot.RequestsWaiting} requests wait, and its databases are {string.Join(", ", snapshot.Databases.Select(it => $"{it.Name} {it.State}"))}.");
         await Task.Delay(TimeSpan.FromMilliseconds(20));
      }
   }

   ///<summary>Starts a service that owns no SQL instance, and returns where it listens.</summary>
   protected async Task<IPEndPoint> StartAServiceOwningNoInstanceAsync()
   {
      var service = await DbPoolService.StartAsync(new DbPoolServiceConfiguration { ListenOn = IPAddress.Loopback, Port = 0, PoolName = PoolName });
      _otherServices.Add(service);
      return service.Address;
   }

   ///<summary>Starts another service with the same pool name on the same instance.</summary>
   protected async Task StartAnotherServiceOfThePoolAsync() =>
      _otherServices.Add(await DbPoolService.StartAsync(Instance.ConfigurationOwningThis(BuiltInSettings, port: 0, MaximumNumberOfDatabases, HowLongAPoolWaits)));

   ///<summary>Points the pools of this process at the service at <paramref name="serviceAddress"/>.</summary>
   protected static void PointThePoolsAt(IPEndPoint serviceAddress) => TheProjectsDbPoolServiceSetting.PointThePoolsAt(serviceAddress.ToString());

   ///<summary>A pool whose reservations last <paramref name="reservationLength"/>, two minutes when not given, whose databases commit with<br/>
   /// <paramref name="durability"/>, and which reserves where <see cref="PointThePoolsAt"/> pointed the pools.</summary>
   protected IDbPool NewPool(TimeSpan? reservationLength = null, CommitDurability durability = CommitDurability.Fastest)
   {
      var pool = Instance.NewPool(reservationLength ?? TimeSpan.FromMinutes(2), durability);
      _pools.Add(pool);
      return pool;
   }

   ///<summary>A pool of an older client, which hands out connection strings, and says nothing of its users' sessions: see<br/>
   /// <see cref="PoolOfAnOlderClient"/>. It reserves where <see cref="PointThePoolsAt"/> pointed the pools.</summary>
   internal PoolOfAnOlderClient NewPoolOfAnOlderClient()
   {
      var pool = new PoolOfAnOlderClient(Instance.Served().Engine, TimeSpan.FromMinutes(2));
      _poolsOfOlderClients.Add(pool);
      return pool;
   }

   ///<summary>A pool whose client tells the service that <paramref name="process"/> opens it: see <see cref="PoolReportingItsProcessAs"/>. It<br/>
   /// reserves where <see cref="PointThePoolsAt"/> pointed the pools.</summary>
   internal PoolReportingItsProcessAs NewPoolReportingItsProcessAs(ClientProcess process)
   {
      var pool = new PoolReportingItsProcessAs(Instance.Served().Engine, process);
      _poolsReportingTheirProcesses.Add(pool);
      return pool;
   }

   ///<summary>The connection string of the database the service lent <paramref name="pool"/> for <paramref name="reservationName"/>, which the<br/>
   /// pool reserves as its first connection to it opens, as this one does, and closes: with the instance's master login, for the specification<br/>
   /// to use the database as a client of its own does, outside the pool, which the pool doesn't close nor reset as it returns the database.</summary>
   protected Task<string> ConnectionStringOfTheDatabaseLentAsync(IDbPool pool, string reservationName, CancellationToken cancellationToken = default) =>
      ConnectionStringOfTheDatabaseLentAsync(pool.GetDatabase(reservationName), cancellationToken);

   protected async Task<string> ConnectionStringOfTheDatabaseLentAsync(IReservedDatabase database, CancellationToken cancellationToken = default)
   {
      await using var connection = await database.OpenConnectionAsync(cancellationToken);
      return Instance.ConnectionStringTo(connection.Database);
   }

   ///<summary><see cref="ConnectionStringOfTheDatabaseLentAsync(IDbPool,string,CancellationToken)"/>, reserving synchronously.</summary>
   protected string ConnectionStringOfTheDatabaseLent(IDbPool pool, string reservationName) =>
      ConnectionStringOfTheDatabaseLent(pool.GetDatabase(reservationName));

   protected string ConnectionStringOfTheDatabaseLent(IReservedDatabase database)
   {
      using var connection = database.OpenConnection();
      return Instance.ConnectionStringTo(connection.Database);
   }

   ///<summary>Disposes the pools made so far, each of which returns its databases to the service. A return the service refuses throws, and<br/>
   /// leaves no pool to return again as the specification ends.</summary>
   protected Task ReturnThePoolsAsync()
   {
      var pools = _pools.ToList();
      _pools.Clear();
      foreach(var pool in pools) pool.Dispose();
      return Task.CompletedTask;
   }

   protected override async Task DisposeAsyncInternal()
   {
      await ReturnThePoolsAsync();
      foreach(var pool in _poolsOfOlderClients) await pool.DisposeAsync();
      foreach(var pool in _poolsReportingTheirProcesses) await pool.DisposeAsync();
      foreach(var other in _otherServices) await other.DisposeAsync();
      if(_service != null) await _service.DisposeAsync();
      TheProjectsDbPoolServiceSetting.PutBack();
      foreach(var instance in InstancesOfTheService) await instance.DropEverythingOfThePoolAsync(PoolName);
   }

   ///<summary>The instances the specification's service owns: the engine's, and the second MySQL server, if it owns that.</summary>
   IReadOnlyList<TheSqlInstance> InstancesOfTheService => SecondMySqlServer is {} second ? [Instance, second] : [Instance];
}
