using System.Data.Common;
using Compze.DbPool.ServiceClient._internal;
using Compze.Threading.Tasks;
using Microsoft.Data.SqlClient;

namespace Compze.DbPool.Service._private.Engines;

///<summary>A SQL Server instance the service lends databases on. Its lock is an application lock in <c>master</c>, owned by the session.</summary>
sealed class ServedMsSqlInstance : ServedSqlInstanceWhoseSessionsSwitchDatabases
{
   ///<summary>Whether a pool whose process runs on Windows on this machine is lent a connection with Windows authentication: see<br/>
   /// <see cref="DbPoolServiceConfiguration.MicrosoftSqlWindowsAuthenticationOnThisMachine"/>.</summary>
   readonly bool _windowsAuthenticationOnThisMachine;

   ///<summary>The folder in which the service creates its databases' files, or null for the instance's default folder: see<br/>
   /// <see cref="DbPoolServiceConfiguration.MicrosoftSqlDatabaseFolder"/>.</summary>
   readonly string? _databaseFolder;

   ///<summary>Lets the creations of databases on SQL Server, <see cref="CreateAsync"/>, run one at a time in this process: the service serves<br/>
   /// one SQL Server instance, and the services the specifications start in one process share one.</summary>
   ///<remarks>SQL Server's CREATE DATABASE copies the model database while it holds a lock on it, and a CREATE DATABASE that can't take that<br/>
   /// lock in time fails, with error 1807, "Could not obtain exclusive lock on database 'model'". On a GitHub Windows runner's LocalDB,<br/>
   /// whose model is on a slow drive, one creation took 38 seconds, the creations begun beside it waited for one another, and one failed so<br/>
   /// after 27 seconds: the service retired its database, and refused a test one (2026-12-10). The ALTER DATABASE statements of the<br/>
   /// creations that had succeeded waited for those under way too, up to 76 seconds. One at a time, a creation waits here, where nothing<br/>
   /// times out, rather than on model's lock.</remarks>
   static readonly SemaphoreSlim OneCreationAtATime = new(1, 1);

   internal ServedMsSqlInstance(string masterConnectionString, bool windowsAuthenticationOnThisMachine, string? databaseFolder) : base(masterConnectionString)
   {
      _windowsAuthenticationOnThisMachine = windowsAuthenticationOnThisMachine;
      _databaseFolder = databaseFolder;
   }

   internal override SqlEngine Engine => SqlEngine.MicrosoftSql;

   internal override string Address => new SqlConnectionStringBuilder(MasterConnectionString).DataSource;

   internal override string Description => $"SQL Server at {Address}";

   internal override DbConnection NewOwnershipConnection(string lockName) =>
      new SqlConnection(new SqlConnectionStringBuilder(MasterConnectionString) { Pooling = false, InitialCatalog = "master", ApplicationName = NameOfTheOwnershipConnection(lockName) }.ConnectionString);

   protected override DbConnection NewConnectionToTheMasterDatabase() =>
      new SqlConnection(new SqlConnectionStringBuilder(MasterConnectionString) { Pooling = true, InitialCatalog = MasterDatabase, ApplicationName = ApplicationNameOfTheServicesConnections }.ConnectionString);

   protected override string SqlThatTriesToTakeTheLock(string lockName) => $"""
                                                                DECLARE @result int;
                                                                EXEC @result = sp_getapplock @Resource = '{lockName}', @LockMode = 'Exclusive', @LockOwner = 'Session', @LockTimeout = 0, @DbPrincipal = 'public';
                                                                SELECT CASE WHEN @result >= 0 THEN 1 ELSE 0 END;
                                                                """;

   ///<summary>An application lock shows its name only cut short and hashed, so the session is found by the name of its connection, among those<br/>
   /// that hold an application lock: the lock's name, followed by the machine and process of a service of this version, or alone for a<br/>
   /// service of version 0.1.0.</summary>
   protected override string SqlThatSelectsTheSessionHoldingTheLock(string lockName) => $"""
                                                                                SELECT sessions.program_name, sessions.host_name
                                                                                FROM sys.dm_exec_sessions sessions
                                                                                WHERE (sessions.program_name = '{lockName}' OR sessions.program_name LIKE '{lockName} on %')
                                                                                  AND EXISTS (SELECT 1 FROM sys.dm_tran_locks locks
                                                                                              WHERE locks.request_session_id = sessions.session_id AND locks.resource_type = 'APPLICATION' AND locks.request_status = 'GRANT')
                                                                                """;

