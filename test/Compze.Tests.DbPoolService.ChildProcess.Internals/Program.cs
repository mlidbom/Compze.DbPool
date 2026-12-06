using System.Globalization;
using Compze.DbPool.Service._private;
using TheServicesProgram = Compze.DbPool.Service._private.Program;

namespace Compze.Tests.DbPoolService.ChildProcess.Internals;

///<summary>The DbPool service's program as the service's specifications run it as a child process: <c>&lt;pool name&gt; run …</c> does what<br/>
/// <c>compze-dbpool-service run …</c> does, for a pool of the specification's own. No configuration file or command line of the service can<br/>
/// name a pool, and the specification's child must run beside the service that owns the SQL instances, as the specifications' other<br/>
/// services do. <c>&lt;pool name&gt; drop-databases …</c> drops such a pool's databases (<see cref="DroppingThePoolsDatabases"/>).</summary>
///<remarks>Before <c>run</c>, the service's built-in settings that a measurement of them sets, each optional:<br/>
/// <c>--wait-for-a-database-its-process-keeps &lt;milliseconds&gt;</c>, see<br/>
/// <see cref="DbPoolServiceConfiguration.HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>; and<br/>
/// <c>--keep-an-idle-session-in-a-database &lt;seconds&gt;</c>, see<br/>
/// <see cref="DbPoolServiceConfiguration.HowLongTheServiceKeepsAnIdleSessionInADatabase"/>.</remarks>
static class Program
{
   const string WaitForADatabaseItsProcessKeeps = "--wait-for-a-database-its-process-keeps";
   const string KeepAnIdleSessionInADatabase = "--keep-an-idle-session-in-a-database";

   static Task<int> Main(string[] args) => args switch
   {
      [var poolName, DroppingThePoolsDatabases.Command, .. var options] => DroppingThePoolsDatabases.RunAsync(poolName, options),
      [var poolName, .. var settingsAndCommandOfTheService] => RunTheServiceAsync(DbPoolServiceBuiltInSettings.Default.WithThePoolName(poolName), settingsAndCommandOfTheService),
      _ => throw new ArgumentException($"Usage: <pool name> [{WaitForADatabaseItsProcessKeeps} <milliseconds>] [{KeepAnIdleSessionInADatabase} <seconds>] run [the options of compze-dbpool-service run], or <pool name> {DroppingThePoolsDatabases.Command} --configuration <file>", nameof(args))
   };

   ///<summary>Runs the service's command that follows the built-in settings at the start of <paramref name="arguments"/>, with those settings<br/>
   /// in place of the ones of <paramref name="settings"/>.</summary>
   static Task<int> RunTheServiceAsync(DbPoolServiceBuiltInSettings settings, string[] arguments) => arguments switch
   {
      [WaitForADatabaseItsProcessKeeps, var milliseconds, .. var rest] =>
         RunTheServiceAsync(new DbPoolServiceBuiltInSettings(settings.PoolName, TimeSpan.FromMilliseconds(int.Parse(milliseconds, CultureInfo.InvariantCulture)), settings.HowLongTheServiceKeepsAnIdleSessionInADatabase), rest),
      [KeepAnIdleSessionInADatabase, var seconds, .. var rest] =>
         RunTheServiceAsync(new DbPoolServiceBuiltInSettings(settings.PoolName, settings.HowLongAReservationWaitsForADatabaseItsProcessKeeps, TimeSpan.FromSeconds(int.Parse(seconds, CultureInfo.InvariantCulture))), rest),
      var commandOfTheService => TheServicesProgram.RunAsync(commandOfTheService, settings)
   };
}
