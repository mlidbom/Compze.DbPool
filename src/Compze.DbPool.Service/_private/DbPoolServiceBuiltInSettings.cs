namespace Compze.DbPool.Service._private;

///<summary>The settings of a <see cref="DbPoolService"/> that no configuration file or command line of the service holds: every service a<br/>
/// consumer starts has the <see cref="Default"/> ones. Only DbPool's own specifications, and the measurements that set the defaults, run a<br/>
/// service with others, through a program of their own.</summary>
sealed class DbPoolServiceBuiltInSettings
{
   ///<summary>How long a reservation waits by default for a database its process keeps connections to: one second. See<br/>
   /// <see cref="HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>.</summary>
   ///<remarks>Measured in Compze's whole suite on threadripper, two interleaved rounds against a service of the change's own, 2026-12-06:<br/>
   /// with a second's wait, PostgreSQL started 3% fewer sessions and its server used 5% less processor time than with the service of<br/>
   /// 0.23.0-alpha, and MySQL started 2% fewer connections; with 100 ms, half that, and with none, nothing measurable. The run times didn't<br/>
   /// change. A quarter of PostgreSQL's reservations waited, and an eighth of MySQL's, and nine in ten of those were lent a database their<br/>
   /// process kept<br/>
   /// (src/Compze.DbPool/dev_docs/what-clearing-the-connection-pools-is-for.md).</remarks>
   static readonly TimeSpan DefaultWaitForADatabaseItsProcessKeeps = TimeSpan.FromSeconds(1);

   ///<summary>How long the service keeps an idle session of its own in a PostgreSQL database by default: five minutes, Npgsql's own default.<br/>
   /// See <see cref="HowLongTheServiceKeepsAnIdleSessionInADatabase"/>.</summary>
   ///<remarks>Measured in Compze's whole suite on threadripper, two interleaved rounds against services of the change's own, 2026-12-07: with<br/>
   /// five minutes, the service started 65 PostgreSQL sessions a run, against 185 with ten seconds and 2,157 with 0.24.1-alpha's, which<br/>
   /// started one for each step. The server's processor time and the run time told the two apart by nothing measurable, nor did the most<br/>
   /// clients at once, about 300 either way, under the server's limit of 2,000<br/>
   /// (src/Compze.DbPool/dev_docs/what-clearing-the-connection-pools-is-for.md).</remarks>
   static readonly TimeSpan DefaultIdleSessionInADatabase = TimeSpan.FromMinutes(5);

   ///<summary>The settings of every service a consumer starts.</summary>
   internal static readonly DbPoolServiceBuiltInSettings Default = new(DbPoolServiceConfiguration.DefaultPoolName, DefaultWaitForADatabaseItsProcessKeeps, DefaultIdleSessionInADatabase);

   internal DbPoolServiceBuiltInSettings(string poolName, TimeSpan howLongAReservationWaitsForADatabaseItsProcessKeeps, TimeSpan howLongTheServiceKeepsAnIdleSessionInADatabase)
   {
      PoolName = poolName;
      HowLongAReservationWaitsForADatabaseItsProcessKeeps = howLongAReservationWaitsForADatabaseItsProcessKeeps;
      HowLongTheServiceKeepsAnIdleSessionInADatabase = howLongTheServiceKeepsAnIdleSessionInADatabase;
   }

   ///<summary>These settings, for a service of the pool <paramref name="poolName"/>.</summary>
   internal DbPoolServiceBuiltInSettings WithThePoolName(string poolName) => new(poolName, HowLongAReservationWaitsForADatabaseItsProcessKeeps, HowLongTheServiceKeepsAnIdleSessionInADatabase);

   ///<summary>The name of the service's pool of databases: see <see cref="DbPoolServiceConfiguration.PoolName"/>.</summary>
   internal string PoolName { get; }

   ///<summary>How long a reservation waits for a database its process keeps connections to: see<br/>
   /// <see cref="DbPoolServiceConfiguration.HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>.</summary>
   internal TimeSpan HowLongAReservationWaitsForADatabaseItsProcessKeeps { get; }

   ///<summary>How long the service keeps an idle session of its own in a PostgreSQL database: see<br/>
   /// <see cref="DbPoolServiceConfiguration.HowLongTheServiceKeepsAnIdleSessionInADatabase"/>.</summary>
   internal TimeSpan HowLongTheServiceKeepsAnIdleSessionInADatabase { get; }
}
