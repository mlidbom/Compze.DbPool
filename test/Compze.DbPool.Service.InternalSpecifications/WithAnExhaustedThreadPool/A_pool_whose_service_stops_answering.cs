using System.Diagnostics;
using Compze.DbPool.Service.InternalSpecifications.AsAChildProcess;
using Compze.DbPool.Service.InternalSpecifications.Network;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Threading;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Threading;
using Compze.Threading.Testing;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.DbPool.Service.InternalSpecifications.WithAnExhaustedThreadPool;

///<summary>A pool whose process has found its DbPool service, which runs as a child process, through a proxy that then stops answering, as a<br/>
/// service that hangs: connections to it are made, and wait unanswered. A new pool's first reservation, made with the thread pool<br/>
/// exhausted, ends once the service has given no answer for the 45 seconds a pool waits for one, saying that its request got none, and not<br/>
/// how to start a service, which runs: the socket's own receive timeout ends the wait, which needs no thread-pool thread to fire.</summary>
public class A_pool_whose_service_stops_answering : DbPoolServiceSpecification
{
   static readonly TimeSpan PatienceForAnAnswer = TimeSpan.FromSeconds(45);

   ServiceAsAChildProcess? _service;
   AProxyInFrontOfTheService? _proxy;

   ///<summary>Starts the service as a child process only, as <see cref="A_pool_reserving_from_a_service_in_another_process"/> does: a<br/>
   /// service of this process's own would serve on the thread pool the specification exhausts, and on Linux, where this process's socket<br/>
   /// completions run inline, MySqlConnector deadlocks a service in it.</summary>
   protected override async Task InitializeAsyncInternal()
   {
      _service = await ServiceAsAChildProcess.StartAsync(PoolName, Instance.ConfigurationFileOwningOnlyThis());
      _proxy = new AProxyInFrontOfTheService(_service.Address);
      PointThePoolsAt(_proxy.Address);
      await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "reserved as the process finds the service");
      await _proxy.StopsAnsweringAsync();
   }

   protected override async Task DisposeAsyncInternal()
   {
      _proxy?.AnswersAgain();
      await ReturnThePoolsAsync();
      if(_proxy != null) await _proxy.DisposeAsync();
      if(_service != null) await _service.DisposeAsync();
      await base.DisposeAsyncInternal();
   }

   [PCT] public void a_new_pools_first_reservation_with_the_thread_pool_exhausted_ends_once_no_answer_came_for_45_seconds_saying_that_its_request_got_none_and_not_how_to_start_a_service() =>
      HowTheReservationEnded().Must().Satisfy(it => it.Message.Contains("has given no answer for", StringComparison.Ordinal)
                                                   && it.Message.Contains("was made and the request sent, but no answer came within 45 seconds", StringComparison.Ordinal)
                                                   && !it.Message.Contains("compze-dbpool-service run", StringComparison.Ordinal)
                                                   && it.Took >= PatienceForAnAnswer - TimeSpan.FromMilliseconds(100)
                                                   && it.Took < PatienceForAnAnswer + TimeSpan.FromSeconds(5));

   ReservationEnded HowTheReservationEnded()
   {
      var pool = NewPool();
      var stopwatch = Stopwatch.StartNew();
      return ExhaustedThreadPool.RunDumpingTheProcessOnTimeout(() =>
      {
         try
         {
            ConnectionStringOfTheDatabaseLent(pool, "reserved once the service stopped answering");
            return new ReservationEnded("It was given a database.", stopwatch.Elapsed);
         }
#pragma warning disable CA1031 // What the reservation threw is what the specification asserts on.
         catch(Exception thrown)
#pragma warning restore CA1031
         {
            return new ReservationEnded(thrown.Message, stopwatch.Elapsed);
         }
      }, new WaitTimeout(PatienceForAnAnswer + TimeSpan.FromSeconds(30)));
   }

   ///<summary>What the reservation ended with, and how long after it started.</summary>
   sealed class ReservationEnded
   {
      internal ReservationEnded(string message, TimeSpan took)
      {
         Message = message;
         Took = took;
      }

      public string Message { get; }
      public TimeSpan Took { get; }
   }
}
