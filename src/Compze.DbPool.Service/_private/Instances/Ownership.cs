using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using Compze.DbPool.Service._private.Snapshots;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Instances;

///<summary>The service's ownership of a SQL instance, for as long as it holds the lock: the ownership connection, which holds the lock, and<br/>
/// the pools and databases of the ownership, which the service keeps in memory only. A new ownership knows nothing of an earlier one's<br/>
/// reservations: it resets each database of the pool it finds, and lends it again once empty.</summary>
sealed class Ownership : IAsyncDisposable
{
   readonly DbConnection _ownershipConnection;

   ///<summary>The last check that the lock is held, under way or ended: the ownership connection runs one statement at a time, and ends only once<br/>
   /// none runs.</summary>
   Task _checkOfTheLock = Task.CompletedTask;
   readonly string _poolName;
   readonly Dictionary<Guid, Pool> _pools = [];
   readonly Dictionary<long, PoolDatabase> _databases = [];
   long _lastDatabaseId;

   Ownership(DbConnection ownershipConnection, int epoch, string poolName)
   {
      _ownershipConnection = ownershipConnection;
      Epoch = epoch;
      _poolName = poolName;
   }

   ///<summary>The ownership the service has taken through <paramref name="ownershipConnection"/>, which holds the lock: it takes in, as needing<br/>
   /// a reset, each of <paramref name="namesOfTheInstancesDatabases"/> named as the pool's databases are, and gives the databases it creates<br/>
   /// ids after theirs.</summary>
   internal static Ownership TakenOver(DbConnection ownershipConnection, int epoch, string poolName, IReadOnlyList<string> namesOfTheInstancesDatabases)
   {
      var ownership = new Ownership(ownershipConnection, epoch, poolName);
      var namedAsThePoolsDatabasesAre = new Regex($"^{Regex.Escape(poolName)}_(?<id>[0-9]{{6,18}})$");
      foreach(var name in namesOfTheInstancesDatabases)
         if(namedAsThePoolsDatabasesAre.Match(name) is { Success: true } match)
            ownership.TakeIn(PoolDatabase.Found(long.Parse(match.Groups["id"].Value, CultureInfo.InvariantCulture), name));
      return ownership;
   }

   ///<summary>Which ownership of the instance by this service this is: it grows with each attempt to take the lock, so that the outcome of work<br/>
   /// begun under an ownership that has ended is told apart, and ignored.</summary>
   internal int Epoch { get; }

   internal IEnumerable<PoolDatabase> Databases => _databases.Values;

   internal IEnumerable<Pool> Pools => _pools.Values;

   internal Pool? PoolWithId(Guid poolId) => _pools.GetValueOrDefault(poolId);

   ///<summary>The pool with the id <paramref name="poolId"/>, unless its return has come: see <see cref="Pool.IsBeingReturned"/>.</summary>
   internal Pool? PoolNotBeingReturnedWithId(Guid poolId) => PoolWithId(poolId) is { IsBeingReturned: false } pool ? pool : null;

   ///<summary>The open pool with the id <paramref name="poolId"/>, as a database reserved for it has: one that isn't open is a bug.</summary>
   internal Pool ThePoolWithId(Guid poolId) => PoolWithId(poolId) ?? throw new InvalidOperationException($"The service has no pool open with the id {poolId}.");

   internal PoolDatabase? DatabaseWithId(long id) => _databases.GetValueOrDefault(id);

   ///<summary>The database with the id <paramref name="id"/>, which the service owns: one it doesn't own is a bug.</summary>
   internal PoolDatabase TheDatabaseWithId(long id) => DatabaseWithId(id) ?? throw new InvalidOperationException($"The service owns no database with the id {id}.");

   internal PoolDatabase? DatabaseReservedFor(Guid poolId, string reservationName) => Databases.FirstOrDefault(it => it.IsReservedFor(poolId, reservationName));

