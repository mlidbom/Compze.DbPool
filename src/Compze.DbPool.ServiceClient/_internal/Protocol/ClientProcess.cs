using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>The process that opened a pool, as its client reports it to the service. Pools opened by the same process on the same machine<br/>
/// identify the same holder when the service describes who reserved its databases.</summary>
sealed class ClientProcess : IEquatable<ClientProcess>
{
   ///<remarks><paramref name="runsOnWindows"/> has a default, so that the process of a client through 0.27.0-alpha, which hasn't the property,<br/>
   /// is read, as one that doesn't say it runs on Windows: the wire refuses a message that lacks a parameter with none.</remarks>
   [JsonConstructor]
   internal ClientProcess(int id, string name, string machineName, bool runsOnWindows = false)
   {
      Id = id;
      Name = name;
      MachineName = machineName;
      RunsOnWindows = runsOnWindows;
   }

   public int Id { get; }
   public string Name { get; }
   public string MachineName { get; }

   ///<summary>Whether the process runs on Windows: on the service's own machine, such a process may log in to SQL Server as its Windows<br/>
   /// account. False from a client through 0.27.0-alpha, which doesn't say.</summary>
   public bool RunsOnWindows { get; }

   internal static ClientProcess Current { get; } = ReadCurrent();

   static ClientProcess ReadCurrent()
   {
      using var process = Process.GetCurrentProcess();
      return new(process.Id, process.ProcessName, Environment.MachineName, OperatingSystem.IsWindows());
   }

   public bool Equals(ClientProcess? other) => other != null && Id == other.Id && Name == other.Name && MachineName == other.MachineName;
   public override bool Equals(object? obj) => obj is ClientProcess other && Equals(other);
   public override int GetHashCode() => HashCode.Combine(Id, Name, MachineName);
   public override string ToString() => $"{Name} (process {Id} on {MachineName})";
}
