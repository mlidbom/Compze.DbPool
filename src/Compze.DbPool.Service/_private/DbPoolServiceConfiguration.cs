using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private;

///<summary>How a <see cref="DbPoolService"/> runs: where the pools on the network reach it, and which SQL instances it owns. The service<br/>
/// reads it from its configuration file when it starts (<see cref="FromFile"/>), so a change takes a restart.</summary>
sealed partial class DbPoolServiceConfiguration
{
   ///<summary>The pool of every service a configuration file describes: the one pool a SQL instance has.</summary>
   internal const string DefaultPoolName = "compze_dbpool";

   ///<summary>The IP address of this machine that the machines whose pools use the service can connect to: the one the service tells, as in<br/>
   /// its address file. A loopback address, such as 127.0.0.1, serves the pools of this machine alone: the service listens on that address<br/>
   /// alone. Any other has it listen on every address of this machine (<see cref="WhereItListens"/>).</summary>
   internal required IPAddress ListenOn { get; init; }

   ///<summary>The port the service listens at: with the machine's name, it is the one address a test process is configured with, as<br/>
   /// <c>192.168.0.11:7531</c> in a test project's build property <c>CompzeDbPoolService</c>. 7531 unless configured otherwise, where a test<br/>
   /// process finds a service on its own machine when its project names none. Port 0 has the operating system pick a free one, which<br/>
   /// <see cref="DbPoolService.Address"/> tells.</summary>
   internal int Port { get; init; } = DbPoolServiceProjectSetting.DefaultPort;

   ///<summary>Where the service listens: at <see cref="Port"/> of <see cref="ListenOn"/> when no other machine is to reach the service, else of<br/>
   /// every address of this machine, IPv6 and IPv4 alike, so that a machine's name that resolves to its IPv6 addresses first connects at once.</summary>
   internal IPEndPoint WhereItListens => ListeningAt(Port);

   ///<summary>The port of the service's web pages, which show what the service is doing, as its <c>status</c> command does, or null for no web<br/>
   /// pages: they are served only where the configuration names a port. Port 0 has the operating system pick a free one.</summary>
   ///<remarks>No port by default, so that services run side by side, as a test run's child processes are, don't contend for one.</remarks>
   internal int? WebPagePort { get; init; }

   ///<summary>Where the web pages listen, as the service does (<see cref="WhereItListens"/>), at <see cref="WebPagePort"/>; or null for none.</summary>
   internal IPEndPoint? WhereTheWebPagesListen => WebPagePort is {} port ? ListeningAt(port) : null;

   IPEndPoint ListeningAt(int port) => new(IPAddress.IsLoopback(ListenOn) ? ListenOn
                                           : Socket.OSSupportsIPv6 ? IPAddress.IPv6Any
                                           : IPAddress.Any,
                                           port);

   ///<summary>The name of the pool of databases the service owns on each SQL instance: its databases' names start with it, and the lock on<br/>
   /// the instance that makes it the only service lending them is named after it. Letters a-z, digits and underscores, starting with a<br/>
   /// letter, at most 40 characters.</summary>
   ///<remarks>A configuration file can't name a pool: every service a consumer starts has the <see cref="DefaultPoolName"/>, so it takes the<br/>
   /// same lock on an instance as any other, and a second service on the instance refuses to start. Only the service's own specifications<br/>
   /// name another pool, so that their services run beside the one that owns the instances, on the same servers, touching none of its<br/>
   /// databases.</remarks>
   internal string PoolName { get; init; } = DefaultPoolName;

   ///<summary>How long a reservation waits for a database its process keeps idle connections to, while none of them is ready with the tables<br/>
   /// it asks for and one is on its way back to ready with them, before the service lends it another: the time a reset or an emptying may<br/>
   /// take, against the new sessions another database costs the process. Zero lends another at once.</summary>
   ///<remarks>A configuration file can't set it: every service a consumer starts waits the measured default,<br/>
   /// <see cref="DbPoolServiceBuiltInSettings.Default"/>. The service's own specifications, and the measurements that chose the default, set others.</remarks>
   internal TimeSpan HowLongAReservationWaitsForADatabaseItsProcessKeeps { get; init; } = DbPoolServiceBuiltInSettings.Default.HowLongAReservationWaitsForADatabaseItsProcessKeeps;

