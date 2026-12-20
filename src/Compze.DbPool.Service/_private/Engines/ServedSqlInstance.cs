using System.Data.Common;
using System.Globalization;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool._internal.Connections;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Engines;

///<summary>A SQL instance the service may own and lend databases on, as its engine has it done: the lock that makes the service its only<br/>
/// owner, and creating, emptying and dropping the databases it lends. The service's own connections, but for the ownership connection, come<br/>
/// from driver pools, so that it starts few sessions: those to the master database, and on PostgreSQL, whose sessions can't switch<br/>
/// databases, one pool for each database it works in (<see cref="InTheDatabaseAsync"/>). Its SQL runs asynchronously, so that a statement<br/>
/// the server takes long over holds no thread of the service's.</summary>
abstract class ServedSqlInstance
{
   ///<summary>How long a statement that creates, empties or drops a database may run: long enough for a server a test suite keeps busy,<br/>
   /// and short enough that a reset waiting for a lock nobody releases ends, and its database is retired.</summary>
   static readonly TimeSpan PatienceWithAStatement = TimeSpan.FromMinutes(2);

   protected ServedSqlInstance(string masterConnectionString) => MasterConnectionString = masterConnectionString;

   ///<summary>Each SQL instance <paramref name="configuration"/> names, in the order of <see cref="SqlEngine"/>, and of the configuration within<br/>
   /// an engine: one PostgreSQL and one SQL Server instance at most, and any number of MySQL instances.</summary>
   internal static IReadOnlyList<ServedSqlInstance> EachConfiguredIn(DbPoolServiceConfiguration configuration)
   {
      var served = new List<ServedSqlInstance>();
      if(configuration.PostgreSql is {} postgreSql) served.Add(new ServedPgSqlInstance(postgreSql, configuration.HowLongTheServiceKeepsAnIdleSessionInADatabase));
      served.AddRange(configuration.MySql.Select(mySql => new ServedMySqlInstance(mySql)));
      if(configuration.MicrosoftSql is {} microsoftSql) served.Add(new ServedMsSqlInstance(microsoftSql, configuration.MicrosoftSqlWindowsAuthenticationOnThisMachine, configuration.MicrosoftSqlDatabaseFolder));
      if(served.GroupBy(it => it.Description).FirstOrDefault(it => it.Count() > 1) is {} namedTwice)
         throw new ArgumentException($"The configuration names {namedTwice.Key} more than once: a service owns each SQL instance once.", nameof(configuration));
      return served;
   }

   ///<summary>A login that may create and drop databases, to the instance's master database.</summary>
   protected string MasterConnectionString { get; }

   internal abstract SqlEngine Engine { get; }

   ///<summary>Where the service reaches the instance, as its master connection string names it: <c>host:port</c> for PostgreSQL and MySQL, SQL<br/>
   /// Server's data source, such as <c>localhost</c> or <c>tcp:192.168.0.11,1433</c>. Never its credentials.</summary>
   internal abstract string Address { get; }

   ///<summary>The instance as a log names it: its engine and <see cref="Address"/>, such as <c>PostgreSQL at localhost:5432</c>, never its<br/>
   /// credentials.</summary>
   internal abstract string Description { get; }

   ///<summary>A new, closed connection to the instance's master database that no driver pool shares: the ownership connection, which holds<br/>
   /// the lock named <paramref name="lockName"/>. When it ends, the lock ends with it. It goes by<br/>
   /// <see cref="NameOfTheOwnershipConnection"/>, as the application connected, so that it can be told from the service's other connections,<br/>
   /// and another service that finds the lock held can name the service that holds it.</summary>
   internal abstract DbConnection NewOwnershipConnection(string lockName);

   ///<summary>The name the ownership connection of the lock <paramref name="lockName"/> goes by: the lock's name, this machine's, and this<br/>
   /// process's id, such as <c>Compze.DbPool:compze_dbpool on THREADRIPPER, process 32456</c>. PostgreSQL keeps the first 63 characters.</summary>
   protected static string NameOfTheOwnershipConnection(string lockName) => $"{lockName} on {Environment.MachineName}, process {Environment.ProcessId}";

