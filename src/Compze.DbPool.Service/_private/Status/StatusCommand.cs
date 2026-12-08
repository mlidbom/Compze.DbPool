using System.Net.Sockets;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Status;

///<summary>The <c>status</c> command: asks a running DbPool service, on this machine or another, for a snapshot of what it is doing, over<br/>
/// the service's own protocol (<see cref="TakeSnapshot"/>), and prints it as a <see cref="StatusReport"/>, or as JSON with <c>--json</c>.</summary>
sealed class StatusCommand
{
   ///<summary>How long the command waits for the service to accept its connection.</summary>
   static readonly TimeSpan PatienceWithTheConnect = TimeSpan.FromSeconds(10);

   const string JsonOption = "--json";

   ///<summary>The address of the service to ask, as the command line names it: see <see cref="DbPoolServiceAddress.Parse"/>.</summary>
   readonly string _service;

   ///<summary>Whether the command prints the snapshot as JSON (<see cref="DbPoolServiceSnapshot.WriteAsJson"/>), as <c>--json</c> asks, rather<br/>
   /// than as text for a person (<see cref="StatusReport.WriteAsText"/>).</summary>
   readonly bool _printsJson;

   StatusCommand(string service, bool printsJson)
   {
      _service = service;
      _printsJson = printsJson;
   }

   internal const string Usage = """
                                   status [--service <host:port>] [--json]
                                       Shows what a running DbPool service is doing: its configuration; for each SQL instance, the databases there,
                                       those lent and those free; who holds each database lent, and since when; the pools open; and how it lent its
                                       databases in the last minute. Asks the service on this machine, at 127.0.0.1:7531, unless --service names
                                       another, such as threadripper:7531.
                                       --json prints the same as JSON, for a program to read: the service's snapshot, as the service's README
                                       describes it. It holds no credentials.
                                 """;

   ///<summary>The command that <paramref name="options"/>, what follows <c>status</c> on the command line, describe, or null when they are no<br/>
   /// options of it.</summary>
   internal static StatusCommand? Parse(IReadOnlyList<string> options) => options switch
   {
      []                                     => new StatusCommand(TheServiceOnThisMachine, printsJson: false),
      [JsonOption]                           => new StatusCommand(TheServiceOnThisMachine, printsJson: true),
      ["--service", var service]             => new StatusCommand(service, printsJson: false),
      ["--service", var service, JsonOption] => new StatusCommand(service, printsJson: true),
      [JsonOption, "--service", var service] => new StatusCommand(service, printsJson: true),
      _                                      => null
   };

   static string TheServiceOnThisMachine => DbPoolServiceAddress.OnThisMachine.ToString();

   ///<summary>Prints the service's status: returns the exit code of the program, 0 when it did, 1 when no service of this version answered.</summary>
   internal async Task<int> RunAsync()
   {
      DbPoolServiceAddress service;
      try
      {
         service = DbPoolServiceAddress.Parse(_service);
      }
      catch(ArgumentException notAnAddress)
      {
         await Console.Error.WriteLineAsync(notAnAddress.Message).caf();
         return 1;
      }

      SnapshotTaken answer;
      try
      {
         answer = await AskAsync(service).caf();
      }
#pragma warning disable CA1031 // Where the command surfaces its failure: whatever kept the service from answering is what it prints, and the exit code tells it failed.
      catch(Exception noAnswer)
#pragma warning restore CA1031
      {
         await Console.Error.WriteLineAsync($"No DbPool service answered at {service}: {noAnswer.GetType().Name}: {noAnswer.Message}").caf();
         return 1;
      }

      if(answer.WhyRefused is {} why)
      {
         await Console.Error.WriteLineAsync($"The DbPool service at {service} took no snapshot. A service of DbPool 0.26.1-alpha or earlier takes none. It said: {why}").caf();
         return 1;
      }

      var snapshot = answer.Snapshot ?? throw new InvalidOperationException($"The DbPool service at {service} answered with neither a snapshot nor a refusal.");
      if(_printsJson) snapshot.WriteAsJson(Console.Out);
      else new StatusReport(snapshot).WriteAsText(Console.Out);
      return 0;
   }

   ///<summary>Asks the service at <paramref name="service"/> for a snapshot, on a connection of its own, as a pool makes a request.</summary>
   static async Task<SnapshotTaken> AskAsync(DbPoolServiceAddress service)
   {
      using var connection = new TcpClient();
      using(var patienceWithTheConnect = new CancellationTokenSource(PatienceWithTheConnect))
         await connection.ConnectAsync(service.Host, service.Port, patienceWithTheConnect.Token).caf();
      using var patienceWithTheAnswer = new CancellationTokenSource(DbPoolServiceWire.PatienceForAnAnswer);
      var wire = new DbPoolServiceWire(connection.GetStream());
      await wire.WriteAsync(new TakeSnapshot(), patienceWithTheAnswer.Token).caf();
      return await wire.ReadAnswerAsync<SnapshotTaken>(patienceWithTheAnswer.Token).caf();
   }
}
