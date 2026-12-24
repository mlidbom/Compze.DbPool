using System.Data.Common;
using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Threading;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Threading.Testing;
using Xunit;

#pragma warning disable IDE1006 //Reviewed OK: Test Naming Styles

namespace Compze.DbPool.Tests.WithAnExhaustedThreadPool;

///<summary>A connection of the database provider's own, to a database of the pool, which has opened and run a command asynchronously:<br/>
/// what Compze's asynchronous paths do with a connection that its synchronous paths may get from the provider's pool next. It is a<br/>
/// physical connection of its own, outside the provider's pool, so that nothing but this has used it.</summary>
[Collection(nameof(NonParallelCollection))]
public class A_provider_connection_that_has_run_a_command_asynchronously : DbPoolTestBase
{
   const int SynchronousCommands = 200;

   DbConnection? _connection;

   protected override async Task InitializeAsyncInternal()
   {
      await base.InitializeAsyncInternal();
      _connection = await DatabaseOutsideTheProvidersPool("a connection that has run a command asynchronously").OpenConnectionAsync(TestContext.Current.CancellationToken);
      await using var command = _connection.CreateCommand();
      command.CommandText = "select 'asynchronously'";
      await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);
   }

   protected override void DisposeInternal()
   {
      _connection?.Dispose();
      base.DisposeInternal();
   }

   ///<remarks>On a thread-pool thread, since the test may have resumed on the thread that handles the sockets' events, which must be free to<br/>
   /// receive the commands' replies.</remarks>
   [PCT] public async Task it_runs_two_hundred_synchronous_commands_one_after_the_other()
   {
      var results = await Task.Run(() => ExhaustedThreadPool.RunDumpingTheProcessOnTimeout(() => ResultsOfSynchronousCommandsOneAfterTheOther(_connection!, SynchronousCommands)),
                                   TestContext.Current.CancellationToken);
      results.Must().Satisfy(it => it.Count == SynchronousCommands && it.All(result => "synchronously".Equals(result)));
   }
}
