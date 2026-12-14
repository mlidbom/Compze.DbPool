using System.Text.Json.Serialization;

namespace Compze.DbPool.Service._private.Engines;

///<summary>How the commits of a SQL instance wait for the disk, as the service last read it from the server: as the server is set up, and<br/>
/// whether a pool may choose otherwise there. A SQL Server database, and a PostgreSQL session, commit as the service sets them for each<br/>
/// pool. A MySQL server sets it for every database on it, as does a PostgreSQL server that runs with <c>fsync</c> off, whose commits never<br/>
/// wait for the disk.</summary>
sealed class ServerCommitDurability
{
   //review-naming: ServerCommitDurability, its AsTheServerIs and APoolMayChoose, chosen by Claude, 2026-12-14.

   [JsonConstructor]
   internal ServerCommitDurability(CommitDurability asTheServerIs, bool aPoolMayChoose, string settings)
   {
      if(asTheServerIs == CommitDurability.Fastest) throw new ArgumentOutOfRangeException(nameof(asTheServerIs), asTheServerIs, "A server commits Full or Delayed.");
      AsTheServerIs = asTheServerIs;
      APoolMayChoose = aPoolMayChoose;
      Settings = settings;
   }

   ///<summary>How a commit waits as the server is set up: <see cref="CommitDurability.Full"/> or <see cref="CommitDurability.Delayed"/>.</summary>
   public CommitDurability AsTheServerIs { get; }

   ///<summary>Whether a pool's databases commit as the pool asks: else every database commits <see cref="AsTheServerIs"/>.</summary>
   public bool APoolMayChoose { get; }

   ///<summary>The server's settings that decide it, as read, such as <c>innodb_flush_log_at_trx_commit = 2, sync_binlog = 0</c>.</summary>
   public string Settings { get; }

   ///<summary>Whether the databases of a pool that asks for <paramref name="asked"/> commit so here. Every server honors<br/>
   /// <see cref="CommitDurability.Fastest"/>, with what <see cref="GivenTo"/> says.</summary>
   internal bool Honors(CommitDurability asked) => asked == CommitDurability.Fastest || APoolMayChoose || asked == AsTheServerIs;

   ///<summary>How the databases of a pool that asks for <paramref name="asked"/> commit here: <see cref="CommitDurability.Fastest"/> is<br/>
   /// <see cref="CommitDurability.Delayed"/> where a pool may choose, else as the server is.</summary>
   internal CommitDurability GivenTo(CommitDurability asked) => asked == CommitDurability.Fastest
                                                                   ? APoolMayChoose ? CommitDurability.Delayed : AsTheServerIs
                                                                   : asked;

   ///<summary>In a few words, for a column of the service's status: such as <c>Delayed, or as a pool asks</c>.</summary>
   internal string Briefly => APoolMayChoose ? $"{AsTheServerIs}, or as a pool asks" : $"{AsTheServerIs}, for every pool";

   public override string ToString() => APoolMayChoose
                                           ? $"commits {AsTheServerIs} as its server is set up ({Settings}), and as each pool asks"
                                           : $"commits {AsTheServerIs} for every pool, as its server is set up ({Settings})";
}