   ///<remarks>Every session that uses a database holds a shared lock on the database itself, idle or not, so that one doesn't count: any other<br/>
   /// lock in the database is an application lock or a lock of a transaction.<br/>
   /// Only when a session is connected to the database: <c>sys.dm_tran_locks</c> lists every lock of the instance, whatever the query asks<br/>
   /// for, which took 70 ms while a test suite ran on threadripper's SQL Server, against half a millisecond for the sessions connected to<br/>
   /// a database (2026-12-05). A pool closes its idle connections to a database as it returns it, so only a connection still open, such<br/>
   /// as a leaked one, leaves a session there.<br/>
   /// A session with <c>is_user_process = 0</c> is one of the server's own, which its background work runs on, such as an asynchronous update<br/>
   /// of statistics: it may hold a lock in the database, and KILL refuses it.</remarks>
   ///<remarks>The locks are listed once, into a table, and only then matched with the sessions: so that no plan can list them again for each<br/>
   /// session. Joined with <c>sys.dm_exec_sessions</c> in one query, they were, by the plan SQL Server kept from when the instance held few<br/>
   /// locks, as when the service starts: on threadripper on 2026-12-05, under two test suites, a look took up to 45 seconds and 19 seconds of<br/>
   /// processor time, and the returns of databases waiting for it were refused.</remarks>
   protected override string SqlThatSelectsTheUserSessionsHoldingLocksIn(string databaseName) => $"""
      SET NOCOUNT ON;
      IF EXISTS (SELECT 1 FROM sys.dm_exec_sessions WHERE database_id = DB_ID('{databaseName}') AND session_id <> @@SPID)
      BEGIN
         DECLARE @holding TABLE (session_id int PRIMARY KEY);
         INSERT INTO @holding SELECT DISTINCT locks.request_session_id FROM sys.dm_tran_locks locks WHERE locks.request_session_id <> @@SPID AND {LocksOfTheDatabase(databaseName)};
         SELECT sessions.session_id, sessions.program_name, COALESCE(sessions.host_name, 'a host that goes by no name')
         FROM @holding holding JOIN sys.dm_exec_sessions sessions ON sessions.session_id = holding.session_id
         WHERE sessions.is_user_process = 1;
      END
      """;

   ///<remarks>The check and the KILL are one batch, so that the session KILL ends is the one that holds the lock: one with the same id that<br/>
   /// holds no lock in the database is a new session. A session that ends between the check and the KILL fails it with error 6106.<br/>
   /// The session and its locks are checked apart, so that no plan lists the instance's locks for each of its sessions.</remarks>
   internal override async Task<bool> TryToEndTheSessionIfItStillHoldsALockInAsync(long sessionId, string databaseName, CancellationToken cancellationToken) =>
      await ScalarOnMasterAsync($"""
                                IF EXISTS (SELECT 1 FROM sys.dm_exec_sessions sessions WHERE sessions.session_id = {sessionId} AND sessions.is_user_process = 1)
                                   AND EXISTS (SELECT 1 FROM sys.dm_tran_locks locks WHERE locks.request_session_id = {sessionId} AND {LocksOfTheDatabase(databaseName)})
                                BEGIN
                                   BEGIN TRY
                                      KILL {sessionId};
                                      SELECT 1;
                                   END TRY
                                   BEGIN CATCH
                                      IF ERROR_NUMBER() <> 6106 THROW;
                                      SELECT 0;
                                   END CATCH
                                END
                                ELSE SELECT 0;
                                """, cancellationToken).caf() == 1;

   ///<summary>The locks of <c>sys.dm_tran_locks</c>, as <c>locks</c>, that a session holds in the database <paramref name="databaseName"/>,<br/>
   /// other than the shared lock on the database itself that every session using it holds.</summary>
   static string LocksOfTheDatabase(string databaseName) =>
      $"locks.resource_database_id = DB_ID('{databaseName}') AND NOT (locks.resource_type = 'DATABASE' AND locks.request_mode = 'S')";

