using Compze.DbPool.Service._private.Snapshots;

namespace Compze.DbPool.Service._private.Instances;

///<summary>A database the service lends, as the service knows it. It doesn't change: each transition is a new <see cref="PoolDatabase"/>,<br/>
/// which replaces it in the <see cref="Ownership"/>.</summary>
sealed class PoolDatabase
{
   internal PoolDatabase(long id, string name, PoolDatabaseState state, DatabaseSetUp setUp, Guid? poolId, string? reservationName, DateTime? reservedAt, DateTime? reservedUntil,
                         string? returnedBy = null, bool mayHaveSessionsHoldingLocks = true)
   {
      Id = id;
      Name = name;
      State = state;
      SetUp = setUp;
      PoolId = poolId;
      ReservationName = reservationName;
      ReservedAt = reservedAt;
      ReservedUntil = reservedUntil;
      ReturnedBy = returnedBy;
      MayHaveSessionsHoldingLocks = mayHaveSessionsHoldingLocks;
   }

   ///<summary>A database about to be created.</summary>
   internal static PoolDatabase BeingCreated(long id, string name) =>
      new(id, name, PoolDatabaseState.Preparing, DatabaseSetUp.NotYetMadeEmpty, poolId: null, reservationName: null, reservedAt: null, reservedUntil: null);

   ///<summary>A database of the pool that the service found on the instance as it took the lock: an earlier ownership's, which it empties<br/>
   /// before lending it again, though a test may still hold it.</summary>
   internal static PoolDatabase Found(long id, string name) =>
      new(id, name, PoolDatabaseState.NeedsReset, DatabaseSetUp.NotYetMadeEmpty, poolId: null, reservationName: null, reservedAt: null, reservedUntil: null);

   internal long Id { get; }
   internal string Name { get; }
   internal PoolDatabaseState State { get; }

   ///<summary>The tables it has, empty, when it is ready, and the commit durability it is itself set to: see <see cref="DatabaseSetUp"/>.</summary>
   internal DatabaseSetUp SetUp { get; }

   ///<summary>The pool it is reserved for, while it is.</summary>
   internal Guid? PoolId { get; }

   internal string? ReservationName { get; }

   ///<summary>When it was last reserved, in UTC: kept after its return, so that the database returned last is lent first.</summary>
   internal DateTime? ReservedAt { get; }

   ///<summary>When its reservation ends, in UTC.</summary>
   internal DateTime? ReservedUntil { get; }

   ///<summary>The name of the reservation that returned it, from its return until it is ready again: for the log, should a session still hold<br/>
   /// locks in it.</summary>
   internal string? ReturnedBy { get; }

   ///<summary>Whether a session of a pool that is done with it may hold locks in it, from its reservation until it is ready again: the service<br/>
   /// looks for such sessions once it takes the database back, and ends them. None may while each pool that is done with it reset or closed its<br/>
   /// sessions first. One may once it is taken back as the connection holding its pool open ended, as its process may still use it, once a pool<br/>
   /// that joined its reservation ended so, and when an earlier ownership left it.</summary>
   internal bool MayHaveSessionsHoldingLocks { get; }

   internal bool IsReservedFor(Guid poolId, string reservationName) => State == PoolDatabaseState.Reserved && PoolId == poolId && ReservationName == reservationName;

   internal bool ReservationHasEndedAt(DateTime now) => State == PoolDatabaseState.Reserved && ReservedUntil < now;

   internal PoolDatabase ReservedFor(Pool pool, string reservationName, DateTime now)
   {
      AssertIsIn(PoolDatabaseState.Ready, PoolDatabaseState.Preparing);
      return new PoolDatabase(Id, Name, PoolDatabaseState.Reserved, SetUp, pool.Id, reservationName, now, now + pool.ReservationLength, mayHaveSessionsHoldingLocks: false);
   }

   ///<summary>Reserved still, or about to be taken back, with a pool done with it, the one it is reserved for or one that joined, that may have<br/>
   /// left sessions holding locks in it: see <see cref="MayHaveSessionsHoldingLocks"/>.</summary>
   internal PoolDatabase LeftWithSessionsThatMayHoldLocks()
   {
      AssertIsIn(PoolDatabaseState.Reserved);
      return new PoolDatabase(Id, Name, State, SetUp, PoolId, ReservationName, ReservedAt, ReservedUntil, mayHaveSessionsHoldingLocks: true);
   }

   ///<summary>Returned by its pool, before its reservation ended: one set up with tables has its tables checked, an empty one needs a reset.</summary>
   internal PoolDatabase Returned()
   {
      AssertIsIn(PoolDatabaseState.Reserved);
      var state = SetUp.Schema.IsNone ? PoolDatabaseState.NeedsReset : PoolDatabaseState.BeingChecked;
      return new PoolDatabase(Id, Name, state, SetUp, poolId: null, reservationName: null, ReservedAt, reservedUntil: null, returnedBy: ReservationName, MayHaveSessionsHoldingLocks);
   }

