namespace Compze.DbPool.Service._private.Instances;

///<summary>What an <see cref="OwnedSqlInstance"/> did with its databases since it last told: how it lent them, and what became of them when they<br/>
/// came back; and the most pools it had open at once. The service logs it each minute it did any, so that its log tells, for any span of<br/>
/// time, how often a database was lent again with the tables its pool declared, and what a pool waited for when it wasn't; and how often<br/>
/// it was lent to a process that kept connections to it, which then reuses them.</summary>
sealed class LendingTally
{
   static readonly TimeSpan BetweenTellings = TimeSpan.FromMinutes(1);

   readonly HashSet<string> _schemasLent = [];
   int _lentReadyWithTheirTables, _lentReadyEmpty, _setUpOnAnEmptyDatabase, _created, _resetFromOtherTables;
   int _lent, _lentToAProcessKeepingConnectionsToThem, _waitedForOneTheirProcessKept, _lentNoneTheirProcessKeptAfterTheWait;
   int _emptiedKeepingTheirTables, _refusedForChangedTables, _resetAsTheyHadNoTables, _reservationsThatEnded;
   int _mostPoolsOpen, _takenBackAsTheirConnectionsEnded;
   DateTime _since = DateTime.UtcNow;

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
   internal void Created() => _created++;
   internal void ResetFromOtherTables() => _resetFromOtherTables++;
   internal void EmptiedKeepingTheirTables() => _emptiedKeepingTheirTables++;
   internal void RefusedForChangedTables() => _refusedForChangedTables++;
   internal void ResetAsItHadNoTables() => _resetAsTheyHadNoTables++;
   internal void ReservationEnded() => _reservationsThatEnded++;
   internal void TakenBackAsItsConnectionEnded() => _takenBackAsTheirConnectionsEnded++;

   ///<summary>The pools open now, as one opens, or one is returned or taken back: the tally keeps the most at once.</summary>
   internal void PoolsOpen(IEnumerable<Pool> pools) => _mostPoolsOpen = Math.Max(_mostPoolsOpen, pools.Count());

   ///<summary>Logs what was tallied, and starts over with <paramref name="poolsOpenNow"/>, once a minute has passed since it last did, unless<br/>
   /// nothing was.</summary>
   internal void TellEachMinute(string instanceDescription, DateTime now, IEnumerable<Pool> poolsOpenNow)
   {
      if(now - _since < BetweenTellings) return;
      var prepared = _setUpOnAnEmptyDatabase + _created + _resetFromOtherTables;
      var cameBack = _emptiedKeepingTheirTables + _refusedForChangedTables + _resetAsTheyHadNoTables;
      if(prepared + _lentReadyWithTheirTables + _lentReadyEmpty + cameBack + _reservationsThatEnded + _takenBackAsTheirConnectionsEnded > 0)
         ServiceLog.Info($"From {_since.ToLocalTime():HH:mm:ss} to {now.ToLocalTime():HH:mm:ss} on {instanceDescription}: " +
                         $"lent {_lentReadyWithTheirTables} ready with the tables their pools declared, {_lentReadyEmpty} ready empty, and prepared {prepared} first " +
                         $"({_setUpOnAnEmptyDatabase} set up on an empty database, {_created} created, {_resetFromOtherTables} reset from other tables); distinct schemas lent: {_schemasLent.Count}. " +
                         $"Of the {_lent} lent, {_lentToAProcessKeepingConnectionsToThem} went to a process that kept connections to them; {_waitedForOneTheirProcessKept} waited for one their process kept, " +
                         $"and {_lentNoneTheirProcessKeptAfterTheWait} of those were lent another. " +
                         $"Took back {cameBack}: {_emptiedKeepingTheirTables} emptied keeping their tables, {_refusedForChangedTables} refused for changed tables and reset, " +
                         $"{_resetAsTheyHadNoTables} reset as they had none. {_reservationsThatEnded} reservations ended before their pools returned them. " +
                         $"Pools open at most: {_mostPoolsOpen}; " +
                         $"{_takenBackAsTheirConnectionsEnded} taken back as their connections ended before they were returned.");
      Restart(now, poolsOpenNow);
   }

   void Restart(DateTime now, IEnumerable<Pool> poolsOpenNow)
   {
      _mostPoolsOpen = _takenBackAsTheirConnectionsEnded = 0;
      PoolsOpen(poolsOpenNow);
      _schemasLent.Clear();
      _lentReadyWithTheirTables = _lentReadyEmpty = _setUpOnAnEmptyDatabase = _created = _resetFromOtherTables = 0;
      _lent = _lentToAProcessKeepingConnectionsToThem = _waitedForOneTheirProcessKept = _lentNoneTheirProcessKeptAfterTheWait = 0;
      _emptiedKeepingTheirTables = _refusedForChangedTables = _resetAsTheyHadNoTables = _reservationsThatEnded = 0;
      _since = now;
   }
}
