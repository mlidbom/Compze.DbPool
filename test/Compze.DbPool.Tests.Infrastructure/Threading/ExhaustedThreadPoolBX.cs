using Compze.DbPool.Tests.Infrastructure.Diagnostics;
using Compze.Threading;
using Compze.Threading.Testing;

namespace Compze.DbPool.Tests.Infrastructure.Threading;

///<summary>Runs of <see cref="ExhaustedThreadPool"/> as DbPool's specifications make them: with the evidence of why a call was late, where its<br/>
/// thread waited meanwhile, and on Linux only where synchronous socket I/O needs no thread-pool thread.</summary>
public static class ExhaustedThreadPoolBX
{
   const string InlineSocketCompletionsVariable = "DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS";

   extension(ExhaustedThreadPool)
   {
      ///<summary>Like <see cref="ExhaustedThreadPool.Run{TResult}"/>, except that when <paramref name="call"/> is late it writes a<br/>
      /// <see cref="TestProcessDump"/> while the thread pool is still exhausted, and the <see cref="TimeoutException"/>'s message says where the<br/>
      /// call's thread waited then. On Linux, it throws an <see cref="InvalidOperationException"/> unless the test process was started with<br/>
      /// inline socket completions.</summary>
      public static TResult RunDumpingTheProcessOnTimeout<TResult>(Func<TResult> call, WaitTimeout? timeout = null)
      {
         RequireInlineSocketCompletionsOnLinux();
         return ExhaustedThreadPool.Run(call, timeout, DumpTheProcess);
      }

      ///<summary>Like <see cref="RunDumpingTheProcessOnTimeout{TResult}"/>, for a call that returns nothing.</summary>
      public static void RunDumpingTheProcessOnTimeout(Action call, WaitTimeout? timeout = null)
      {
         RequireInlineSocketCompletionsOnLinux();
         ExhaustedThreadPool.Run(call, timeout, DumpTheProcess);
      }
   }

   static void RequireInlineSocketCompletionsOnLinux()
   {
      if(OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable(InlineSocketCompletionsVariable) != "1")
         throw new InvalidOperationException($"Run the WithAnExhaustedThreadPool specifications in a separate test process started with {InlineSocketCompletionsVariable}=1. "
                                           + $"On Linux, the synchronous I/O of a database server's driver can otherwise wait for one of the thread-pool threads that {nameof(ExhaustedThreadPool)} occupies.");
   }

   ///<summary>Writes the dump, and returns what reads the stack of <paramref name="callThread"/> from it. The stack can be read only once the<br/>
   /// pool is released: on Windows, ClrMD waits for a task while it reads a dump's threads, which never runs while the pool is exhausted.</summary>
   ///<remarks>The dump is deleted once read: at about a hundred megabytes for each late call, the dumps of a run with many would swamp the<br/>
   /// folder CI uploads.</remarks>
   static Func<string> DumpTheProcess(Thread callThread)
   {
      var dump = TestProcessDump.Write("a call late with the thread pool exhausted");
      return () =>
      {
         var stack = TestProcessDump.ManagedStackOfTheThreadIn(dump, callThread.ManagedThreadId);
         dump.Delete();
         return $"Where the call's thread waited:{Environment.NewLine}{stack}";
      };
   }
}