   ///<summary>With Windows authentication, and no user or password, for a pool whose process runs on Windows on this machine, when the service<br/>
   /// is configured to: it logs in as the process's Windows account. With the master connection string's login otherwise.</summary>
   internal override string ConnectionStringFor(string databaseName, WhereTheBorrowerRuns borrower, CommitDurability durability) =>
      _windowsAuthenticationOnThisMachine && borrower == WhereTheBorrowerRuns.OnWindowsOnThisMachine
         ? WithWindowsAuthentication(new SqlConnectionStringBuilder(ConnectionStringWithTheMasterLoginTo(databaseName))).ConnectionString
         : ConnectionStringWithTheMasterLoginTo(databaseName);

   ///<summary>With the driver's pool of up to 100 connections, as production code gets, and as the databases on PostgreSQL and MySQL have.</summary>
   protected override string ConnectionStringWithTheMasterLoginTo(string databaseName) =>
      new SqlConnectionStringBuilder(MasterConnectionString) { InitialCatalog = databaseName }.ConnectionString;

   ///<summary><paramref name="connectionString"/>, logging in as the Windows account of the process that connects with it, rather than as the<br/>
   /// login it names, with whatever authentication it names.</summary>
   static SqlConnectionStringBuilder WithWindowsAuthentication(SqlConnectionStringBuilder connectionString)
   {
      connectionString.Remove("User ID");
      connectionString.Remove("Password");
      connectionString.Remove("Authentication");
      connectionString.IntegratedSecurity = true;
      return connectionString;
   }

   internal override async Task CreateEmptyDatabaseAsync(string databaseName, CancellationToken cancellationToken)
   {
      if(await ScalarOnMasterAsync($"SELECT COUNT(*) FROM sys.databases WHERE name = '{databaseName}'", cancellationToken).caf() != 0)
         await ResetDatabaseAsync(databaseName, cancellationToken).caf();
      else
         await CreateAsync(databaseName, cancellationToken).caf();
   }

   ///<summary>Creates the database <paramref name="databaseName"/>, with the options of the service's databases, once no other creation of<br/>
   /// the service's runs: see <see cref="OneCreationAtATime"/>.</summary>
   ///<remarks>With AUTO_CLOSE off, which SQL Server Express, and so LocalDB, turns on for each database it creates, whatever the model<br/>
   /// database has: it then shuts the database down as its last connection closes, and the next login waits while it starts it up again.<br/>
   /// On a GitHub Windows runner's LocalDB, Compze's suite had each database started up again up to 6 times, and a login timed out after<br/>
   /// 15 seconds in its post-login phase, where that wait is (2026-12-09).</remarks>
   async Task CreateAsync(string databaseName, CancellationToken cancellationToken)
   {
      await OneCreationAtATime.WaitAsync(cancellationToken).caf();
      try
      {
         await ExecuteOnMasterAsync($"""
                                   CREATE DATABASE [{databaseName}]{InTheDatabaseFolder(databaseName)}
                                   ALTER DATABASE [{databaseName}] SET RECOVERY SIMPLE;
                                   ALTER DATABASE [{databaseName}] SET AUTO_CLOSE OFF;
                                   ALTER DATABASE [{databaseName}] SET READ_COMMITTED_SNAPSHOT ON;
                                   ALTER DATABASE [{databaseName}] SET DELAYED_DURABILITY = {DelayedDurabilityFor(DurabilityOfAnEmptyDatabase)}
                                   """, cancellationToken).caf();
      }
      finally
      {
         OneCreationAtATime.Release();
      }
   }

   ///<summary>The clause of CREATE DATABASE that names the files of the database <paramref name="databaseName"/> in<br/>
   /// <see cref="_databaseFolder"/>: none, for the instance's default folder, when no folder is configured. The folder's own separator, a<br/>
   /// slash for SQL Server on Linux, joins it to the files' names.</summary>
   string InTheDatabaseFolder(string databaseName)
   {
      if(_databaseFolder == null) return "";
      var separator = _databaseFolder.Contains('/', StringComparison.Ordinal) && !_databaseFolder.Contains('\\', StringComparison.Ordinal) ? '/' : '\\';
      var prefix = _databaseFolder.TrimEnd('/', '\\').Replace("'", "''", StringComparison.Ordinal) + separator + databaseName;
      return $" ON (NAME = [{databaseName}], FILENAME = N'{prefix}.mdf') LOG ON (NAME = [{databaseName}_log], FILENAME = N'{prefix}_log.ldf')";
   }

