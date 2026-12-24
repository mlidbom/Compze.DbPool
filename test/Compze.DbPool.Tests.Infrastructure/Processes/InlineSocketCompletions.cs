namespace Compze.DbPool.Tests.Infrastructure.Processes;

///<summary>The .NET runtime's setting that has a process on Linux complete its sockets' I/O on the thread that handles their events, in place of<br/>
/// on a thread-pool thread. A process reads it as it starts, from <see cref="EnvironmentVariable"/>.</summary>
public static class InlineSocketCompletions
{
   ///<summary>The environment variable that turns them on, when it is 1.</summary>
   public const string EnvironmentVariable = "DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS";

   static bool AreOn => Environment.GetEnvironmentVariable(EnvironmentVariable) == "1";

   ///<summary>Throws on Linux unless this process has them: a synchronous call to a database server can otherwise wait for a thread-pool thread<br/>
   /// there, which it never gets while the thread pool is exhausted.</summary>
   public static void RequireOnLinux()
   {
      if(OperatingSystem.IsLinux() && !AreOn)
         throw new InvalidOperationException($"Run the WithAnExhaustedThreadPool specifications in a separate test process started with {EnvironmentVariable}=1. "
                                           + "On Linux, synchronous database I/O can otherwise wait for one of the thread-pool threads that they occupy.");
   }
}