   ///<summary>Checked as its pool returned it, and found with the tables it was set up with: emptying it of its rows makes it ready again.</summary>
   internal PoolDatabase FoundAsItWasSetUp() => Checked(PoolDatabaseState.NeedsEmptying);

   ///<summary>Checked as its pool returned it, and found with tables other than it was set up with: it is reset to no tables.</summary>
   internal PoolDatabase FoundChanged() => Checked(PoolDatabaseState.NeedsReset);

   PoolDatabase Checked(PoolDatabaseState state)
   {
      AssertIsIn(PoolDatabaseState.BeingChecked);
      return new PoolDatabase(Id, Name, state, SetUp, poolId: null, reservationName: null, ReservedAt, reservedUntil: null, ReturnedBy, MayHaveSessionsHoldingLocks);
   }

   ///<summary>Being set up for a reservation that waits, as a <see cref="PoolDatabaseState.Ready"/> database is, perhaps reset from other<br/>
   /// tables first.</summary>
   internal PoolDatabase BeingPrepared() => Becoming(PoolDatabaseState.Preparing, from: PoolDatabaseState.Ready);

   ///<summary>Being reset to no tables, as it needs.</summary>
   internal PoolDatabase BeingReset() => Becoming(PoolDatabaseState.BeingReset, from: PoolDatabaseState.NeedsReset);

   ///<summary>Being emptied of its rows, keeping its tables, as it needs.</summary>
   internal PoolDatabase BeingEmptied() => Becoming(PoolDatabaseState.BeingEmptied, from: PoolDatabaseState.NeedsEmptying);

   PoolDatabase Becoming(PoolDatabaseState state, PoolDatabaseState from)
   {
      AssertIsIn(from);
      return new PoolDatabase(Id, Name, state, SetUp, poolId: null, reservationName: null, ReservedAt, reservedUntil: null, ReturnedBy, MayHaveSessionsHoldingLocks);
   }

   ///<summary>Ready to lend, with the tables of <paramref name="setUp"/>, empty: once it is reset, emptied, or prepared for a reservation that was<br/>
   /// lent another meanwhile.</summary>
   internal PoolDatabase MadeReady(DatabaseSetUp setUp)
   {
      AssertIsIn(PoolDatabaseState.Preparing, PoolDatabaseState.BeingReset, PoolDatabaseState.BeingEmptied);
      return new PoolDatabase(Id, Name, PoolDatabaseState.Ready, setUp, poolId: null, reservationName: null, ReservedAt, reservedUntil: null);
   }

   ///<summary>Whether it is on its way back to <see cref="PoolDatabaseState.Ready"/> with the tables of <paramref name="schema"/>, as it comes<br/>
   /// back from a reservation, with no reservation waiting for it: one with tables, while they are checked and it is emptied; an empty one,<br/>
   /// or one whose tables changed, while it is reset to none. Assuming the check finds its tables as they were set up, as it does unless a<br/>
   /// test broke its pool's schema.</summary>
   internal bool WillBeReadyWith(Schema schema) => State switch
   {
      PoolDatabaseState.BeingChecked or PoolDatabaseState.NeedsEmptying or PoolDatabaseState.BeingEmptied => SetUp.Schema.IsTheSameAs(schema),
      PoolDatabaseState.NeedsReset or PoolDatabaseState.BeingReset                                        => schema.IsNone,
      _                                                                                                    => false
   };

   ///<summary>Never lent again. It keeps its pool and reservation name, which the log tells.</summary>
   internal PoolDatabase Retired() => new(Id, Name, PoolDatabaseState.Retired, SetUp, PoolId, ReservationName, ReservedAt, ReservedUntil);

   ///<summary>Whether it is lent, or may be: not retired. These count against the most the service may create.</summary>
   internal bool IsInService => State != PoolDatabaseState.Retired;

   ///<summary>The database as a snapshot of the service shows it. Reserved, it is held by <paramref name="ownership"/>'s pool of its<br/>
   /// <see cref="PoolId"/>.</summary>
   internal DatabaseSnapshot Snapshot(Ownership ownership) => new()
   {
      Name = Name,
      State = State,
      Schema = SetUp.Schema.IsNone ? null : SetUp.Schema.ShortHash,
      Reservation = State == PoolDatabaseState.Reserved ? SnapshotOfItsReservation(ownership.ThePoolWithId(PoolId!.Value)) : null
   };

   ReservationSnapshot SnapshotOfItsReservation(Pool heldBy) => new()
   {
      Name = ReservationName!,
      PoolId = heldBy.Id,
      Holder = heldBy.OpenedBy,
      Since = ReservedAt!.Value,
      Until = ReservedUntil!.Value
   };

   public override string ToString() => $"{Name} ({State}, {SetUp.Schema}{(ReservationName is null ? "" : $", reserved as '{ReservationName}'")})";

   ///<summary>Throws unless this database is in one of <paramref name="states"/>: a change of state that its state doesn't allow is a bug.</summary>
   void AssertIsIn(params PoolDatabaseState[] states)
   {
      if(!states.Contains(State)) throw new InvalidOperationException($"{this} is {State}, not {string.Join(" or ", states)}.");
   }
}