   ///<summary>Empties the database in place when possible, keeping idle connections open for the next borrower. When<br/>
   /// <see cref="MsSqlDropAllObjects.TryResetInPlace"/> declines, the service needs the database to itself to replace it.</summary>
   internal override async Task ResetDatabaseAsync(string databaseName, CancellationToken cancellationToken)
   {
      var resetInPlace = false;
      await InTheDatabaseAsync(databaseName, async connection =>
      {
         using var command = CommandOn(connection, MsSqlDropAllObjects.TryResetInPlace);
         resetInPlace = (bool)(await command.ExecuteScalarAsync(cancellationToken).caf())!;
         if(resetInPlace) await ExecuteEachAsync(connection, StatementsSettingTheDatabaseToCommit(DurabilityOfAnEmptyDatabase), cancellationToken).caf();
      }, cancellationToken).caf();

      if(resetInPlace) return;
      await ExecuteOnMasterAsync($"""
                                 ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                                 DROP DATABASE [{databaseName}];
                                 """, cancellationToken).caf();
      await CreateAsync(databaseName, cancellationToken).caf();
   }

   ///<summary>As the model database is set up, which each new database copies: its <c>DELAYED_DURABILITY</c>, <c>FORCED</c> for<br/>
   /// <see cref="CommitDurability.Delayed"/>, else <see cref="CommitDurability.Full"/>. <c>ALLOWED</c> delays only the commits that ask to be<br/>
   /// delayed, which no pool's users do.</summary>
   internal override async Task<ServerCommitDurability> CommitDurabilityAsync(CancellationToken cancellationToken)
   {
      var model = (await ValuesSelectedOnMasterAsync("SELECT delayed_durability_desc FROM sys.databases WHERE name = 'model'", cancellationToken).caf())[0];
      return new ServerCommitDurability(model == "FORCED" ? CommitDurability.Delayed : CommitDurability.Full, aPoolMayChoose: true, $"model's DELAYED_DURABILITY = {model}");
   }

   ///<summary>A SQL Server database commits as its own <c>DELAYED_DURABILITY</c> says, which the service sets as the pool asks:<br/>
   /// <see cref="CommitDurability.Delayed"/> for one that asks for <see cref="CommitDurability.Fastest"/>.</summary>
   internal override CommitDurability? GetRequiredDatabaseDurability(CommitDurability poolsDurability) =>
      poolsDurability == CommitDurability.Fastest ? CommitDurability.Delayed : poolsDurability;

   ///<summary>Sets the database's <c>DELAYED_DURABILITY</c>: <c>DISABLED</c> for <see cref="CommitDurability.Full"/>, <c>FORCED</c> for<br/>
   /// <see cref="CommitDurability.Delayed"/>. Setting it waits for no other session in the database.</summary>
   protected override IReadOnlyList<string> StatementsSettingTheDatabaseToCommit(CommitDurability? durability) =>
   [
      $"""
       DECLARE @durability nvarchar(60) = N'{DelayedDurabilityFor(durability)}';
       IF (SELECT delayed_durability_desc FROM sys.databases WHERE database_id = DB_ID()) <> @durability
       BEGIN
          DECLARE @setIt nvarchar(max) = N'ALTER DATABASE CURRENT SET DELAYED_DURABILITY = ' + @durability;
          EXEC sp_executesql @setIt;
       END
       """
   ];

   ///<summary>The <c>DELAYED_DURABILITY</c> of a database that commits with <paramref name="durability"/>, one that<br/>
   /// <see cref="GetRequiredDatabaseDurability"/> gives.</summary>
   static string DelayedDurabilityFor(CommitDurability? durability) => durability switch
   {
      CommitDurability.Full    => "DISABLED",
      CommitDurability.Delayed => "FORCED",
      _                        => throw new ArgumentOutOfRangeException(nameof(durability), durability, "A SQL Server database itself commits Full or Delayed.")
   };

