namespace Compze.DbPool;

///<summary>Whether a commit to a pooled database returns before or after the server has it on disk: what a pool asks for, as<br/>
/// <c>IDbPool.MsSql(durability: CommitDurability.Full)</c> does, and its databases then all commit so.</summary>
///<remarks>A test server set up for speed commits without waiting for the disk, and a production server waits: a measurement of how fast<br/>
/// something commits, such as a performance test's, means little without saying which. A pool that asks for <see cref="Full"/> or<br/>
/// <see cref="Delayed"/> gets it on every engine, or its first reservation throws, naming the DbPool service and the server it lacks: it<br/>
/// never gets the other.</remarks>
public enum CommitDurability
{
   ///<summary>As the server is set up: the default.</summary>
   AsTheServerIs,

   ///<summary>Each commit returns once it is on disk, as production servers are set up.</summary>
   Full,

   ///<summary>A commit returns before it is on disk, and a crash may lose the last commits: for fast tests.</summary>
   Delayed
}
