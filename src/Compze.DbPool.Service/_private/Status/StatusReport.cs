using System.Globalization;
using Compze.DbPool.Service._private.Snapshots;
using Compze.DbPool.ServiceClient._internal.Protocol;

namespace Compze.DbPool.Service._private.Status;

///<summary>What the service's <c>status</c> command and its web pages show of a <see cref="DbPoolServiceSnapshot"/>: a title, the facts of the<br/>
/// service and its configuration, and tables of the SQL instances, the databases lent and who holds them, the pools open, and the lending<br/>
/// of the last minute. Both show the same report: the command all of it as text (<see cref="WriteAsText"/>), the web pages as HTML, a page<br/>
/// for the databases lent, another for the pools open, and an overview of the rest.</summary>
///<remarks>Times are this machine's local times, and ages are counted to the moment the snapshot was taken.</remarks>
sealed class StatusReport
{
   ///<summary>What a process column says of a pool whose client didn't say which process opened it, as clients through 0.25.0-alpha don't.</summary>
   const string NotIdentified = "not identified";

   const string WhenNoInstanceIsConfigured = "None: the configuration names no SQL instance.";

   readonly DbPoolServiceSnapshot _snapshot;

   internal StatusReport(DbPoolServiceSnapshot snapshot)
   {
      _snapshot = snapshot;
      DatabasesLent = TableOfTheDatabasesLent();
      PoolsOpen = TableOfThePoolsOpen();
      SqlInstances = TableOfTheSqlInstances(DatabasesLent, PoolsOpen);
      LendingInTheLastMinute = TableOfTheLendingInTheLastMinute();
   }

   internal string Title => $"The DbPool service on {_snapshot.MachineName}";

   internal IReadOnlyList<StatusFact> Facts =>
   [
      new("Version", _snapshot.Version),
      new("Pools reach it at", _snapshot.Address),
      new("Web page", _snapshot.WebPage ?? $"none: its configuration names no {nameof(DbPoolServiceConfiguration.WebPagePort)}"),
      new("Running since", $"{DateAndTimeOf(_snapshot.RunningSince)}, for {Readable(_snapshot.HasRunFor)}"),
      new("Snapshot taken", DateAndTimeOf(_snapshot.TakenAt)),
      new("Pool name", _snapshot.Configuration.PoolName),
      new("Most databases on each instance", Number(_snapshot.Configuration.MaximumNumberOfDatabases)),
      new("How long a reservation waits for a ready database", Readable(_snapshot.Configuration.HowLongAPoolWaits)),
      new("How long it waits for a database its process keeps", Readable(_snapshot.Configuration.HowLongAReservationWaitsForADatabaseItsProcessKeeps)),
      new("How long the service keeps an idle PostgreSQL session", Readable(_snapshot.Configuration.HowLongTheServiceKeepsAnIdleSessionInADatabase)),
      new("SQL Server pools on Windows on this machine log in", _snapshot.Configuration.MicrosoftSqlWindowsAuthenticationOnThisMachine ? "as their processes' Windows accounts" : "with the master connection string's login")
   ];

   ///<summary>Each SQL instance's counts: its databases, those lent, free, becoming ready and retired, its pools open and the requests waiting<br/>
   /// there. The counts of the databases lent and the pools open are listed in <see cref="DatabasesLent"/> and <see cref="PoolsOpen"/>.</summary>
   internal StatusTable SqlInstances { get; }

   ///<summary>Each database lent: its reservation, the process holding it, with its id and machine, since when, and until when.</summary>
   internal StatusTable DatabasesLent { get; }

   ///<summary>Each pool open: the process that opened it, with its id and machine, when, the databases it holds, and how long its<br/>
   /// reservations last.</summary>
   internal StatusTable PoolsOpen { get; }

   ///<summary>How each instance lent its databases in the last whole minute.</summary>
   internal StatusTable LendingInTheLastMinute { get; }

   ///<summary>Every table, in the order the <c>status</c> command prints them.</summary>
   internal IReadOnlyList<StatusTable> Tables => [SqlInstances, DatabasesLent, PoolsOpen, LendingInTheLastMinute];

   IReadOnlyList<SqlInstanceSnapshot> Instances => _snapshot.Instances;

   ///<summary>The table of the SQL instances, whose counts of the databases lent and the pools open <paramref name="databasesLent"/> and<br/>
   /// <paramref name="poolsOpen"/> list.</summary>
   StatusTable TableOfTheSqlInstances(StatusTable databasesLent, StatusTable poolsOpen) => new(
      "SQL instances",
      [
         new("Server"), new("Owned"), new("Commits"), new("Databases", isANumber: true), new("Lent", isANumber: true, listedIn: databasesLent), new("Free", isANumber: true),
         new("Becoming ready", isANumber: true), new("Retired", isANumber: true), new("Pools open", isANumber: true, listedIn: poolsOpen),
         new("Requests waiting", isANumber: true)
      ],
      [..Instances.Select(RowOf)],
      [
         ..Instances.Where(it => !it.IsOwned).Select(it => $"{it.Server} isn't owned, so the service lends nothing there: {it.WhyNotOwned}"),
         ..Instances.Where(it => it.ServerCommitDurability is not null).Select(it => $"{it.Server} {it.ServerCommitDurability}.")
      ],
      WhenNoInstanceIsConfigured);

