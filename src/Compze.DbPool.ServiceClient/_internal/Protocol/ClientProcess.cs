using System.Diagnostics;
using System.Text.Json.Serialization;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>The process that opened a pool, as its client reports it to the service. Pools opened by the same process on the same machine<br/>
/// identify the same holder when the service describes who reserved its databases.</summary>
sealed class ClientProcess : IEquatable<ClientProcess>
{
   [JsonConstructor]
   internal ClientProcess(int id, string name, string machineName)
   {
      Id = id;
      Name = name;
      MachineName = machineName;
   }

   public int Id { get; }
   public string Name { get; }
   public string MachineName { get; }

   internal static ClientProcess Current { get; } = ReadCurrent();

   static ClientProcess ReadCurrent()
   {
      using var process = Process.GetCurrentProcess();
      return new(process.Id, process.ProcessName, Environment.MachineName);
   }

   public bool Equals(ClientProcess? other) => other != null && Id == other.Id && Name == other.Name && MachineName == other.MachineName;
   public override bool Equals(object? obj) => obj is ClientProcess other && Equals(other);
   public override int GetHashCode() => HashCode.Combine(Id, Name, MachineName);
   public override string ToString() => $"{Name} (process {Id} on {MachineName})";
}
