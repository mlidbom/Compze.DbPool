using System.Data.Common;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Threading;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Threading.Testing;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.DbPool.Tests.WithAnExhaustedThreadPool;

///<summary>A connection of the database provider's own, to a database of the pool, which has opened and run a command synchronously only:<br/>
/// what a synchronous path would get from a pool of synchronous callers' own. A physical connection of its own, outside the provider's<br/>
/// pool, as <see cref="A_provider_connection_that_has_run_a_command_asynchronously"/>'s is.</summary>
[Collection(nameof(NonParallelCollection))]
public class A_provider_connection_that_has_only_run_commands_synchronously : DbPoolTestBase
{
   const int SynchronousCommands = 200;

   readonly DbConnection _connection;

   public A_provider_connection_that_has_only_run_commands_synchronously()
   {
      _connection = DatabaseOutsideTheProvidersPool("a connection that has only run commands synchronously").OpenConnection();
      ResultsOfSynchronousCommandsOneAfterTheOther(_connection, 1);
   }

   protected override void DisposeInternal()
   {
      _connection.Dispose();
      base.DisposeInternal();
   }

   [PCT] public void it_runs_two_hundred_synchronous_commands_one_after_the_other()
   {
      ExhaustedThreadPool.RunDumpingTheProcessOnTimeout(() => ResultsOfSynchronousCommandsOneAfterTheOther(_connection, SynchronousCommands))
                         .Must().Satisfy(results => results.Count == SynchronousCommands && results.All(it => "synchronously".Equals(it)));
   }
}
