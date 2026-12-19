using System.Data.Common;
using Compze.DbPool.ServiceClient._internal;
using Compze.Threading.Tasks;
using MySqlConnector;

namespace Compze.DbPool.Service._private.Engines;

///<summary>A MySQL instance the service lends databases on. Its lock is a named lock, <c>GET_LOCK</c>.</summary>
sealed class ServedMySqlInstance : ServedSqlInstanceWhoseSessionsSwitchDatabases
{
   internal ServedMySqlInstance(string masterConnectionString) : base(masterConnectionString) {}

   internal override SqlEngine Engine => SqlEngine.MySql;

   internal override string Address => new MySqlConnectionStringBuilder(MasterConnectionString) is var builder ? $"{builder.Server}:{builder.Port}" : "";

   internal override string Description => $"MySQL at {Address}";

   internal override DbConnection NewOwnershipConnection(string lockName) =>
      new MySqlConnection(new MySqlConnectionStringBuilder(MasterConnectionString) { Pooling = false, Keepalive = 5, ApplicationName = NameOfTheOwnershipConnection(lockName) }.ConnectionString);

   ///<summary>The driver resets a pooled session as it is taken from the pool again: session variables, such as the lock wait timeout a drop<br/>
   /// sets, last no longer than the statements that set them.</summary>
   protected override DbConnection NewConnectionToTheMasterDatabase() =>
      new MySqlConnection(new MySqlConnectionStringBuilder(MasterConnectionString) { Pooling = true, ConnectionReset = true, Database = MasterDatabase, ApplicationName = ApplicationNameOfTheServicesConnections }.ConnectionString);

   ///<summary>The database the master connection string names, as the <c>mysql</c> database: or, when it names none, <c>information_schema</c>,<br/>
   /// which every login may use, and which the service lends nothing of.</summary>
   protected override string MasterDatabase => new MySqlConnectionStringBuilder(MasterConnectionString).Database is { Length: > 0 } named ? named : "information_schema";

   protected override string StatementSwitchingInto(string databaseName) => $"USE `{databaseName}`";

   protected override void ClearThePoolOf(DbConnection connection) => MySqlConnection.ClearPool((MySqlConnection)connection);

   protected override string SqlThatTriesToTakeTheLock(string lockName) => $"SELECT COALESCE(GET_LOCK('{lockName}', 0), 0)";

   ///<summary>The connection's name is the <c>program_name</c> attribute the driver sends as it connects, which the performance schema keeps.</summary>
   protected override string SqlThatSelectsTheSessionHoldingTheLock(string lockName) => $"""
                                                                                SELECT (SELECT attributes.ATTR_VALUE FROM performance_schema.session_connect_attrs attributes
                                                                                        WHERE attributes.PROCESSLIST_ID = processes.ID AND attributes.ATTR_NAME = 'program_name'),
                                                                                       processes.HOST
                                                                                FROM information_schema.PROCESSLIST processes
                                                                                WHERE processes.ID = IS_USED_LOCK('{lockName}')
                                                                                """;

   ///<remarks>A lock of a transaction names the database of the table it locks. A named lock (<c>GET_LOCK</c>) names no database, as its name<br/>
   /// is the server's: it counts as the database's when its session's current database is that one, as a lock taken on a connection to it.<br/>
   /// A thread whose <c>TYPE</c> is <c>BACKGROUND</c> is one of the server's own.</remarks>
   protected override string SqlThatSelectsTheUserSessionsHoldingLocksIn(string databaseName) => $"""
      SELECT DISTINCT threads.PROCESSLIST_ID,
             (SELECT attributes.ATTR_VALUE FROM performance_schema.session_connect_attrs attributes
              WHERE attributes.PROCESSLIST_ID = threads.PROCESSLIST_ID AND attributes.ATTR_NAME = 'program_name'),
             COALESCE(threads.PROCESSLIST_HOST, 'a host that goes by no name')
      FROM performance_schema.metadata_locks locks JOIN performance_schema.threads threads ON threads.THREAD_ID = locks.OWNER_THREAD_ID
      WHERE threads.PROCESSLIST_ID IS NOT NULL AND threads.PROCESSLIST_ID <> CONNECTION_ID() AND {LocksOfTheDatabase(databaseName)}
      """;

