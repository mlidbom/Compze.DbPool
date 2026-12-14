using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Instances;
using Compze.DbPool.ServiceClient._internal;

namespace Compze.DbPool.Service._private.Snapshots;

///<summary>An <see cref="OwnedSqlInstance"/> at the moment of a <see cref="DbPoolServiceSnapshot"/>: whether the service owns it, the databases<br/>
/// of its pool there and the pools open, as the instance's work had them between two of its steps, and its <see cref="LendingTally"/>.</summary>
sealed class SqlInstanceSnapshot
{
   public required SqlEngine Engine { get; init; }

   ///<summary>The instance as the service's log names it: its engine and <see cref="Address"/>, such as <c>PostgreSQL at localhost:5432</c>.</summary>
   public required string Server { get; init; }

   ///<summary>Where the service reaches the instance: see <see cref="ServedSqlInstance.Address"/>. Null from a service of 0.28.1-alpha or<br/>
   /// earlier, which hasn't it.</summary>
   public string? Address { get; init; }

   ///<summary>How the instance's commits wait for the disk, as the service last read it: null before the service first owned it, and from a<br/>
   /// service of 0.34.0-alpha or earlier, which hasn't it.</summary>
   public ServerCommitDurability? ServerCommitDurability { get; init; }

   ///<summary>Why the service doesn't own the instance, or null when it does: it lends nothing there until it does.</summary>
   public required string? WhyNotOwned { get; init; }

   ///<summary>Each database of the pool the service knows on the instance: none while it doesn't own it.</summary>
   public required IReadOnlyList<DatabaseSnapshot> Databases { get; init; }

   ///<summary>The pools open at the instance: none while the service doesn't own it.</summary>
   public required IReadOnlyList<PoolSnapshot> Pools { get; init; }

   ///<summary>How many requests of pools wait at the instance, as for a database to be ready.</summary>
   public required int RequestsWaiting { get; init; }

   ///<summary>How the service lent the instance's databases in the last whole minute it tallied, or null before a minute has passed.</summary>
   public required LendingTallySnapshot? LastMinute { get; init; }

   internal bool IsOwned => WhyNotOwned is null;

   ///<summary>The databases lent, each reserved for a pool.</summary>
   internal IEnumerable<DatabaseSnapshot> Lent => Databases.Where(it => it.IsLent);

   ///<summary>The databases ready to lend.</summary>
   internal IEnumerable<DatabaseSnapshot> Free => Databases.Where(it => it.IsFree);

   ///<summary>The databases on their way to ready: being created, set up, checked, emptied or reset.</summary>
   internal IEnumerable<DatabaseSnapshot> BecomingReady => Databases.Where(it => it.IsBecomingReady);

   ///<summary>The databases never to be lent again, which the service drops once nothing is connected to them.</summary>
   internal IEnumerable<DatabaseSnapshot> Retired => Databases.Where(it => it.State == PoolDatabaseState.Retired);

   ///<summary>The engine as a person names it, such as <c>SQL Server</c>.</summary>
   internal string EngineName => Engine switch
   {
      SqlEngine.PostgreSql   => "PostgreSQL",
      SqlEngine.MySql        => "MySQL",
      SqlEngine.MicrosoftSql => "SQL Server",
      _                      => throw new ArgumentOutOfRangeException(nameof(Engine), Engine, "The DbPool service lends on three engines.")
   };
}