   ///<summary>How long the service keeps a session of its own idle in a PostgreSQL database it worked in, for its next work there, such as<br/>
   /// checking and emptying the database once its borrower returns it: the sessions it starts anew, against the sessions it holds idle, each<br/>
   /// a process of the server's on Windows. Whole seconds, at least one: the driver closes an idle session by the second. A PostgreSQL<br/>
   /// session can't switch databases, as SQL Server's and MySQL's do, which the service works in a database on and keeps no idle session there.</summary>
   ///<remarks>A configuration file can't set it: every service a consumer starts keeps one the measured default,<br/>
   /// <see cref="DbPoolServiceBuiltInSettings.Default"/>. The service's own specifications, and the measurements that chose the default, set others.</remarks>
   internal TimeSpan HowLongTheServiceKeepsAnIdleSessionInADatabase { get; init; } = DbPoolServiceBuiltInSettings.Default.HowLongTheServiceKeepsAnIdleSessionInADatabase;

   ///<summary>The master connection string of the PostgreSQL instance the service owns, or null for none: a login that may create and drop<br/>
   /// databases, to the <c>postgres</c> database. The pools connect to their databases with it too, so its host must be one they can reach.</summary>
   internal string? PostgreSql { get; init; }

   ///<summary>The master connection strings of the MySQL instances the service owns, none unless configured: see <see cref="PostgreSql"/>. A<br/>
   /// MySQL server sets how its commits wait for the disk for every database on it, so a service lends the pools that ask for the other<br/>
   /// <see cref="CommitDurability"/> from a second MySQL server, set up the other way. The first whose commits don't wait lends the pools<br/>
   /// that ask for <see cref="CommitDurability.Fastest"/>, and the first configured when none of them is.</summary>
   ///<remarks>In the configuration file, one connection string, or a list of them.</remarks>
   internal IReadOnlyList<string> MySql { get; init; } = [];

   ///<summary>The master connection string of the SQL Server instance the service owns, or null for none: see <see cref="PostgreSql"/>.</summary>
   internal string? MicrosoftSql { get; init; }

   ///<summary>Whether a pool whose process runs on Windows on this machine connects to the SQL Server instance with Windows authentication, as<br/>
   /// that process's Windows account, rather than with the login of <see cref="MicrosoftSql"/>, which pools elsewhere get: false unless<br/>
   /// configured. For a SQL Server on this machine, whose logins include the accounts the tests on this machine run as, with rights in the<br/>
   /// pool's databases, such as a sysadmin's.</summary>
   ///<remarks>SQL Server 2025 checks a password with PBKDF2 at each login, 100,000 rounds of SHA-512, which cost threadripper's SQL Server about<br/>
   /// 144 ms of processor time a login, against 2.4 ms for a Windows login: two-thirds of its processor time in a run of Compze's suite<br/>
   /// (2026-12-08). Windows authentication between two machines with no domain fails, so a pool on another machine gets the password<br/>
   /// login still. The service's own connections keep the login of <see cref="MicrosoftSql"/>: they are few, and their driver keeps them.</remarks>
   internal bool MicrosoftSqlWindowsAuthenticationOnThisMachine { get; init; }

   ///<summary>The folder, on the SQL Server instance's machine, in which the service creates its databases' files: the instance's default<br/>
   /// folder when null. It must exist, and the instance's account must be allowed to write in it.</summary>
   ///<remarks>A database created without the names of its files gets the instance's default folder: for SQL Server LocalDB, the profile folder<br/>
   /// of the Windows account that runs it, on the system drive, whatever the instance's default folder says. On a GitHub Windows runner that<br/>
   /// is C:, the runner's operating-system disk, whose writes took 4 to 23 ms on average in Compze's CI, against under 1 ms on its D:. Eight<br/>
   /// databases created at once there took up to 21 seconds as the tests started, and more than the 30 seconds a reservation waits in three<br/>
   /// of its jobs of 2026-12-09.</remarks>
   internal string? MicrosoftSqlDatabaseFolder { get; init; }

   ///<summary>How many databases of its pool the service may have on each instance. Once that many exist, those it found as it started<br/>
   /// included, and none is ready, a reservation waits for one.</summary>
   internal int MaximumNumberOfDatabases { get; init; } = 100;

   ///<summary>How long a pool's request waits for the service to own the instance, and a reservation for a database to be ready, before the<br/>
   /// service refuses it: 30 seconds unless configured otherwise, and at most <see cref="LongestAPoolMayWait"/>.</summary>
   internal TimeSpan HowLongAPoolWaits { get; init; } = DefaultWait;

   static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(30);

