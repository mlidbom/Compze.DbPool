using System.Text.Json.Serialization;
using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Snapshots;

///<summary>The answer to <see cref="TakeSnapshot"/>: the <see cref="DbPoolServiceSnapshot"/>, or why the service took none. A service of<br/>
/// DbPool 0.26.1-alpha and earlier, which knows no <see cref="TakeSnapshot"/>, refuses it as unreadable, which reads as such a refusal.</summary>
sealed class SnapshotTaken : AnswerOfTheDbPoolService
{
   [JsonConstructor]
   SnapshotTaken(DbPoolServiceSnapshot? snapshot = null, string? whyRefused = null) : base(whyRefused) => Snapshot = snapshot;

   internal static SnapshotTaken Of(DbPoolServiceSnapshot snapshot) => new(snapshot);

   ///<summary>The snapshot, or null when the service refused.</summary>
   public DbPoolServiceSnapshot? Snapshot { get; }
}
