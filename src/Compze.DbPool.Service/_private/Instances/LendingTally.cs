using Compze.DbPool.Service._private.Snapshots;

namespace Compze.DbPool.Service._private.Instances;

///<summary>What an <see cref="OwnedSqlInstance"/> did with its databases since it last told: how it lent them, and what became of them when they<br/>
/// came back; and the most pools it had open at once. The service logs it each minute it did any, so that its log tells, for any span of<br/>
/// time, how often a database was lent again with the tables its pool declared, and what a pool waited for when it wasn't; and how often<br/>
/// it was lent to a process that kept connections to it, which then reuses them. The last whole minute is in the service's snapshot too<br/>
/// (<see cref="LastMinute"/>).</summary>
sealed class LendingTally
{
   static readonly TimeSpan BetweenTellings = TimeSpan.FromMinutes(1);

   readonly HashSet<string> _schemasLent = [];
   int _lentReadyWithTheirTables, _lentReadyEmpty, _setUpOnAnEmptyDatabase, _setToTheDurabilityAskedFor, _created, _resetFromOtherTables;
   int _preparationsTakenOver;
   int _lent, _lentToAProcessKeepingConnectionsToThem, _waitedForOneTheirProcessKept, _lentNoneTheirProcessKeptAfterTheWait;
   int _emptiedKeepingTheirTables, _refusedForChangedTables, _resetAsTheyHadNoTables, _reservationsThatEnded;
   int _mostPoolsOpen, _takenBackAsTheirConnectionsEnded;
   DateTime _since = DateTime.UtcNow;

   ///<summary>What was counted in the last whole minute, or null before a minute has passed.</summary>
   internal LendingTallySnapshot? LastMinute { get; private set; }

   ///<summary>A database lent with <paramref name="schema"/>, ready or prepared for the reservation.</summary>
   internal void Lent(Schema schema)
   {
      _lent++;
      _schemasLent.Add(schema.Hash);
   }

   ///<summary>The database lent was one whose idle connections the reservation's process kept.</summary>
   internal void LentADatabaseItsProcessKeeps() => _lentToAProcessKeepingConnectionsToThem++;

   ///<summary>The reservation lent waited for a database its process kept connections to, and <paramref name="andWasLentOne"/> tells whether it<br/>
   /// was lent one.</summary>
   internal void WaitedForADatabaseItsProcessKeeps(bool andWasLentOne)
   {
      _waitedForOneTheirProcessKept++;
      if(!andWasLentOne) _lentNoneTheirProcessKeptAfterTheWait++;
   }

   ///<summary>A database lent as it was ready: set up with the tables its pool declared, or empty for a pool that declared none.</summary>
   internal void LentReady(Schema schema)
   {
      if(schema.IsNone) _lentReadyEmpty++;
      else _lentReadyWithTheirTables++;
   }

   internal void SetUpOnAnEmptyDatabase() => _setUpOnAnEmptyDatabase++;
   internal void SetToTheDurabilityAskedFor() => _setToTheDurabilityAskedFor++;
   internal void Created() => _created++;
   internal void ResetFromOtherTables() => _resetFromOtherTables++;

   ///<summary>A reservation that found no database ready took over the preparation of one that no reservation waited for any longer.</summary>
   internal void TookOverAPreparation() => _preparationsTakenOver++;

   internal void EmptiedKeepingTheirTables() => _emptiedKeepingTheirTables++;
   internal void RefusedForChangedTables() => _refusedForChangedTables++;
   internal void ResetAsItHadNoTables() => _resetAsTheyHadNoTables++;
   internal void ReservationEnded() => _reservationsThatEnded++;
   internal void TakenBackAsItsConnectionEnded() => _takenBackAsTheirConnectionsEnded++;

   ///<summary>The pools open now, as one opens, or one is returned or taken back: the tally keeps the most at once.</summary>
   internal void PoolsOpen(IEnumerable<Pool> pools) => _mostPoolsOpen = Math.Max(_mostPoolsOpen, pools.Count());

   ///<summary>Logs what was tallied, keeps it as the <see cref="LastMinute"/>, and starts over with <paramref name="poolsOpenNow"/>, once a minute<br/>
   /// has passed since it last did. It logs nothing for a minute that tallied nothing.</summary>
   internal void TellEachMinute(string instanceDescription, DateTime now, IEnumerable<Pool> poolsOpenNow)
   {
      if(now - _since < BetweenTellings) return;
      var minute = SoFar(now);
      if(minute.CountedAnything) ServiceLog.Info($"From {minute.From.ToLocalTime():HH:mm:ss} to {minute.To.ToLocalTime():HH:mm:ss} on {instanceDescription}: {minute}");
      LastMinute = minute;
      Restart(now, poolsOpenNow);
   }

   LendingTallySnapshot SoFar(DateTime now) => new()
   {
      From = _since,
      To = now,
      Lent = _lent,
      LentReadyWithTheirTables = _lentReadyWithTheirTables,
      LentReadyEmpty = _lentReadyEmpty,
      SetUpOnAnEmptyDatabase = _setUpOnAnEmptyDatabase,
      SetToTheDurabilityAskedFor = _setToTheDurabilityAskedFor,
      Created = _created,
      ResetFromOtherTables = _resetFromOtherTables,
      PreparationsTakenOver = _preparationsTakenOver,
      DistinctSchemasLent = _schemasLent.Count,
      LentToAProcessKeepingConnectionsToThem = _lentToAProcessKeepingConnectionsToThem,
      WaitedForOneTheirProcessKept = _waitedForOneTheirProcessKept,
      LentAnotherAfterTheWait = _lentNoneTheirProcessKeptAfterTheWait,
      EmptiedKeepingTheirTables = _emptiedKeepingTheirTables,
      RefusedForChangedTables = _refusedForChangedTables,
      ResetAsTheyHadNoTables = _resetAsTheyHadNoTables,
      ReservationsThatEnded = _reservationsThatEnded,
      MostPoolsOpen = _mostPoolsOpen,
      TakenBackAsTheirConnectionsEnded = _takenBackAsTheirConnectionsEnded
   };

   void Restart(DateTime now, IEnumerable<Pool> poolsOpenNow)
   {
      _mostPoolsOpen = _takenBackAsTheirConnectionsEnded = 0;
      PoolsOpen(poolsOpenNow);
      _schemasLent.Clear();
      _lentReadyWithTheirTables = _lentReadyEmpty = _setUpOnAnEmptyDatabase = _setToTheDurabilityAskedFor = _created = _resetFromOtherTables = _preparationsTakenOver = 0;
      _lent = _lentToAProcessKeepingConnectionsToThem = _waitedForOneTheirProcessKept = _lentNoneTheirProcessKeptAfterTheWait = 0;
      _emptiedKeepingTheirTables = _refusedForChangedTables = _resetAsTheyHadNoTables = _reservationsThatEnded = 0;
      _since = now;
   }
}