   static IReadOnlyList<string> RowOf(SqlInstanceSnapshot instance) =>
   [
      instance.Server, instance.IsOwned ? "yes" : "no", instance.ServerCommitDurability?.Briefly ?? "not read", Number(instance.Databases.Count), Number(instance.Lent.Count()),
      Number(instance.Free.Count()), Number(instance.BecomingReady.Count()), Number(instance.Retired.Count()), Number(instance.Pools.Count), Number(instance.RequestsWaiting)
   ];

   ///<summary>The instance as a column or a row names it: by its engine, such as <c>MySQL</c>, unless the service owns several of the engine, as<br/>
   /// it may of MySQL, whose servers each commit one way for every database: then as the log names it, such as <c>MySQL at localhost:3307</c>.</summary>
   string NameOf(SqlInstanceSnapshot instance) => Instances.Count(it => it.Engine == instance.Engine) > 1 ? instance.Server : instance.EngineName;

   ///<summary>How a pool asked its databases to commit, as a column shows it, and what <see cref="CommitDurability.Fastest"/> gave it on<br/>
   /// <paramref name="instance"/>, as the service last read the server: such as <c>Fastest: Delayed</c>. Nothing from a service of 0.34.0-alpha<br/>
   /// or earlier, which doesn't say.</summary>
   static string Described(CommitDurability? durability, SqlInstanceSnapshot instance) => durability switch
   {
      null                     => "",
      CommitDurability.Fastest => instance.ServerCommitDurability is {} server ? $"Fastest: {server.GivenTo(CommitDurability.Fastest)}" : "Fastest",
      _                        => $"{durability}"
   };

   StatusTable TableOfTheDatabasesLent() => new(
      "Databases lent",
      [
         new("Server"), new("Database"), new("Reservation"), new("Commits"), new("Process"), new("Process id", isANumber: true), new("Machine"),
         new("Since"), new("Held for"), new("Until")
      ],
      [
         ..Instances.SelectMany(instance => instance.Lent.Select(database => (Instance: instance, Database: database)))
                    .OrderBy(it => it.Instance.Engine).ThenBy(it => it.Database.Reservation!.Since)
                    .Select(it => RowOfTheDatabaseLent(it.Instance, it.Database))
      ],
      notes: [],
      whenEmpty: "None.");

   IReadOnlyList<string> RowOfTheDatabaseLent(SqlInstanceSnapshot instance, DatabaseSnapshot database)
   {
      var reservation = database.Reservation ?? throw new ArgumentException($"{database.Name} is {database.State}, not lent.", nameof(database));
      return
      [
         NameOf(instance), database.Name, reservation.Name, Described(instance.Pools.FirstOrDefault(it => it.Id == reservation.PoolId)?.Durability, instance),
         ..ColumnsOfTheProcess(reservation.Holder),
         TimeOf(reservation.Since), Readable(_snapshot.TakenAt - reservation.Since), TimeOf(reservation.Until)
      ];
   }

   StatusTable TableOfThePoolsOpen() => new(
      "Pools open",
      [
         new("Server"), new("Process"), new("Process id", isANumber: true), new("Machine"), new("Opened"), new("Open for"),
         new("Databases held", isANumber: true), new("Reservations last"), new("Commits")
      ],
      [..Instances.SelectMany(instance => instance.Pools.Select(pool => RowOfThePool(instance, pool)))],
      notes: [],
      whenEmpty: "None.");

   IReadOnlyList<string> RowOfThePool(SqlInstanceSnapshot instance, PoolSnapshot pool) =>
   [
      NameOf(instance), ..ColumnsOfTheProcess(pool.OpenedBy), TimeOf(pool.OpenedAt), Readable(_snapshot.TakenAt - pool.OpenedAt),
      Number(pool.DatabasesHeld), Readable(pool.ReservationLength), Described(pool.Durability, instance)
   ];

   ///<summary>The process, process id and machine columns of <paramref name="process"/>, which a client through 0.25.0-alpha doesn't name.</summary>
   static IReadOnlyList<string> ColumnsOfTheProcess(ClientProcess? process) =>
      process is null ? [NotIdentified, "", ""] : [process.Name, Number(process.Id), process.MachineName];

