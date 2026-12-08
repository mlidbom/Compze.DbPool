namespace Compze.DbPool.Service._private.Snapshots;

///<summary>The <see cref="DbPoolServiceConfiguration"/> a service runs with, as its <see cref="DbPoolServiceSnapshot"/> shows it: the limits and<br/>
/// waits it lends with. The SQL instances it names are each a <see cref="SqlInstanceSnapshot"/>, described by server and port alone: a<br/>
/// snapshot holds no connection string, as those hold credentials.</summary>
sealed class ConfigurationSnapshot
{
   ///<summary>See <see cref="DbPoolServiceConfiguration.PoolName"/>.</summary>
   public required string PoolName { get; init; }

   ///<summary>See <see cref="DbPoolServiceConfiguration.MaximumNumberOfDatabases"/>.</summary>
   public required int MaximumNumberOfDatabases { get; init; }

   ///<summary>See <see cref="DbPoolServiceConfiguration.HowLongAPoolWaits"/>.</summary>
   public required TimeSpan HowLongAPoolWaits { get; init; }

   ///<summary>See <see cref="DbPoolServiceConfiguration.HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>.</summary>
   public required TimeSpan HowLongAReservationWaitsForADatabaseItsProcessKeeps { get; init; }

   ///<summary>See <see cref="DbPoolServiceConfiguration.HowLongTheServiceKeepsAnIdleSessionInADatabase"/>.</summary>
   public required TimeSpan HowLongTheServiceKeepsAnIdleSessionInADatabase { get; init; }

   ///<summary>See <see cref="DbPoolServiceConfiguration.MicrosoftSqlWindowsAuthenticationOnThisMachine"/>. False from a service of 0.27.0-alpha,<br/>
   /// which hasn't the setting.</summary>
   public bool MicrosoftSqlWindowsAuthenticationOnThisMachine { get; init; }
}
