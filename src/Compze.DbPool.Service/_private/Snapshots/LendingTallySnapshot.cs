using Compze.DbPool.Service._private.Instances;

namespace Compze.DbPool.Service._private.Snapshots;

///<summary>What a <see cref="LendingTally"/> counted from <see cref="From"/> to <see cref="To"/>: how an instance's databases were lent, and<br/>
/// what became of them when they came back. The service logs it each minute it counted any, and a <see cref="SqlInstanceSnapshot"/> shows the<br/>
/// last whole minute.</summary>
sealed class LendingTallySnapshot
{
   ///<summary>When the tally started counting, in UTC.</summary>
   public required DateTime From { get; init; }

   ///<summary>When the tally stopped counting, in UTC.</summary>
   public required DateTime To { get; init; }

   ///<summary>The databases lent, whether ready or prepared for their reservations.</summary>
   public required int Lent { get; init; }

   ///<summary>The databases lent as they were ready, with the tables their pools declared.</summary>
   public required int LentReadyWithTheirTables { get; init; }

   ///<summary>The databases lent as they were ready, empty, to pools that declared no tables.</summary>
   public required int LentReadyEmpty { get; init; }

   ///<summary>The databases set up with the tables their reservations asked for, on an empty database, for reservations that found none ready.</summary>
   public required int SetUpOnAnEmptyDatabase { get; init; }

   ///<summary>The databases ready with the tables their reservations asked for, set to the commit durability those asked for, as none was<br/>
   /// ready set so. Zero from a service of 0.34.0-alpha or earlier, which hasn't it.</summary>
   public int SetToTheDurabilityAskedFor { get; init; }

   ///<summary>The databases created for reservations that found none ready.</summary>
   public required int Created { get; init; }

   ///<summary>The databases reset from other tables to those their reservations asked for, as none was ready with them and no more could be created.</summary>
   public required int ResetFromOtherTables { get; init; }

   ///<summary>The reservations that found none ready, and took over the preparation of a database that no reservation waited for any longer,<br/>
   /// rather than have the service prepare one more. Zero from a service of 0.44.0-alpha or earlier, whose reservations took none over.</summary>
   public int PreparationsTakenOver { get; init; }

   ///<summary>How many different schemas the databases lent were set up with.</summary>
   public required int DistinctSchemasLent { get; init; }

   ///<summary>The databases lent to a process that kept idle connections to them, which it then reuses.</summary>
   public required int LentToAProcessKeepingConnectionsToThem { get; init; }

   ///<summary>The reservations that waited for a database their process kept connections to.</summary>
   public required int WaitedForOneTheirProcessKept { get; init; }

   ///<summary>Of those that waited, the ones lent another database after the wait.</summary>
   public required int LentAnotherAfterTheWait { get; init; }

   ///<summary>The databases that came back with the tables they were set up with, and were emptied keeping them.</summary>
   public required int EmptiedKeepingTheirTables { get; init; }

   ///<summary>The databases that came back with tables other than they were set up with: their returns were refused, and they were reset.</summary>
   public required int RefusedForChangedTables { get; init; }

   ///<summary>The databases that came back with no tables, and were reset.</summary>
   public required int ResetAsTheyHadNoTables { get; init; }

   ///<summary>The reservations that ended before their pools returned their databases, which were retired.</summary>
   public required int ReservationsThatEnded { get; init; }

   ///<summary>The most pools open at once.</summary>
   public required int MostPoolsOpen { get; init; }

   ///<summary>The pools taken back as the connections holding them open ended before they were returned, as their processes ended.</summary>
   public required int TakenBackAsTheirConnectionsEnded { get; init; }

   ///<summary>The databases lent as their preparation ended, to the reservations that waited for them.</summary>
   internal int LentOncePrepared => Lent - LentReadyWithTheirTables - LentReadyEmpty;

   ///<summary>The databases prepared for reservations that found none ready.</summary>
   internal int Prepared => SetUpOnAnEmptyDatabase + SetToTheDurabilityAskedFor + Created + ResetFromOtherTables;

   ///<summary>The databases that came back from their reservations.</summary>
   internal int CameBack => EmptiedKeepingTheirTables + RefusedForChangedTables + ResetAsTheyHadNoTables;

   ///<summary>Whether the service did anything with the instance's databases meanwhile.</summary>
   internal bool CountedAnything => Prepared + PreparationsTakenOver + Lent + CameBack + ReservationsThatEnded + TakenBackAsTheirConnectionsEnded > 0;

   ///<summary>What was counted, as the service's log tells it.</summary>
   public override string ToString() =>
      $"lent {LentReadyWithTheirTables} ready with the tables their pools declared, {LentReadyEmpty} ready empty, and {LentOncePrepared} once prepared for their reservations; " +
      $"started to prepare {Prepared} " +
      $"({SetUpOnAnEmptyDatabase} set up on an empty database, {SetToTheDurabilityAskedFor} set to the commit durability asked for, {Created} created, " +
      $"{ResetFromOtherTables} reset from other tables), and {PreparationsTakenOver} reservations took over a preparation no reservation waited for any longer; " +
      $"distinct schemas lent: {DistinctSchemasLent}. " +
      $"Of the {Lent} lent, {LentToAProcessKeepingConnectionsToThem} went to a process that kept connections to them; {WaitedForOneTheirProcessKept} waited for one their process kept, " +
      $"and {LentAnotherAfterTheWait} of those were lent another. " +
      $"Took back {CameBack}: {EmptiedKeepingTheirTables} emptied keeping their tables, {RefusedForChangedTables} refused for changed tables and reset, " +
      $"{ResetAsTheyHadNoTables} reset as they had none. {ReservationsThatEnded} reservations ended before their pools returned them. " +
      $"Pools open at most: {MostPoolsOpen}; " +
      $"{TakenBackAsTheirConnectionsEnded} taken back as their connections ended before they were returned.";
}