   ///<remarks>MySQL gives no two sessions the same id, so the session KILL ends is the one that held the lock, if it still runs: one that ended<br/>
   /// since the check fails KILL with <see cref="MySqlErrorCode.NoSuchThread"/>.</remarks>
   internal override async Task<bool> TryToEndTheSessionIfItStillHoldsALockInAsync(long sessionId, string databaseName, CancellationToken cancellationToken)
   {
      if(await ScalarOnMasterAsync($"""
                                   SELECT COUNT(*) FROM performance_schema.metadata_locks locks JOIN performance_schema.threads threads ON threads.THREAD_ID = locks.OWNER_THREAD_ID
                                   WHERE threads.PROCESSLIST_ID = {sessionId} AND {LocksOfTheDatabase(databaseName)}
                                   """, cancellationToken).caf() == 0)
         return false;
      try
      {
         await ExecuteOnMasterAsync($"KILL {sessionId}", cancellationToken).caf();
         return true;
      }
      catch(MySqlException ended) when(ended.ErrorCode == MySqlErrorCode.NoSuchThread) //It ended since the check: what ending it was for.
      {
         return false;
      }
   }

   ///<summary>The locks of <c>performance_schema.metadata_locks</c>, as <c>locks</c>, of a foreground thread, as <c>threads</c>, in the database<br/>
   /// <paramref name="databaseName"/>.</summary>
   static string LocksOfTheDatabase(string databaseName) =>
      $"threads.TYPE = 'FOREGROUND' AND (locks.OBJECT_SCHEMA = '{databaseName}' OR (locks.OBJECT_TYPE = 'USER LEVEL LOCK' AND threads.PROCESSLIST_DB = '{databaseName}'))";

   ///<summary>As InnoDB is set up for every database of the server: <see cref="CommitDurability.Full"/> when it writes each commit's log to<br/>
   /// disk (<c>innodb_flush_log_at_trx_commit = 1</c>), and syncs its binary log at each commit too, if it keeps one (<c>sync_binlog = 1</c>),<br/>
   /// as MySQL's defaults have it; else <see cref="CommitDurability.Delayed"/>. MySQL refuses either setting for a session, so a pool can't<br/>
   /// choose: a service lends a pool that asks for the other durability from a second MySQL server, set up the other way.</summary>
   internal override async Task<ServerCommitDurability> CommitDurabilityAsync(CancellationToken cancellationToken)
   {
      var values = await ValuesSelectedOnMasterAsync("SELECT @@GLOBAL.innodb_flush_log_at_trx_commit, @@GLOBAL.sync_binlog, @@GLOBAL.log_bin", cancellationToken).caf();
      var (flushLogAtCommit, syncBinlog, keepsABinaryLog) = (values[0], values[1], values[2] == "1");
      var waitsForTheDisk = flushLogAtCommit == "1" && (!keepsABinaryLog || syncBinlog == "1");
      return new ServerCommitDurability(waitsForTheDisk ? CommitDurability.Full : CommitDurability.Delayed, aPoolMayChoose: false,
                                        $"innodb_flush_log_at_trx_commit = {flushLogAtCommit}, sync_binlog = {syncBinlog}, log_bin = {(keepsABinaryLog ? "ON" : "OFF")}");
   }

   ///<summary>None: the server sets it for every database, and a borrower can set none for one.</summary>
   protected override IReadOnlyList<string> StatementsSettingTheDatabaseToCommit(CommitDurability? durability) => [];

   protected override string ConnectionStringWithTheMasterLoginTo(string databaseName) =>
      new MySqlConnectionStringBuilder(MasterConnectionString) { Database = databaseName, MinimumPoolSize = 1, ConnectionLifeTime = 10 }.ConnectionString;

   internal override async Task CreateEmptyDatabaseAsync(string databaseName, CancellationToken cancellationToken) => await ResetDatabaseAsync(databaseName, cancellationToken).caf();

