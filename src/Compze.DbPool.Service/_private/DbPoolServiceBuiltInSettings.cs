namespace Compze.DbPool.Service._private;

///<summary>The settings of a <see cref="DbPoolService"/> that no configuration file or command line of the service holds: every service a<br/>
/// consumer starts has the <see cref="Default"/> ones. Only DbPool's own specifications, and the measurements that set the defaults, run a<br/>
/// service with others, through a program of their own.</summary>
sealed class DbPoolServiceBuiltInSettings
{
   ///<summary>How long a reservation waits by default for a database its process keeps connections to: see<br/>
   /// <see cref="HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>.</summary>
   static readonly TimeSpan DefaultWaitForADatabaseItsProcessKeeps = TimeSpan.FromMilliseconds(100);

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
