using System.Text.Json.Serialization;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>Asks the DbPool service for a snapshot of its state: its configuration, the databases of each SQL instance it owns, who holds those<br/>
/// it lent, the pools open, and how it lent them in the last minute. Only the service's own <c>status</c> command asks for one, and the<br/>
/// service's package alone knows the answer: no pool does.</summary>
///<remarks>A service of DbPool 0.26.1-alpha and earlier knows no such request, and refuses it as unreadable (<see cref="UnreadableRequestRefused"/>).</remarks>
sealed class TakeSnapshot : DbPoolServiceRequest
{
   [JsonConstructor]
   internal TakeSnapshot() {}
}