   internal IReadOnlyList<PoolDatabase> DatabasesReservedFor(Pool pool) => [..Databases.Where(it => it.State == PoolDatabaseState.Reserved && it.PoolId == pool.Id)];

   ///<summary>How many databases are reserved and who holds them when a reservation times out. Names the largest holders individually,<br/>
   /// and counts pools whose client didn't identify its process separately.</summary>
   internal string DescribeDatabaseAvailability(int maximumNumberOfDatabases)
   {
      const int mostProcessesToName = 3;
      var holders = Databases.Where(it => it.State == PoolDatabaseState.Reserved)
                             .Select(it => ThePoolWithId(it.PoolId!.Value))
                             .GroupBy(it => it.OpenedBy)
                             .Select(it => new { Process = it.Key, Databases = it.Count(), Pools = it.Distinct().Count() })
                             .ToList();
      var reserved = holders.Sum(it => it.Databases);
      var description = new List<string> { $"{reserved} {(reserved == 1 ? "database was" : "databases were")} reserved out of a maximum of {maximumNumberOfDatabases}." };

      var known = holders.Where(it => it.Process != null).OrderByDescending(it => it.Databases).ToList();
      foreach(var holder in known.Take(mostProcessesToName))
         description.Add($"{holder.Process} holds {Counts(holder.Databases, holder.Pools)}.");
      var others = known.Skip(mostProcessesToName).ToList();
      if(others.Count > 0)
         description.Add($"{others.Count} other {(others.Count == 1 ? "process holds" : "processes hold")} {Counts(others.Sum(it => it.Databases), others.Sum(it => it.Pools))}.");
      if(holders.Find(it => it.Process == null) is {} unidentified)
         description.Add($"Clients that didn't identify their process hold {Counts(unidentified.Databases, unidentified.Pools)}.");
      if(reserved < maximumNumberOfDatabases)
         description.Add(DescribeUnreservedDatabases(maximumNumberOfDatabases));
      return string.Join(" ", description);

      static string Counts(int databases, int pools) => $"{databases} in {pools} {(pools == 1 ? "pool" : "pools")}";
   }

   ///<summary>What the service knows at the deadline about the databases it could lend besides the reserved ones. The maximum can<br/>
   /// leave room for databases the service hasn't yet started creating.</summary>
   string DescribeUnreservedDatabases(int maximumNumberOfDatabases)
   {
      var counts = Databases.Where(it => it.IsInService && it.State != PoolDatabaseState.Reserved)
                            .CountBy(it => it.State)
                            .Select(it => $"{it.Value} {DescriptionOf(it.Key)}")
                            .ToList();
      var notYetCreated = maximumNumberOfDatabases - NumberOfDatabasesInService;
      if(notYetCreated > 0) counts.Add($"{notYetCreated} not yet created");
      return $"At the deadline the service counted {string.Join(", ", counts)}.";

      static string DescriptionOf(PoolDatabaseState state) => state switch
      {
         PoolDatabaseState.Preparing     => "being created or set up",
         PoolDatabaseState.BeingChecked  => "being checked after return",
         PoolDatabaseState.NeedsEmptying => "waiting to be emptied",
         PoolDatabaseState.BeingEmptied  => "being emptied",
         PoolDatabaseState.NeedsReset    => "waiting to be reset",
         PoolDatabaseState.BeingReset    => "being reset",
         PoolDatabaseState.Ready         => "ready to lend",
         _ => throw new ArgumentOutOfRangeException(nameof(state), state, "Expected an unreserved database in service.")
      };
   }

   ///<summary>Each database of the ownership, in the order the service created or found them, as a snapshot of the service shows it.</summary>
   internal IReadOnlyList<DatabaseSnapshot> SnapshotOfTheDatabases() => [..Databases.OrderBy(it => it.Id).Select(it => it.Snapshot(this))];

