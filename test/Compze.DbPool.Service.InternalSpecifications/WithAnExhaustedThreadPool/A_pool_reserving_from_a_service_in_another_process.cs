using Compze.DbPool.Service.InternalSpecifications.AsAChildProcess;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Threading;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.DbPool.Service.InternalSpecifications.WithAnExhaustedThreadPool;

///<summary>A pool of this process reserving from a DbPool service that runs as a child process, which serves it on its own pool: its<br/>
/// first reservation, the process's first from that service, made while this process's thread pool is exhausted<br/>
/// (<see cref="ExhaustedThreadPool"/>), as a test's first <see cref="IReservedDatabase.OpenConnection"/> may be made while the other<br/>
/// tests keep every thread-pool thread busy. Connecting to the service and reserving need no thread-pool thread.</summary>
public class A_pool_reserving_from_a_service_in_another_process : DbPoolServiceSpecification
{
   ///<summary>Longer than the 10 seconds <see cref="ExhaustedThreadPool"/> gives a call by default: resetting a database takes seconds on a<br/>
   /// busy database server.</summary>
   static readonly WaitTimeout PatienceForReservingAndResettingADatabase = WaitTimeout.Seconds(30);

   ServiceAsAChildProcess _service = null!;

   ///<summary>Starts the service as a child process only: a service of this process's own would serve on the thread pool the specification exhausts.</summary>
   protected override async Task InitializeAsyncInternal()
   {
      _service = await ServiceAsAChildProcess.StartAsync(PoolName, Instance.ConfigurationFileOwningOnlyThis());
      PointThePoolsAt(_service.Address);
   }

   protected override async Task DisposeAsyncInternal()
   {
      await ReturnThePoolsAsync();
      await _service.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   [PCT] public void its_first_reservation_with_the_thread_pool_exhausted_from_its_creation_on_is_given_a_database_of_the_services_pool() =>
      Instance.DatabaseNamed(ExhaustedThreadPool.RunDumpingTheProcessOnTimeout(() => ConnectionStringOfTheDatabaseLent(NewPool(), "reserved with the thread pool exhausted"), PatienceForReservingAndResettingADatabase))
              .Must().Satisfy(it => it.StartsWith($"{PoolName}_", StringComparison.Ordinal));
}