   ///<summary>The longest a request may wait at the service: 35 seconds. A pool waits <see cref="DbPoolServiceWire.PatienceForAnAnswer"/>,<br/>
   /// 45 seconds, for the answer; a request that waited longer would have no time left to be answered.</summary>
   static readonly TimeSpan LongestAPoolMayWait = DbPoolServiceWire.PatienceForAnAnswer - TimeSpan.FromSeconds(10);

   ///<summary>The configuration in the JSON file <paramref name="file"/>, whose properties are named as this class's are, for a service with<br/>
   /// <paramref name="builtInSettings"/>: the <see cref="DbPoolServiceBuiltInSettings.Default"/>, but for a service the specifications start.</summary>
   internal static DbPoolServiceConfiguration FromFile(FileInfo file, DbPoolServiceBuiltInSettings builtInSettings)
   {
      using var stream = file.OpenRead();
      var read = JsonSerializer.Deserialize<ConfigurationFile>(stream, HowTheFileIsRead) ?? throw new InvalidOperationException($"{file.FullName} holds no configuration: it is null.");
      return new DbPoolServiceConfiguration
             {
                ListenOn = IPAddress.Parse(read.ListenOn ?? throw new InvalidOperationException($"{file.FullName} names no {nameof(ListenOn)} address.")),
                Port = read.Port ?? DbPoolServiceProjectSetting.DefaultPort,
                PoolName = builtInSettings.PoolName,
                HowLongAReservationWaitsForADatabaseItsProcessKeeps = builtInSettings.HowLongAReservationWaitsForADatabaseItsProcessKeeps,
                HowLongTheServiceKeepsAnIdleSessionInADatabase = builtInSettings.HowLongTheServiceKeepsAnIdleSessionInADatabase,
                PostgreSql = read.PostgreSql,
                //review-naming: MySql as a list of connection strings, in the configuration file, chosen by Claude, 2026-12-14.
                MySql = ConnectionStringsIn(read.MySql, nameof(MySql), file),
                MicrosoftSql = read.MicrosoftSql,
                //review-naming: MicrosoftSqlWindowsAuthenticationOnThisMachine, the configuration file's property, chosen by Claude, 2026-12-08.
                MicrosoftSqlWindowsAuthenticationOnThisMachine = read.MicrosoftSqlWindowsAuthenticationOnThisMachine ?? false,
                //review-naming: MicrosoftSqlDatabaseFolder, the configuration file's property, chosen by Claude, 2026-12-10.
                MicrosoftSqlDatabaseFolder = read.MicrosoftSqlDatabaseFolder,
                MaximumNumberOfDatabases = read.MaximumNumberOfDatabases ?? 100,
                HowLongAPoolWaits = read.HowLongAPoolWaits ?? DefaultWait,
                WebPagePort = read.WebPagePort
             }.AssertValid();
   }

   ///<summary>The connection strings that <paramref name="property"/>, the property <paramref name="named"/> of the configuration file<br/>
   /// <paramref name="file"/>, holds: one, or a list of them.</summary>
   static IReadOnlyList<string> ConnectionStringsIn(JsonElement? property, string named, FileInfo file) => property switch
   {
      null or { ValueKind: JsonValueKind.Null }                       => [],
      { ValueKind: JsonValueKind.String } one                         => [one.GetString()!],
      { ValueKind: JsonValueKind.Array } several when AllText(several) => [..several.EnumerateArray().Select(it => it.GetString()!)],
      _ => throw new InvalidOperationException($"{file.FullName} names its {named} instances as neither a connection string nor a list of them.")
   };

   static bool AllText(JsonElement array) => array.EnumerateArray().All(it => it.ValueKind == JsonValueKind.String);

   ///<summary>Property names in any case, and comments, which the file the service writes to be filled in has. A property the file doesn't<br/>
   /// know, such as the <c>PoolName</c> and <c>RegistryServerPort</c> that earlier versions read, is refused: it would otherwise be ignored<br/>
   /// silently.</summary>
   static readonly JsonSerializerOptions HowTheFileIsRead = new()
   {
      PropertyNameCaseInsensitive = true,
      ReadCommentHandling = JsonCommentHandling.Skip,
      AllowTrailingCommas = true,
      UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
   };

   ///<summary>The configuration as a snapshot of the service shows it, which holds no connection string.</summary>
   internal ConfigurationSnapshot Snapshot() => new()
   {
      PoolName = PoolName,
      MaximumNumberOfDatabases = MaximumNumberOfDatabases,
      HowLongAPoolWaits = HowLongAPoolWaits,
      HowLongAReservationWaitsForADatabaseItsProcessKeeps = HowLongAReservationWaitsForADatabaseItsProcessKeeps,
      HowLongTheServiceKeepsAnIdleSessionInADatabase = HowLongTheServiceKeepsAnIdleSessionInADatabase,
      MicrosoftSqlWindowsAuthenticationOnThisMachine = MicrosoftSqlWindowsAuthenticationOnThisMachine
   };