   ///<summary>Each pool open, in the order they opened, as a snapshot of the service shows it.</summary>
   internal IReadOnlyList<PoolSnapshot> SnapshotOfThePools() => [..Pools.OrderBy(it => it.OpenedAt).Select(pool => pool.Snapshot(databasesHeld: DatabasesReservedFor(pool).Count))];

   ///<summary>The databases reserved for <paramref name="pool"/> that a pool still open joined: see <see cref="Pool.Join"/>.</summary>
   internal IReadOnlyList<PoolDatabase> JoinedDatabasesReservedFor(Pool pool) => [..DatabasesReservedFor(pool).Where(database => Pools.Any(it => it.HasJoined(database)))];

   ///<summary>Whether the process of a pool still open may use <paramref name="reserved"/> as that pool joined a reservation of it: see<br/>
   /// <see cref="Pool.MayUseAsItJoined"/>.</summary>
   internal bool MayBeUsedByAnOpenPoolThatJoined(PoolDatabase reserved) => Pools.Any(it => it.MayUseAsItJoined(reserved));

   ///<summary>The databases reserved for other pools that the process of <paramref name="pool"/> may use, as the pool joined a reservation of them:<br/>
   /// see <see cref="Pool.MayUseAsItJoined"/>.</summary>
   internal IReadOnlyList<PoolDatabase> DatabasesOfOthersUsedBy(Pool pool) => [..Databases.Where(it => it.State == PoolDatabaseState.Reserved && pool.MayUseAsItJoined(it))];

   ///<summary>The reserved databases whose reservation ended with their pool not returned: a pool whose return has come, and waits, held its<br/>
   /// databases only until then.</summary>
   internal IReadOnlyList<PoolDatabase> DatabasesHeldPastTheirReservations() =>
      [..Databases.Where(it => it.State == PoolDatabaseState.Reserved && ThePoolWithId(it.PoolId!.Value) is { IsBeingReturned: false } pool && pool.HeldPastItsReservation(it))];

   ///<summary>A ready database set up with <paramref name="schema"/>, itself set to commit with <paramref name="durability"/>, the one reserved<br/>
   /// last, whose files and the server's caches are most likely warm.</summary>
   internal PoolDatabase? ReadyDatabaseSetUpAsAskedFor(Schema schema, CommitDurability? durability) =>
      ReadyDatabaseReservedLast(Databases.Where(it => it.SetUp.IsAsAskedFor(schema, durability)));

   ///<summary><see cref="ReadyDatabaseSetUpAsAskedFor(Schema,CommitDurability?)"/>, among those named <paramref name="namedAnyOf"/>.</summary>
   internal PoolDatabase? ReadyDatabaseSetUpAsAskedFor(Schema schema, CommitDurability? durability, IReadOnlySet<string> namedAnyOf) =>
      ReadyDatabaseReservedLast(Databases.Where(it => namedAnyOf.Contains(it.Name) && it.SetUp.IsAsAskedFor(schema, durability)));

   ///<summary>A ready database set up with <paramref name="schema"/>, whatever commit durability it is set to, the one reserved last.</summary>
   internal PoolDatabase? ReadyDatabaseSetUpWith(Schema schema) => ReadyDatabaseReservedLast(Databases.Where(it => it.SetUp.Schema.IsTheSameAs(schema)));

   ///<summary><see cref="ReadyDatabaseSetUpWith(Schema)"/>, among those named <paramref name="namedAnyOf"/>.</summary>
   internal PoolDatabase? ReadyDatabaseSetUpWith(Schema schema, IReadOnlySet<string> namedAnyOf) =>
      ReadyDatabaseReservedLast(Databases.Where(it => namedAnyOf.Contains(it.Name) && it.SetUp.Schema.IsTheSameAs(schema)));

