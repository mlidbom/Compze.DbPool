using System.Diagnostics;
using Compze.DbPool.Service.InternalSpecifications.AsAChildProcess;
using Compze.DbPool.Tests.Infrastructure.Processes;

namespace Compze.DbPool.Service.InternalSpecifications.Status;

///<summary>A command of the DbPool service's program, run to its end in a child process, as a person runs <c>compze-dbpool-service &lt;command&gt;</c>:<br/>
/// through the program the specifications run the service with (<see cref="ServiceAsAChildProcess.TheServicesProgram"/>). It keeps what the<br/>
/// command printed, and its exit code.</summary>
sealed class CommandOfTheServicesProgram
{
   static readonly TimeSpan PatienceWithTheCommand = TimeSpan.FromMinutes(1);

   CommandOfTheServicesProgram(int exitCode, string standardOutput, string standardError)
   {
      ExitCode = exitCode;
      StandardOutput = standardOutput;
      StandardError = standardError;
   }

   internal int ExitCode { get; }
   internal string StandardOutput { get; }
   internal string StandardError { get; }

   ///<summary>The lines of <see cref="StandardOutput"/>.</summary>
   internal IReadOnlyList<string> LinesPrinted => StandardOutput.Split(Environment.NewLine);

   ///<summary>Runs the command <paramref name="arguments"/> name, for the pool <paramref name="poolName"/>, and waits for it to end.</summary>
   internal static async Task<CommandOfTheServicesProgram> RunAsync(string poolName, params IReadOnlyList<string> arguments)
   {
      var startInfo = new ProcessStartInfo(ServiceAsAChildProcess.TheDotnetHost)
      {
         RedirectStandardOutput = true,
         RedirectStandardError = true,
         UseShellExecute = false,
         CreateNoWindow = true
      };
      foreach(var argument in new[] { ServiceAsAChildProcess.TheServicesProgram(), poolName }.Concat(arguments)) startInfo.ArgumentList.Add(argument);
      using var process = ChildServiceProcess.Start(startInfo);
      using var patience = new CancellationTokenSource(PatienceWithTheCommand);
      var standardOutput = process.StandardOutput.ReadToEndAsync(patience.Token);
      var standardError = process.StandardError.ReadToEndAsync(patience.Token);
      try
      {
         await process.WaitForExitAsync(patience.Token);
      }
      catch(OperationCanceledException) when(patience.IsCancellationRequested)
      {
         process.Kill(entireProcessTree: true);
         throw new TimeoutException($"The command {string.Join(' ', arguments)} of the service's program didn't end within {PatienceWithTheCommand}.");
      }

      return new CommandOfTheServicesProgram(process.ExitCode, await standardOutput, await standardError);
   }
}