   protected override string StatementSwitchingInto(string databaseName) => $"USE [{databaseName}];";

   protected override string MasterDatabase => "master";

   protected override void ClearThePoolOf(DbConnection connection) => SqlConnection.ClearPool((SqlConnection)connection);

   protected override IReadOnlyList<string> QueriesSelectingTheCatalog { get; } =
   [
      MsSqlDropAllObjects.ObjectsOutsideSysObjects,
      "SELECT 'object', SCHEMA_NAME(schema_id), name, type FROM sys.objects WHERE is_ms_shipped = 0",
      """
      SELECT 'column', SCHEMA_NAME(objects.schema_id), objects.name, columns.name, TYPE_NAME(columns.user_type_id), columns.max_length, columns.precision,
             columns.scale, columns.is_nullable, columns.is_identity
      FROM sys.columns columns JOIN sys.objects objects ON objects.object_id = columns.object_id WHERE objects.is_ms_shipped = 0
      """,
      """
      SELECT 'index', SCHEMA_NAME(objects.schema_id), objects.name, indexes.name, indexes.type, indexes.is_unique, index_columns.key_ordinal,
             COL_NAME(index_columns.object_id, index_columns.column_id)
      FROM sys.indexes indexes
      JOIN sys.objects objects ON objects.object_id = indexes.object_id
      JOIN sys.index_columns index_columns ON index_columns.object_id = indexes.object_id AND index_columns.index_id = indexes.index_id
      WHERE objects.is_ms_shipped = 0
      """
   ];

   protected override string SelectTheTables => "SELECT QUOTENAME(SCHEMA_NAME(schema_id)) + '.' + QUOTENAME(name) FROM sys.tables WHERE is_ms_shipped = 0";

   protected override string SelectTheForeignKeys => """
                                                     SELECT QUOTENAME(SCHEMA_NAME(referencing.schema_id)) + '.' + QUOTENAME(referencing.name),
                                                            QUOTENAME(SCHEMA_NAME(referenced.schema_id)) + '.' + QUOTENAME(referenced.name)
                                                     FROM sys.foreign_keys foreign_keys
                                                     JOIN sys.tables referencing ON referencing.object_id = foreign_keys.parent_object_id
                                                     JOIN sys.tables referenced ON referenced.object_id = foreign_keys.referenced_object_id
                                                     """;

   ///<summary>Reseeds each identity column that has given a row a number, so that the next row gets its seed. A table that never had a row<br/>
   /// gives the next its seed already, and a reseed would make that the seed less the increment.</summary>
   protected override IReadOnlyList<string> StatementsRestartingTheRowNumbers { get; } =
   [
      """
      DECLARE @reseeds nvarchar(max) = N'';
      SELECT @reseeds += N'DBCC CHECKIDENT (''' + REPLACE(QUOTENAME(SCHEMA_NAME(tables.schema_id)) + N'.' + QUOTENAME(tables.name), N'''', N'''''')
                         + N''', RESEED, ' + CAST(CAST(identity_columns.seed_value AS bigint) - CAST(identity_columns.increment_value AS bigint) AS nvarchar(30))
                         + N') WITH NO_INFOMSGS;'
      FROM sys.identity_columns identity_columns JOIN sys.tables tables ON tables.object_id = identity_columns.object_id
      WHERE identity_columns.last_value IS NOT NULL;
      EXEC sp_executesql @reseeds;
      """
   ];

   internal override async Task<bool> TryDropUnusedDatabaseAsync(string databaseName, CancellationToken cancellationToken)
   {
      if(await ScalarOnMasterAsync($"SELECT COUNT(*) FROM sys.dm_exec_sessions WHERE database_id = DB_ID('{databaseName}')", cancellationToken).caf() != 0) return false;
      await ExecuteOnMasterAsync($"DROP DATABASE IF EXISTS [{databaseName}]", cancellationToken).caf();
      return true;
   }

   protected override string SelectTheNameOfEveryDatabase => "SELECT name FROM sys.databases";
}