   ///<summary>Drops and creates the database, which also creates it when it doesn't exist.</summary>
   ///<remarks>With InnoDB's defaults, a database's use, its CREATE TABLE statements and this drop, is about 440 syncs to disk, and a suite<br/>
   /// with a test class per logical processor saturates the server with it: measured in<br/>
   /// src/Compze.DbPool.MySql/dev_docs/why-resets-take-seconds-on-mysql.md. So a database set up with a pool's schema is emptied<br/>
   /// instead, keeping its tables (<see cref="ServedSqlInstance.EmptyAsync"/>). A full reset also serves a change of schema and a new<br/>
   /// ownership of a database the service found.</remarks>
   internal override async Task ResetDatabaseAsync(string databaseName, CancellationToken cancellationToken) =>
      await ExecuteOnMasterAsync($"""
                                DROP DATABASE IF EXISTS {databaseName};
                                CREATE DATABASE {databaseName};
                                """, cancellationToken).caf();

   protected override IReadOnlyList<string> QueriesSelectingTheCatalog { get; } =
   [
      "SELECT 'table', TABLE_NAME, TABLE_TYPE FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()",
      "SELECT 'column', TABLE_NAME, COLUMN_NAME, COLUMN_TYPE, IS_NULLABLE, COLUMN_DEFAULT, EXTRA FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE()",
      "SELECT 'index', TABLE_NAME, INDEX_NAME, SEQ_IN_INDEX, COLUMN_NAME, NON_UNIQUE FROM information_schema.STATISTICS WHERE TABLE_SCHEMA = DATABASE()",
      "SELECT 'constraint', TABLE_NAME, CONSTRAINT_NAME, CONSTRAINT_TYPE FROM information_schema.TABLE_CONSTRAINTS WHERE TABLE_SCHEMA = DATABASE()",
      "SELECT 'routine', ROUTINE_NAME, ROUTINE_TYPE FROM information_schema.ROUTINES WHERE ROUTINE_SCHEMA = DATABASE()",
      "SELECT 'trigger', TRIGGER_NAME FROM information_schema.TRIGGERS WHERE TRIGGER_SCHEMA = DATABASE()",
      "SELECT 'event', EVENT_NAME FROM information_schema.EVENTS WHERE EVENT_SCHEMA = DATABASE()"
   ];

   protected override string SelectTheTables => "SELECT CONCAT('`', TABLE_NAME, '`') FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_TYPE = 'BASE TABLE'";

   protected override string SelectTheForeignKeys =>
      "SELECT CONCAT('`', TABLE_NAME, '`'), CONCAT('`', REFERENCED_TABLE_NAME, '`') FROM information_schema.REFERENTIAL_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE()";

   ///<summary>With the foreign keys unchecked meanwhile: InnoDB checks a reference as it deletes each row, so a table that references itself,<br/>
   /// as the tevent store's does, would refuse to delete a row another of its rows references.</summary>
   protected override IReadOnlyList<string> StatementsDeletingEveryRowOf(IReadOnlyList<string> tables) =>
      ["SET FOREIGN_KEY_CHECKS = 0", ..base.StatementsDeletingEveryRowOf(tables), "SET FOREIGN_KEY_CHECKS = 1"];

   ///<summary>None: the tables' counters go on from where they were. Restarting them with <c>ALTER TABLE … AUTO_INCREMENT</c> is DDL, which<br/>
   /// cost 17 more disk syncs for each use of a database of four counters, most of what emptying saves: measured in<br/>
   /// src/Compze.DbPool/dev_docs/lending-databases-with-their-schemas.md.</summary>
   protected override IReadOnlyList<string> StatementsRestartingTheRowNumbers => [];

   ///<summary>Drops the database unless a connection to it is open. The drop waits for no lock longer than a few seconds: a connection opened<br/>
   /// since the count may hold one, and the drop is tried again later.</summary>
   internal override async Task<bool> TryDropUnusedDatabaseAsync(string databaseName, CancellationToken cancellationToken)
   {
      if(await ScalarOnMasterAsync($"SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE DB = '{databaseName}'", cancellationToken).caf() != 0) return false;
      await ExecuteOnMasterAsync($"SET SESSION lock_wait_timeout = 5; DROP DATABASE IF EXISTS {databaseName};", cancellationToken).caf();
      return true;
   }

   protected override string SelectTheNameOfEveryDatabase => "SELECT SCHEMA_NAME FROM information_schema.SCHEMATA";
}
