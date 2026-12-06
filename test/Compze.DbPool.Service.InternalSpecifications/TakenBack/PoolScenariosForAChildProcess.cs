using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.xUnitBDD;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.TakenBack;

///<summary>What the specifications of the databases the service takes back have another process do, through<br/>
/// <see cref="ExplicitTestInAChildProcess"/>. Each is explicit, so that no ordinary test run runs it.</summary>
public class PoolScenariosForAChildProcess
{
   ///<summary>The address of the service the pool reserves from, such as <c>127.0.0.1:50123</c>.</summary>
   internal const string ServiceVariable = "COMPZE_DBPOOL_SPECIFICATIONS_SERVICE";

   ///<summary>The <see cref="SqlLayer"/> whose engine the pool reserves a database of.</summary>
   internal const string SqlLayerVariable = "COMPZE_DBPOOL_SPECIFICATIONS_SQL_LAYER";

   ///<summary>The file that <see cref="reserve_a_database_create_a_table_in_it_and_hold_it_until_killed"/> writes the name of the database it<br/>
   /// reserved to.</summary>
   internal const string DatabaseFileVariable = "COMPZE_DBPOOL_SPECIFICATIONS_DATABASE_FILE";

   ///<summary>Longer than any specification waits: a database the pool held comes back only as the service takes it back.</summary>
   internal static readonly TimeSpan ReservationLength = TimeSpan.FromMinutes(10);

   ///<summary>The table the pool creates in its database.</summary>
   internal const string Table = "created_by_a_process_that_ended";

   ///<summary>Reserves a database from the service, creates <see cref="Table"/> in it, writes its name to the file <see cref="DatabaseFileVariable"/><br/>
   /// names, and holds it, the pool never returned, until the process is killed, which it would be long before the end of its wait.</summary>
   [XF(Explicit = true)] public async Task reserve_a_database_create_a_table_in_it_and_hold_it_until_killed()
   {
      var databaseFile = Variable(DatabaseFileVariable);
      TheProjectsDbPoolServiceSetting.PointThePoolsAt(Variable(ServiceVariable));
      var instance = TheSqlInstance.Of(Enum.Parse<SqlLayer>(Variable(SqlLayerVariable)));
#pragma warning disable CA2000 // The pool is never returned: the process ends holding it, which is what the scenario is for.
      var pool = instance.NewPool(ReservationLength);
#pragma warning restore CA2000
      string connectionString;
      await using(var connection = await pool.DatabaseFor("held until its process is killed").OpenConnectionAsync(TestContext.Current.CancellationToken))
         connectionString = instance.ConnectionStringTo(connection.Database);
      await instance.CreateTableAsync(connectionString, Table);

      //Written beside the file and then moved into place, so that the specification never reads a name half written.
      await File.WriteAllTextAsync($"{databaseFile}.writing", instance.DatabaseNamed(connectionString), TestContext.Current.CancellationToken);
      File.Move($"{databaseFile}.writing", databaseFile);

      await Task.Delay(TimeSpan.FromMinutes(5), TestContext.Current.CancellationToken);
   }

   static string Variable(string name) =>
      Environment.GetEnvironmentVariable(name)
   ?? throw new InvalidOperationException($"The environment variable {name} isn't set: only a specification of the databases the service takes back runs this scenario, in a process of its own.");
}