   ///<summary>The session that holds the lock named <paramref name="lockName"/>, as the instance tells it, run on <paramref name="connection"/>:<br/>
   /// the name its connection goes by, and where it connected from. Another service's, when this one couldn't take the lock.</summary>
   internal async Task<string> DescriptionOfTheSessionHoldingTheLockAsync(DbConnection connection, string lockName, CancellationToken cancellationToken)
   {
      using var command = connection.CreateCommand();
#pragma warning disable CA2100 //review: The lock's name is the pool's name, which DbPoolServiceConfiguration requires to match ^[a-z][a-z0-9_]{0,39}$, after a constant prefix.
      command.CommandText = SqlThatSelectsTheSessionHoldingTheLock(lockName);
#pragma warning restore CA2100
      using var reader = await command.ExecuteReaderAsync(cancellationToken).caf();
      if(!await reader.ReadAsync(cancellationToken).caf()) return "a connection that has ended since";
      var connectionName = await reader.IsDBNullAsync(0, cancellationToken).caf() ? "a connection that goes by no name" : $"the connection '{reader.GetString(0)}'";
      return $"{connectionName}, from {reader.GetString(1)}";
   }

   ///<summary>SQL that selects the session that holds the lock named <paramref name="lockName"/>, if any: the name its connection goes by,<br/>
   /// and where it connected from.</summary>
   protected abstract string SqlThatSelectsTheSessionHoldingTheLock(string lockName);

