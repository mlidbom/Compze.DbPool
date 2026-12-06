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

   ///<summary>The settings of every service a consumer starts.</summary>
   internal static readonly DbPoolServiceBuiltInSettings Default = new(DbPoolServiceConfiguration.DefaultPoolName, DefaultWaitForADatabaseItsProcessKeeps);

   internal DbPoolServiceBuiltInSettings(string poolName, TimeSpan howLongAReservationWaitsForADatabaseItsProcessKeeps)
   {
      PoolName = poolName;
      HowLongAReservationWaitsForADatabaseItsProcessKeeps = howLongAReservationWaitsForADatabaseItsProcessKeeps;
   }

   ///<summary>These settings, for a service of the pool <paramref name="poolName"/>.</summary>
   internal DbPoolServiceBuiltInSettings WithThePoolName(string poolName) => new(poolName, HowLongAReservationWaitsForADatabaseItsProcessKeeps);

   ///<summary>The name of the service's pool of databases: see <see cref="DbPoolServiceConfiguration.PoolName"/>.</summary>
   internal string PoolName { get; }

   ///<summary>How long a reservation waits for a database its process keeps connections to: see<br/>
   /// <see cref="DbPoolServiceConfiguration.HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>.</summary>
   internal TimeSpan HowLongAReservationWaitsForADatabaseItsProcessKeeps { get; }
}
