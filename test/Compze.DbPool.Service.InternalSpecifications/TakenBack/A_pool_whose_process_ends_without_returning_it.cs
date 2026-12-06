using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.TakenBack;

///<summary>A pool in another process reserves the service's one database, creates a table in it, and the process is killed holding it, the<br/>
/// pool never returned. The connection that held the pool open at the service ends with the process, and the service takes the database back:<br/>
/// the next pool that reserves is given it, emptied, long before the reservation would have lapsed, and within the time a pool waits for a<br/>
/// database.</summary>
public class A_pool_whose_process_ends_without_returning_it : DbPoolServiceSpecification
{
   static readonly TimeSpan PatienceWithTheOtherProcess = TimeSpan.FromSeconds(60);

   string _heldByTheProcess = "", _reservedNext = "";

   protected override int MaximumNumberOfDatabases => 1;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _heldByTheProcess = await TheDatabaseAnotherProcessHeldWhenItWasKilledAsync();
      _reservedNext = await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved once the process was killed");
   }

   [PCT] public void the_next_pool_that_reserves_is_given_the_database_the_process_held() =>
      Instance.DatabaseNamed(_reservedNext).Must().Be(_heldByTheProcess);

   [PCT] public async Task the_database_was_emptied() =>
      (await Instance.HasTableAsync(_reservedNext, PoolScenariosForAChildProcess.Table)).Must().BeFalse();

   async Task<string> TheDatabaseAnotherProcessHeldWhenItWasKilledAsync()
   {
      var directory = Directory.CreateTempSubdirectory("compze-dbpool-specification-");
      try
      {
         var databaseFile = Path.Combine(directory.FullName, "reserved-database");
         await using var otherProcess = ExplicitTestInAChildProcess.Start(typeof(PoolScenariosForAChildProcess),
                                                                          nameof(PoolScenariosForAChildProcess.reserve_a_database_create_a_table_in_it_and_hold_it_until_killed),
                                                                          new Dictionary<string, string>
                                                                          {
                                                                             [PoolScenariosForAChildProcess.ServiceVariable] = ServiceAddress.ToString(),
                                                                             [PoolScenariosForAChildProcess.SqlLayerVariable] = Instance.Layer.ToString(),
                                                                             [PoolScenariosForAChildProcess.DatabaseFileVariable] = databaseFile
                                                                          });
         var waitEndsAt = DateTime.UtcNow + PatienceWithTheOtherProcess;
         while(!File.Exists(databaseFile))
         {
            if(otherProcess.HasExited) throw new InvalidOperationException($"The process that was to hold a database exited:{Environment.NewLine}{await otherProcess.OutputOnceItExitsAsync(PatienceWithTheOtherProcess)}");
            if(DateTime.UtcNow > waitEndsAt) throw new TimeoutException($"The process that was to hold a database didn't reserve one within {PatienceWithTheOtherProcess}:{Environment.NewLine}{await otherProcess.KillAndReadTheOutputAsync()}");
            await Task.Delay(20, TestContext.Current.CancellationToken);
         }

         await otherProcess.KillAsync();
         return await File.ReadAllTextAsync(databaseFile, TestContext.Current.CancellationToken);
      }
      finally
      {
         directory.Delete(recursive: true);
      }
   }
}
