using System.Text.RegularExpressions;
using Compze.DbPool.Service._private;
using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Instances;

namespace Compze.Tests.DbPoolService.ChildProcess.Internals;

///<summary><c>&lt;pool name&gt; drop-databases --configuration &lt;file&gt;</c>: drops every database of the pool on each SQL instance the<br/>
/// configuration file names. A service of a pool of its own, run beside the installed one for a measurement, leaves them there when it<br/>
/// stops, for the next service of the pool to reset and lend: this is for when none will come.</summary>
///<remarks>It takes the pool's lock on each instance first, as a service of the pool does, so that it drops nothing a running service<br/>
/// lends, and it keeps a database a connection still uses. It refuses the pool of the installed services, which keep theirs.</remarks>
static class DroppingThePoolsDatabases
{
   internal const string Command = "drop-databases";

   internal static async Task<int> RunAsync(string poolName, IReadOnlyList<string> options)
   {
      if(options is not ["--configuration", var configurationFile])
      {
         await Console.Error.WriteLineAsync($"Usage: <pool name> {Command} --configuration <file>");
         return 2;
      }

      if(poolName == DbPoolServiceConfiguration.DefaultPoolName)
      {
         await Console.Error.WriteLineAsync($"'{poolName}' is the pool of the installed DbPool services, which reset and lend its databases: they stay.");
         return 1;
      }

      var allDropped = true;
      foreach(var instance in ServedSqlInstance.EachConfiguredIn(DbPoolServiceConfiguration.FromFile(new FileInfo(configurationFile), DbPoolServiceBuiltInSettings.Default.WithThePoolName(poolName))))
         allDropped &= await DropTheDatabasesOfThePoolAsync(instance, poolName);
      return allDropped ? 0 : 1;
   }

   ///<summary>Drops the pool's databases on <paramref name="instance"/>, and tells what it dropped and what it kept: returns whether it could<br/>
   /// take the pool's lock there.</summary>
   static async Task<bool> DropTheDatabasesOfThePoolAsync(ServedSqlInstance instance, string poolName)
   {
      var lockName = OwnedSqlInstance.LockNameOf(poolName);
      await using var ownershipConnection = instance.NewOwnershipConnection(lockName);
      await ownershipConnection.OpenAsync();
      if(!await instance.TryTakeTheLockAsync(ownershipConnection, lockName, CancellationToken.None))
      {
         await Console.Error.WriteLineAsync($"A DbPool service of the pool '{poolName}' owns {instance.Description}, so its databases stay: {await instance.DescriptionOfTheSessionHoldingTheLockAsync(ownershipConnection, lockName, CancellationToken.None)}. Stop it first.");
         return false;
      }

      var dropped = 0;
      var kept = new List<string>();
      foreach(var database in await DatabasesOfThePoolAsync(instance, poolName))
         if(await instance.TryDropUnusedDatabaseAsync(database, CancellationToken.None)) dropped++;
         else kept.Add(database);

      Console.WriteLine($"{instance.Description}: dropped the {dropped} databases of the pool '{poolName}'{(kept.Count == 0 ? "" : $", and kept {kept.Count} that a connection still uses: {string.Join(", ", kept)}")}.");
      return true;
   }

   ///<summary>The databases of the pool on <paramref name="instance"/>, named with the pool name and a number, in any case: SQL Server's names<br/>
   /// keep the case they were created with, as DbPool's in-process pools once named theirs <c>Compze_DbPool_v4</c>.</summary>
   static async Task<IReadOnlyList<string>> DatabasesOfThePoolAsync(ServedSqlInstance instance, string poolName)
   {
      var namedAsThePoolsDatabasesAre = new Regex($"^{Regex.Escape(poolName)}_[0-9]+$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
      return [..(await instance.NamesOfDatabasesStartingWithAsync("", CancellationToken.None)).Where(name => namedAsThePoolsDatabasesAre.IsMatch(name))];
   }
}