   internal DbPoolServiceConfiguration AssertValid()
   {
      if(!PoolNamePattern().IsMatch(PoolName))
         throw new ArgumentException($"The pool name '{PoolName}' isn't one: letters a-z, digits and underscores, starting with a letter, at most 40 characters.");
      if(MaximumNumberOfDatabases <= 0) throw new ArgumentException($"{nameof(MaximumNumberOfDatabases)} is {MaximumNumberOfDatabases}: a service lends at least one database.");
      if(HowLongAPoolWaits <= TimeSpan.Zero || HowLongAPoolWaits > LongestAPoolMayWait)
         throw new ArgumentException($"A pool may wait at most {LongestAPoolMayWait.TotalSeconds} seconds at the service, not {HowLongAPoolWaits.TotalSeconds}: a pool waits {DbPoolServiceWire.PatienceForAnAnswer.TotalSeconds} seconds for an answer.");
      if(HowLongAReservationWaitsForADatabaseItsProcessKeeps < TimeSpan.Zero || HowLongAReservationWaitsForADatabaseItsProcessKeeps >= HowLongAPoolWaits)
         throw new ArgumentException($"A reservation waits from 0 seconds to less than {HowLongAPoolWaits.TotalSeconds} for a database its process keeps, not {HowLongAReservationWaitsForADatabaseItsProcessKeeps.TotalSeconds}: the service would refuse it first.");
      if(HowLongTheServiceKeepsAnIdleSessionInADatabase < TimeSpan.FromSeconds(1) || HowLongTheServiceKeepsAnIdleSessionInADatabase.Ticks % TimeSpan.TicksPerSecond != 0)
         throw new ArgumentException($"The service keeps an idle session in a database for whole seconds, at least one, not {HowLongTheServiceKeepsAnIdleSessionInADatabase.TotalSeconds}: the driver closes an idle session by the second.");
      if(Port is < 0 or > 65535) throw new ArgumentException($"{nameof(Port)} is {Port}: a port is from 0 to 65535, 0 for one the system chooses.");
      if(WebPagePort is < 0 or > 65535) throw new ArgumentException($"{nameof(WebPagePort)} is {WebPagePort}: a port is from 0 to 65535, 0 for one the system chooses.");
      if(MySql.Any(string.IsNullOrWhiteSpace)) throw new ArgumentException($"{nameof(MySql)} names an instance with no connection string.");
      if(MicrosoftSqlWindowsAuthenticationOnThisMachine && MicrosoftSql == null)
         throw new ArgumentException($"{nameof(MicrosoftSqlWindowsAuthenticationOnThisMachine)} is on, and the configuration names no SQL Server instance, {nameof(MicrosoftSql)}, for it to be on for.");
      if(MicrosoftSqlDatabaseFolder != null && MicrosoftSql == null)
         throw new ArgumentException($"{nameof(MicrosoftSqlDatabaseFolder)} is '{MicrosoftSqlDatabaseFolder}', and the configuration names no SQL Server instance, {nameof(MicrosoftSql)}, to create databases in it.");
      if(MicrosoftSqlDatabaseFolder is {} folder && string.IsNullOrWhiteSpace(folder))
         throw new ArgumentException($"{nameof(MicrosoftSqlDatabaseFolder)} is '{folder}', which names no folder: leave it out for the instance's default folder.");
      return this;
   }

   [GeneratedRegex("^[a-z][a-z0-9_]{0,39}$")]
   private static partial Regex PoolNamePattern();

   ///<summary>The configuration file as read: every property optional, so that what is missing is reported by name.</summary>
#pragma warning disable CA1812 // Instantiated by System.Text.Json, which reads the file into it.
   sealed class ConfigurationFile
   {
      public string? ListenOn { get; init; }
      public int? Port { get; init; }
      public string? PostgreSql { get; init; }
      public JsonElement? MySql { get; init; }
      public string? MicrosoftSql { get; init; }
      public bool? MicrosoftSqlWindowsAuthenticationOnThisMachine { get; init; }
      public string? MicrosoftSqlDatabaseFolder { get; init; }
      public int? MaximumNumberOfDatabases { get; init; }
      public TimeSpan? HowLongAPoolWaits { get; init; }
      public int? WebPagePort { get; init; }
   }
#pragma warning restore CA1812
}
