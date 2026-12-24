using System.Diagnostics;

namespace Compze.DbPool.Tests.Infrastructure.Processes;

///<summary>A service a specification starts in a separate process, such as a DbPool service, endpoint host or registry server.</summary>
public static class ChildServiceProcess
{
   ///<summary>Starts the service without <see cref="InlineSocketCompletions"/>, which a Linux specification that exhausts its client's thread<br/>
   /// pool has for that client. In the service, a driver's synchronous socket read on the socket event thread can wait for the very<br/>
   /// thread performing the read. This occurred in MySqlConnector during shutdown.</summary>
   ///<remarks>In Linux CI run 47288628887 the child stopped in <c>MySqlConnector.ServerSession.FinishQuerying</c>, reading from<br/>
   /// <see cref="System.Net.Security.SslStream"/> on the socket event loop that had to complete the read.</remarks>
   public static Process Start(ProcessStartInfo startInfo)
   {
      // The client-side setting and the measurements are in test/Compze.DbPool.Tests/WithAnExhaustedThreadPool/README.md.
      startInfo.Environment.Remove(InlineSocketCompletions.EnvironmentVariable);
      return Process.Start(startInfo)!;
   }
}