   ///<summary>Whether any of the databases named <paramref name="namedAnyOf"/> is on its way back to ready with <paramref name="schema"/>: see<br/>
   /// <see cref="PoolDatabase.WillBeReadyWith"/>.</summary>
   internal bool AnyWillBeReadyWith(Schema schema, IReadOnlySet<string> namedAnyOf) =>
      namedAnyOf.Count != 0 && Databases.Any(it => namedAnyOf.Contains(it.Name) && it.WillBeReadyWith(schema));

   ///<summary>A ready database, the one reserved last.</summary>
   internal PoolDatabase? ReadyDatabaseReservedLast() => ReadyDatabaseReservedLast(Databases);

   ///<summary>A ready database among those named <paramref name="namedAnyOf"/>, the one reserved last.</summary>
   internal PoolDatabase? ReadyDatabaseReservedLast(IReadOnlySet<string> namedAnyOf) => ReadyDatabaseReservedLast(Databases.Where(it => namedAnyOf.Contains(it.Name)));

   static PoolDatabase? ReadyDatabaseReservedLast(IEnumerable<PoolDatabase> databases) =>
      databases.Where(it => it.State == PoolDatabaseState.Ready).MaxBy(it => it.ReservedAt ?? DateTime.MinValue);

   ///<summary>The databases that count against the most the service may create: those in service, not retired.</summary>
   internal int NumberOfDatabasesInService => Databases.Count(it => it.IsInService);

   ///<summary>A database to create for the ownership, named with the pool name and an id after every one the ownership has known.</summary>
   internal PoolDatabase BeingCreated()
   {
      var id = _lastDatabaseId + 1;
      var database = PoolDatabase.BeingCreated(id, $"{_poolName}_{id.ToString("000000", CultureInfo.InvariantCulture)}");
      TakeIn(database);
      return database;
   }

   void TakeIn(PoolDatabase database)
   {
      _databases.Add(database.Id, database);
      _lastDatabaseId = Math.Max(_lastDatabaseId, database.Id);
   }

   internal void Update(PoolDatabase database) => _databases[database.Id] = database;

   ///<summary>Forgets a retired database once it has been dropped.</summary>
   internal void Forget(PoolDatabase dropped) => _databases.Remove(dropped.Id);

   internal void Add(Pool pool) => _pools.Add(pool.Id, pool);

   internal void Forget(Pool pool) => _pools.Remove(pool.Id);

   ///<summary>Whether <see cref="AssertTheLockIsHeldAsync"/> is under way.</summary>
   internal bool LockIsBeingChecked => !_checkOfTheLock.IsCompleted;

   ///<summary>Asks the server over the ownership connection: throws if that has ended, and with it the lock. One at a time.</summary>
   internal Task AssertTheLockIsHeldAsync()
   {
      if(LockIsBeingChecked) throw new InvalidOperationException("The server is being asked already whether the service holds the lock.");
      return _checkOfTheLock = Task.Run(AskTheServerAsync);

      async Task AskTheServerAsync()
      {
         using var command = _ownershipConnection.CreateCommand();
         command.CommandText = "SELECT 1";
         await command.ExecuteScalarAsync().caf();
      }
   }

   ///<summary>Ends the ownership connection, and with it the lock, once the check of the lock under way has ended: at once, but while the server<br/>
   /// doesn't answer, when the check first times out.</summary>
   ///<remarks>The check isn't cancelled, as that would keep a connection to a server that doesn't answer open for longer: SqlClient then never ends<br/>
   /// a cancelled statement, and MySqlConnector and Npgsql only as the connection that they cancel it over times out. Nor is the connection<br/>
   /// ended under the check, which MySqlConnector fails at, and leaves it open (measured 2026-12-26 with Microsoft.Data.SqlClient 6.1.3,<br/>
   /// MySqlConnector 2.6.1 and Npgsql 9.0.4).</remarks>
   public async ValueTask DisposeAsync()
   {
      await _checkOfTheLock.caf(ConfigureAwaitOptions.SuppressThrowing);
      await _ownershipConnection.DisposeAsync().caf();
   }
}
