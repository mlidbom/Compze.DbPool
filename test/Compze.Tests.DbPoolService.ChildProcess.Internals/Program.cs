using System.Globalization;
using Compze.DbPool.Service._private;
using TheServicesProgram = Compze.DbPool.Service._private.Program;

namespace Compze.Tests.DbPoolService.ChildProcess.Internals;

///<summary>The DbPool service's program as the service's specifications run it as a child process: <c>&lt;pool name&gt; run …</c> does what<br/>
/// <c>compze-dbpool-service run …</c> does, for a pool of the specification's own. No configuration file or command line of the service can<br/>
/// name a pool, and the specification's child must run beside the service that owns the SQL instances, as the specifications' other<br/>
/// services do. <c>&lt;pool name&gt; drop-databases …</c> drops such a pool's databases (<see cref="DroppingThePoolsDatabases"/>).</summary>
///<remarks><c>&lt;pool name&gt; --wait-for-a-database-its-process-keeps &lt;milliseconds&gt; run …</c> sets how long a reservation waits for a<br/>
/// database its process keeps connections to, as measuring that wait needs: see<br/>
/// <see cref="DbPoolServiceConfiguration.HowLongAReservationWaitsForADatabaseItsProcessKeeps"/>.</remarks>
static class Program
{
   const string WaitForADatabaseItsProcessKeeps = "--wait-for-a-database-its-process-keeps";

   static Task<int> Main(string[] args) => args switch
   {
      [var poolName, DroppingThePoolsDatabases.Command, .. var options] => DroppingThePoolsDatabases.RunAsync(poolName, options),
      [var poolName, WaitForADatabaseItsProcessKeeps, var milliseconds, .. var commandOfTheService] =>
         TheServicesProgram.RunAsync(commandOfTheService, new DbPoolServiceBuiltInSettings(poolName, TimeSpan.FromMilliseconds(int.Parse(milliseconds, CultureInfo.InvariantCulture)))),
      [var poolName, .. var commandOfTheService] =>
         TheServicesProgram.RunAsync(commandOfTheService, DbPoolServiceBuiltInSettings.Default.WithThePoolName(poolName)),
      _ => throw new ArgumentException($"Usage: <pool name> [{WaitForADatabaseItsProcessKeeps} <milliseconds>] run [the options of compze-dbpool-service run], or <pool name> {DroppingThePoolsDatabases.Command} --configuration <file>", nameof(args))
   };
}
