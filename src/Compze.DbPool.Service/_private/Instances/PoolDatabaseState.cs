namespace Compze.DbPool.Service._private.Instances;

///<summary>Where a <see cref="PoolDatabase"/> is in its life: <c>Ready → Reserved → NeedsReset → BeingReset → Ready</c> for an empty one, and<br/>
/// <c>Ready → Reserved → BeingChecked → NeedsEmptying → BeingEmptied → Ready</c> for one set up with tables, whose catalog is compared with the<br/>
/// one it had right after its set-up as its pool returns it: <c>NeedsReset</c> in place of <c>NeedsEmptying</c> when they differ. A database being<br/>
/// created, or set up for a reservation that waits, is <c>Preparing</c>: it is reserved for that reservation once it is done, or for the one<br/>
/// that took its preparation over, after the first was lent another or refused. When neither waits any longer, it is <c>Ready</c>.<br/>
/// <c>NeedsReset</c> is also the first state of one an earlier ownership of the instance left. A database whose reservation expired, or whose<br/>
/// reset, check or creation failed, is <c>Retired</c>: the ownership never lends it again, and drops it once no connection to it is open.</summary>
enum PoolDatabaseState
{
   Ready,
   Reserved,
   BeingChecked,
   NeedsReset,
   BeingReset,
   NeedsEmptying,
   BeingEmptied,
   Preparing,
   Retired
}