   StatusTable TableOfTheLendingInTheLastMinute() => new(
      "Lending in the last minute",
      [new("Databases"), ..Instances.Select(it => new StatusColumn(NameOf(it), isANumber: true))],
      [
         Counted("Lent", it => it.Lent),
         Counted("  ready with their tables", it => it.LentReadyWithTheirTables),
         Counted("  ready empty", it => it.LentReadyEmpty),
         Counted("  once prepared for their reservations", it => it.LentOncePrepared),
         Counted("  to a process keeping connections to them", it => it.LentToAProcessKeepingConnectionsToThem),
         Counted("Distinct schemas lent", it => it.DistinctSchemasLent),
         Counted("Preparations started", it => it.Prepared),
         Counted("  on an empty database", it => it.SetUpOnAnEmptyDatabase),
         Counted("  of one ready with the tables, to set its commit durability", it => it.SetToTheDurabilityAskedFor),
         Counted("  of a new database", it => it.Created),
         Counted("  of one reset from other tables", it => it.ResetFromOtherTables),
         Counted("Preparations taken over by another reservation", it => it.PreparationsTakenOver),
         Counted("Waited for one their process kept", it => it.WaitedForOneTheirProcessKept),
         Counted("  and were lent another", it => it.LentAnotherAfterTheWait),
         Counted("Came back", it => it.CameBack),
         Counted("  emptied keeping their tables", it => it.EmptiedKeepingTheirTables),
         Counted("  refused for changed tables, reset", it => it.RefusedForChangedTables),
         Counted("  reset as they had no tables", it => it.ResetAsTheyHadNoTables),
         Counted("Reservations that ended before their return", it => it.ReservationsThatEnded),
         Counted("Most pools open at once", it => it.MostPoolsOpen),
         Counted("Pools taken back as their connections ended", it => it.TakenBackAsTheirConnectionsEnded)
      ],
      [..Instances.Select(WhichMinute)],
      WhenNoInstanceIsConfigured);

   ///<summary>A row of <see cref="LendingInTheLastMinute"/>: <paramref name="what"/>, and what <paramref name="count"/> counts of each<br/>
   /// instance's last minute.</summary>
   IReadOnlyList<string> Counted(string what, Func<LendingTallySnapshot, int> count) =>
      [what, ..Instances.Select(it => it.LastMinute is {} minute ? Number(count(minute)) : "")];

   string WhichMinute(SqlInstanceSnapshot instance) => instance.LastMinute is {} minute
                                                          ? $"{NameOf(instance)}: from {TimeOf(minute.From)} to {TimeOf(minute.To)}."
                                                          : $"{NameOf(instance)}: no whole minute yet.";

   ///<summary>Writes the report as text, as the <c>status</c> command prints it.</summary>
   internal void WriteAsText(TextWriter writer)
   {
      writer.WriteLine(Title);
      var widestFact = Facts.Max(it => it.What.Length);
      foreach(var fact in Facts) writer.WriteLine($"  {fact.What.PadRight(widestFact)}  {fact.Value}");
      foreach(var table in Tables)
      {
         writer.WriteLine();
         table.WriteAsText(writer);
      }
   }

   ///<summary>The local time of <paramref name="utc"/>, with its date when that isn't the date the snapshot was taken.</summary>
   string TimeOf(DateTime utc) => utc.ToLocalTime().Date == _snapshot.TakenAt.ToLocalTime().Date
                                     ? utc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture)
                                     : DateAndTimeOf(utc);

   static string DateAndTimeOf(DateTime utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

   static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);

   ///<summary><paramref name="duration"/> as a person reads it, in its largest unit and the next: <c>250 ms</c>, <c>45 s</c>, <c>2 min 05 s</c>,<br/>
   /// <c>5 min</c>, <c>1 h 22 min</c>, <c>3 d 4 h</c>.</summary>
   static string Readable(TimeSpan duration) => duration switch
   {
      _ when duration < TimeSpan.FromSeconds(1) => string.Create(CultureInfo.InvariantCulture, $"{duration.TotalMilliseconds:0} ms"),
      _ when duration < TimeSpan.FromMinutes(1) => string.Create(CultureInfo.InvariantCulture, $"{duration.Seconds} s"),
      _ when duration < TimeSpan.FromHours(1)   => InTwoUnits(duration.Minutes, "min", duration.Seconds, "s"),
      _ when duration < TimeSpan.FromDays(1)    => InTwoUnits(duration.Hours, "h", duration.Minutes, "min"),
      _                                         => InTwoUnits(duration.Days, "d", duration.Hours, "h")
   };

   static string InTwoUnits(int inTheLarger, string largerUnit, int inTheSmaller, string smallerUnit) =>
      inTheSmaller == 0
         ? string.Create(CultureInfo.InvariantCulture, $"{inTheLarger} {largerUnit}")
         : string.Create(CultureInfo.InvariantCulture, $"{inTheLarger} {largerUnit} {inTheSmaller:00} {smallerUnit}");
}
