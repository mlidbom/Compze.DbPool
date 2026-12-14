using System.Text.Json.Serialization;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>The answer to <see cref="OpenPool"/>: that the pool is open, and how its databases commit, or why the service opened none.</summary>
sealed class PoolOpened : AnswerOfTheDbPoolService
{
   ///<remarks><paramref name="durability"/> has a default, so that the answer of a service through 0.34.0-alpha, which hasn't the property,<br/>
   /// is read, as null: the wire refuses a message that lacks a parameter with none.</remarks>
   [JsonConstructor]
   PoolOpened(string? whyRefused, CommitDurability? durability = null) : base(whyRefused) => Durability = durability;

   internal static PoolOpened Opened(CommitDurability durability) => new(whyRefused: null, durability);

   ///<summary>Why the service opened no pool: the instance asked for isn't configured or isn't owned at the moment.</summary>
   internal static PoolOpened Refused(string whyRefused) => new(whyRefused);

   ///<summary>How the pool's databases commit, as its <see cref="RequestOfAPool.Durability"/> asked: what the service confirms it lends them<br/>
   /// with. Null from a service through 0.34.0-alpha, which can't choose it, and lends every pool's databases as their server commits.</summary>
   public CommitDurability? Durability { get; }
}
