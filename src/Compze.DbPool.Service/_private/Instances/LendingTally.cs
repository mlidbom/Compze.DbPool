namespace Compze.DbPool.Service._private.Instances;

///<summary>What an <see cref="OwnedSqlInstance"/> did with its databases since it last told: how it lent them, and what became of them when they<br/>
/// came back. The service logs it each minute it did any, so that its log tells, for any span of time, how often a database was lent again<br/>
/// with the tables its pool declared, and what a pool waited for when it wasn't.</summary>
sealed class LendingTally
{
   static readonly TimeSpan BetweenTellings = TimeSpan.FromMinutes(1);

   readonly HashSet<string> _schemasLent = [];
   int _lentReadyWithTheirTables, _lentReadyEmpty, _setUpOnAnEmptyDatabase, _created, _resetFromOtherTables;
   int _emptiedKeepingTheirTables, _refusedForChangedTables, _resetAsTheyHadNoTables, _reservationsThatEnded;
   DateTime _since = DateTime.UtcNow;

   ///<summary>A database lent with <paramref name="schema"/>, ready or prepared for the reservation.</summary>
   internal void Lent(Schema schema) => _schemasLent.Add(schema.Hash);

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

   ///<summary>Logs what was tallied, and starts over, once a minute has passed since it last did, unless nothing was.</summary>
   internal void TellEachMinute(string instanceDescription, DateTime now)
   {
      if(now - _since < BetweenTellings) return;
      var prepared = _setUpOnAnEmptyDatabase + _created + _resetFromOtherTables;
      var cameBack = _emptiedKeepingTheirTables + _refusedForChangedTables + _resetAsTheyHadNoTables;
      if(prepared + _lentReadyWithTheirTables + _lentReadyEmpty + cameBack + _reservationsThatEnded > 0)
         ServiceLog.Info($"From {_since.ToLocalTime():HH:mm:ss} to {now.ToLocalTime():HH:mm:ss} on {instanceDescription}: " +
                         $"lent {_lentReadyWithTheirTables} ready with the tables their pools declared, {_lentReadyEmpty} ready empty, and prepared {prepared} first " +
                         $"({_setUpOnAnEmptyDatabase} set up on an empty database, {_created} created, {_resetFromOtherTables} reset from other tables); distinct schemas lent: {_schemasLent.Count}. " +
                         $"Took back {cameBack}: {_emptiedKeepingTheirTables} emptied keeping their tables, {_refusedForChangedTables} refused for changed tables and reset, " +
                         $"{_resetAsTheyHadNoTables} reset as they had none. {_reservationsThatEnded} reservations ended before their pools returned them.");
      Restart(now);
   }

   void Restart(DateTime now)
   {
      _schemasLent.Clear();
      _lentReadyWithTheirTables = _lentReadyEmpty = _setUpOnAnEmptyDatabase = _created = _resetFromOtherTables = 0;
      _emptiedKeepingTheirTables = _refusedForChangedTables = _resetAsTheyHadNoTables = _reservationsThatEnded = 0;
      _since = now;
   }
}