   ///<summary>Takes the lock named <paramref name="lockName"/> on the session of <paramref name="ownershipConnection"/>, without waiting:<br/>
   /// returns whether it did, false when another session holds it.</summary>
   internal async Task<bool> TryTakeTheLockAsync(DbConnection ownershipConnection, string lockName, CancellationToken cancellationToken)
   {
      using var command = ownershipConnection.CreateCommand();
#pragma warning disable CA2100 //review: The lock's name is the pool's name, which DbPoolServiceConfiguration requires to match ^[a-z][a-z0-9_]{0,39}$, after a constant prefix.
      command.CommandText = SqlThatTriesToTakeTheLock(lockName);
#pragma warning restore CA2100
      return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken).caf(), CultureInfo.InvariantCulture) == 1;
   }

   ///<summary>SQL that takes the lock named <paramref name="lockName"/> on the connection's session, without waiting, and selects 1 when it<br/>
   /// did and 0 when another session holds it.</summary>
   protected abstract string SqlThatTriesToTakeTheLock(string lockName);

   ///<summary>The connection string the users of a pool whose process runs <paramref name="borrower"/>, and whose databases commit with<br/>
   /// <paramref name="durability"/>, connect to <paramref name="databaseName"/> with: by default, with the master connection string's login,<br/>
   /// wherever the process runs, whatever the durability, which the database itself, or the server, decides.</summary>
   internal virtual string ConnectionStringFor(string databaseName, WhereTheBorrowerRuns borrower, CommitDurability durability) => ConnectionStringWithTheMasterLoginTo(databaseName);

   ///<summary>The connection string to <paramref name="databaseName"/> with the master connection string's login.</summary>
   protected abstract string ConnectionStringWithTheMasterLoginTo(string databaseName);

   ///<summary>How the instance's commits wait for the disk, as its server is set up now: see <see cref="ServerCommitDurability"/>.</summary>
   internal abstract Task<ServerCommitDurability> CommitDurabilityAsync(CancellationToken cancellationToken);

   ///<summary>The commit durability a database of the instance must itself be set to for a pool that asks for <paramref name="poolsDurability"/>:<br/>
   /// by default none, null, where the pool's commits get their durability otherwise, as from the connection string a PostgreSQL pool is<br/>
   /// lent, or from the server of a MySQL database. A SQL Server database keeps one of its own.</summary>
   internal virtual CommitDurability? GetRequiredDatabaseDurability(CommitDurability poolsDurability) => null;

   ///<summary>The commit durability a database that the service made empty, by creating or resetting it, is itself set to: the one a pool that<br/>
   /// asks for <see cref="CommitDurability.Fastest"/>, as most do, needs of it, so that lending it to one sets nothing.</summary>
   internal CommitDurability? DurabilityOfAnEmptyDatabase => GetRequiredDatabaseDurability(CommitDurability.Fastest);

   ///<summary>Sets the database <paramref name="databaseName"/> to commit with <paramref name="durability"/>, one that<br/>
   /// <see cref="GetRequiredDatabaseDurability"/> gives.</summary>
   internal Task SetTheCommitDurabilityAsync(string databaseName, CommitDurability? durability, CancellationToken cancellationToken) =>
      StatementsSettingTheDatabaseToCommit(durability) is { Count: > 0 } statements
         ? InTheDatabaseAsync(databaseName, connection => ExecuteEachAsync(connection, statements, cancellationToken), cancellationToken)
         : Task.CompletedTask;

   ///<summary>The statements that set the database they run in to commit with <paramref name="durability"/>, one that<br/>
   /// <see cref="GetRequiredDatabaseDurability"/> gives, and change nothing in one set so already: so that a returned database commits as it was<br/>
   /// set up to, whatever its borrower set it to. None where a borrower can set no durability on a database.</summary>
   protected abstract IReadOnlyList<string> StatementsSettingTheDatabaseToCommit(CommitDurability? durability);

   ///<summary>Creates the database, or empties it if it exists.</summary>
   internal abstract Task CreateEmptyDatabaseAsync(string databaseName, CancellationToken cancellationToken);

   ///<summary>Empties the database, and sets it to commit with <see cref="DurabilityOfAnEmptyDatabase"/>: see<br/>
   /// <see cref="StatementsSettingTheDatabaseToCommit"/>.</summary>
   internal abstract Task ResetDatabaseAsync(string databaseName, CancellationToken cancellationToken);

   ///<summary>Creates the tables of a pool's schema in the empty database <paramref name="databaseName"/>: runs <paramref name="statements"/>, each<br/>
   /// a command of its own, in their order.</summary>
   internal Task SetUpAsync(string databaseName, IReadOnlyList<string> statements, CancellationToken cancellationToken) =>
      InTheDatabaseAsync(databaseName, connection => ExecuteEachAsync(connection, statements, cancellationToken), cancellationToken);

   ///<summary>What the database <paramref name="databaseName"/> holds besides its rows: what <see cref="QueriesSelectingTheCatalog"/> select.</summary>
   internal async Task<DatabaseCatalog> CatalogOfAsync(string databaseName, CancellationToken cancellationToken)
   {
      var lines = new List<string>();
      await InTheDatabaseAsync(databaseName, async connection =>
      {
         foreach(var query in QueriesSelectingTheCatalog) lines.AddRange(await LinesSelectedAsync(connection, query, cancellationToken).caf());
      }, cancellationToken).caf();
      return new DatabaseCatalog(lines);
   }

   ///<summary>Empties the tables of <paramref name="databaseName"/> in place and restarts the numbering of rows where the engine does so<br/>
   /// cheaply. Restores the <paramref name="durability"/> it was set up with.</summary>
   internal Task EmptyAsync(string databaseName, CommitDurability? durability, CancellationToken cancellationToken) =>
      InTheDatabaseAsync(databaseName, async connection =>
      {
         var emptyTables = await StatementsEmptyingTablesAsync(connection, cancellationToken).caf();
         await ExecuteEachAsync(connection, [..emptyTables, ..StatementsRestartingTheRowNumbers, ..StatementsSettingTheDatabaseToCommit(durability)], cancellationToken).caf();
      }, cancellationToken);

   ///<summary>Runs <paramref name="work"/> on an open connection whose current database is <paramref name="databaseName"/>, which no other work<br/>
   /// of the service shares meanwhile, from a driver pool of the service's: so that the service's work in a database, such as checking and<br/>
   /// emptying it once its borrower returns it, starts no session of its own for each step.</summary>
   protected abstract Task InTheDatabaseAsync(string databaseName, Func<DbConnection, Task> work, CancellationToken cancellationToken);

   ///<summary>Queries that select a row for each object of the database they run in, and for each column, index and constraint of its tables,<br/>
   /// such that the same schema selects the same rows. Each is a query of its own, as are its columns, which the catalog joins, so that no<br/>
   /// engine needs to make one type or collation of what its catalog keeps in several.</summary>
   protected abstract IReadOnlyList<string> QueriesSelectingTheCatalog { get; }

   ///<summary>SQL that selects each table, quoted for use in a statement, with whatever else<br/>
   /// <see cref="StatementsEmptyingTablesAsync"/> needs to decide how to empty it.</summary>
   protected abstract string SelectTheTables { get; }

   ///<summary>SQL that selects each foreign key of the database it runs in as two names, quoted as <see cref="SelectTheTables"/> quotes them:<br/>
   /// the table that references, and the table it references.</summary>
   protected abstract string SelectTheForeignKeys { get; }

   protected virtual async Task<IReadOnlyList<string>> StatementsEmptyingTablesAsync(DbConnection connection, CancellationToken cancellationToken)
   {
      var tables = await LinesSelectedAsync(connection, SelectTheTables, cancellationToken).caf();
      var referencedBy = await TablesReferencingEachTableAsync(connection, cancellationToken).caf();
      return StatementsDeletingEveryRowOf(TablesReferencingOthersFirst(tables, referencedBy));
   }

   ///<summary>The statements that delete every row of <paramref name="tables"/>, which reference those after them, if any, not those before.</summary>
   protected virtual IReadOnlyList<string> StatementsDeletingEveryRowOf(IReadOnlyList<string> tables) => [..tables.Select(table => $"DELETE FROM {table}")];

   ///<summary>The statements that restart the numbering of the rows, as their identity columns or sequences give them, once the rows are deleted.</summary>
   protected abstract IReadOnlyList<string> StatementsRestartingTheRowNumbers { get; }

   ///<summary><paramref name="tables"/> ordered so that each table comes before every table it references: deleting their rows in that order<br/>
   /// deletes no row another references. A table that references itself is no matter: the engines that check a reference at the end of<br/>
   /// the statement check it once the statement has deleted every row.</summary>
   protected static IReadOnlyList<string> TablesReferencingOthersFirst(IEnumerable<string> tables, ILookup<string, string> referencedBy)
   {
      var ordered = new List<string>();
      var left = tables.ToHashSet(StringComparer.Ordinal);
      while(left.Count > 0)
      {
         var referencedByNoneLeft = left.Where(table => referencedBy[table].All(referencing => !left.Contains(referencing))).ToList();
         if(referencedByNoneLeft.Count == 0) throw new InvalidOperationException($"The foreign keys of these tables reference each other in a circle: {string.Join(", ", left)}.");
         ordered.AddRange(referencedByNoneLeft);
         left.ExceptWith(referencedByNoneLeft);
      }

      return ordered;
   }

   ///<summary>For each table, the other tables that reference it through a foreign key.</summary>
   protected async Task<ILookup<string, string>> TablesReferencingEachTableAsync(DbConnection connection, CancellationToken cancellationToken)
   {
      using var command = CommandOn(connection, SelectTheForeignKeys);
      using var reader = await command.ExecuteReaderAsync(cancellationToken).caf();
      var references = new List<(string Referencing, string Referenced)>();
      while(await reader.ReadAsync(cancellationToken).caf()) references.Add((reader.GetString(0), reader.GetString(1)));
      return references.Where(it => it.Referencing != it.Referenced).ToLookup(it => it.Referenced, it => it.Referencing);
   }

   ///<summary>A line for each row <paramref name="sql"/> selects: its columns that aren't null, separated by a space.</summary>
   static async Task<IReadOnlyList<string>> LinesSelectedAsync(DbConnection connection, string sql, CancellationToken cancellationToken)
   {
      using var command = CommandOn(connection, sql);
      using var reader = await command.ExecuteReaderAsync(cancellationToken).caf();
      var lines = new List<string>();
      while(await reader.ReadAsync(cancellationToken).caf())
         lines.Add(string.Join(' ', Enumerable.Range(0, reader.FieldCount)
                                             .Where(column => !reader.IsDBNull(column))
                                             .Select(column => Convert.ToString(reader.GetValue(column), CultureInfo.InvariantCulture))));
      return lines;
   }

   ///<summary>Ends each user session that holds a lock in the database <paramref name="databaseName"/>, and with it its connection: a lock it<br/>
   /// took, such as an advisory or application lock, or one of a transaction it left open. Returns how the server described each one it ended:<br/>
   /// the name its connection goes by and where it connected from. A connection that sits idle in a client's pool holds no lock, so it stays,<br/>
   /// and so do the server's own sessions, which its background work runs on, and which can't be ended.</summary>
   ///<remarks>A pool returns a database while such a session still uses it when its user has a bug: the session's locks would keep the<br/>
   /// service's emptying of the database waiting, and its user would go on using the database the service lends to the next pool.</remarks>
   internal async Task<IReadOnlyList<string>> EndTheSessionsHoldingLocksInAsync(string databaseName, CancellationToken cancellationToken)
   {
      var sessions = new List<(long Id, string Description)>();
      var connection = NewConnectionToTheMasterDatabase();
      await using(connection.caf())
      {
         await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
         using var command = CommandOn(connection, SqlThatSelectsTheUserSessionsHoldingLocksIn(databaseName));
         using var reader = await command.ExecuteReaderAsync(cancellationToken).caf();
         while(await reader.ReadAsync(cancellationToken).caf())
         {
            var connectionName = await reader.IsDBNullAsync(1, cancellationToken).caf() || reader.GetString(1).Length == 0 ? "a connection that goes by no name" : $"the connection '{reader.GetString(1)}'";
            sessions.Add((Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture), $"{connectionName}, from {reader.GetString(2)}"));
         }
      }

      var ended = new List<string>();
      foreach(var session in sessions)
         if(await TryToEndTheSessionIfItStillHoldsALockInAsync(session.Id, databaseName, cancellationToken).caf())
            ended.Add(session.Description);
      return ended;
   }

   ///<summary>SQL that selects each user session, not one of the server's own, but the one it runs on, that holds a lock in the database<br/>
   /// <paramref name="databaseName"/>: its id, by which <see cref="TryToEndTheSessionIfItStillHoldsALockInAsync"/> ends it, the name its<br/>
   /// connection goes by, and where it connected from.</summary>
   protected abstract string SqlThatSelectsTheUserSessionsHoldingLocksIn(string databaseName);

   ///<summary>Ends the session with the id <paramref name="sessionId"/>, and with it its connection, if it is still a user session that holds a<br/>
   /// lock in the database <paramref name="databaseName"/>: returns whether it did.</summary>
   ///<remarks>Since it was selected, the session may have ended, and SQL Server and PostgreSQL may have given its id to a new session, such as<br/>
   /// a test's that connected to its own database a moment later: that one holds no lock in this database, and goes on.</remarks>
   internal abstract Task<bool> TryToEndTheSessionIfItStillHoldsALockInAsync(long sessionId, string databaseName, CancellationToken cancellationToken);

   ///<summary>Drops the database unless a connection to it is open: returns whether it no longer exists.</summary>
   internal abstract Task<bool> TryDropUnusedDatabaseAsync(string databaseName, CancellationToken cancellationToken);

   ///<summary>SQL that selects the name of every database on the instance.</summary>
   protected abstract string SelectTheNameOfEveryDatabase { get; }

   ///<summary>A new connection to the master database, from the driver's pool of the service's own connections there, which the server shows<br/>
   /// as the application <see cref="ApplicationNameOfTheServicesConnections"/>'s. So the service logs in a few times in its life, rather than<br/>
   /// for each statement: a password login to SQL Server 2025 costs the server about 200 ms of processor time.</summary>
   protected abstract DbConnection NewConnectionToTheMasterDatabase();

   ///<summary>The name the server shows the service's own connections by, but for the ownership connection's.</summary>
   protected const string ApplicationNameOfTheServicesConnections = "Compze.DbPool.Service";

   ///<summary>The names of the databases on the instance whose names start with <paramref name="prefix"/>.</summary>
   internal async Task<IReadOnlyList<string>> NamesOfDatabasesStartingWithAsync(string prefix, CancellationToken cancellationToken)
   {
      var connection = NewConnectionToTheMasterDatabase();
      await using(connection.caf())
      {
         await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
         using var command = CommandOn(connection, SelectTheNameOfEveryDatabase);
         using var reader = await command.ExecuteReaderAsync(cancellationToken).caf();
         var names = new List<string>();
         while(await reader.ReadAsync(cancellationToken).caf()) names.Add(reader.GetString(0));
         return [..names.Where(name => name.StartsWith(prefix, StringComparison.Ordinal))];
      }
   }

   ///<summary>Runs <paramref name="sql"/> on the master database.</summary>
   protected async Task ExecuteOnMasterAsync(string sql, CancellationToken cancellationToken)
   {
      var connection = NewConnectionToTheMasterDatabase();
      await using(connection.caf()) await ExecuteAsync(connection, sql, cancellationToken).caf();
   }

   ///<summary>Runs <paramref name="sql"/> on <paramref name="connection"/>, which it opens.</summary>
   protected static async Task ExecuteAsync(DbConnection connection, string sql, CancellationToken cancellationToken)
   {
      await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
      using var command = CommandOn(connection, sql);
      await command.ExecuteNonQueryAsync(cancellationToken).caf();
   }

   ///<summary>Runs each of <paramref name="statements"/> as a command of its own on <paramref name="connection"/>, which is open, in their order.</summary>
   protected static async Task ExecuteEachAsync(DbConnection connection, IReadOnlyList<string> statements, CancellationToken cancellationToken)
   {
      foreach(var statement in statements)
      {
         using var command = CommandOn(connection, statement);
         await command.ExecuteNonQueryAsync(cancellationToken).caf();
      }
   }

   ///<summary>Runs <paramref name="sql"/> on the master database, and returns the values of the one row it selects, as text.</summary>
   protected async Task<IReadOnlyList<string>> ValuesSelectedOnMasterAsync(string sql, CancellationToken cancellationToken)
   {
      var connection = NewConnectionToTheMasterDatabase();
      await using(connection.caf())
      {
         await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
         using var command = CommandOn(connection, sql);
         using var reader = await command.ExecuteReaderAsync(cancellationToken).caf();
         if(!await reader.ReadAsync(cancellationToken).caf()) throw new InvalidOperationException($"{Description} selected no row for: {sql}");
         return [..Enumerable.Range(0, reader.FieldCount).Select(column => Convert.ToString(reader.GetValue(column), CultureInfo.InvariantCulture) ?? "")];
      }
   }

   ///<summary>Runs <paramref name="sql"/> on the master database, and returns the number it selects.</summary>
   protected async Task<long> ScalarOnMasterAsync(string sql, CancellationToken cancellationToken)
   {
      var connection = NewConnectionToTheMasterDatabase();
      await using(connection.caf())
      {
         await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
         using var command = CommandOn(connection, sql);
         return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken).caf(), CultureInfo.InvariantCulture);
      }
   }

   protected static DbCommand CommandOn(DbConnection connection, string sql)
   {
      var command = connection.CreateCommand();
#pragma warning disable CA2100 //rationale:violation-approved:Magnus-2026-12-10: Where the service runs its SQL: built from constants, the pool's name, which DbPoolServiceConfiguration requires to match ^[a-z][a-z0-9_]{0,39}$, and its databases' names, which it makes from that; and, by design, the schema statements a pool's clients send, which run with the master login and so can reach the whole instance. The service trusts whoever reaches its port, as its README says.
      command.CommandText = sql;
#pragma warning restore CA2100
      command.CommandTimeout = (int)PatienceWithAStatement.TotalSeconds;
      return command;
   }
}
