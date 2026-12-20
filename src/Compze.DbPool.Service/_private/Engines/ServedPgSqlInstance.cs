using System.Data.Common;
using System.Security.Cryptography;
using System.Text;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool._internal.Connections;
using Compze.Threading.Tasks;
using Npgsql;

namespace Compze.DbPool.Service._private.Engines;

///<summary>A PostgreSQL instance the service lends databases on. Its lock is an advisory lock in the master database, <c>postgres</c>.<br/>
/// PostgreSQL folds the unquoted names the service uses to lower case, and the service's names are lower case already.</summary>
sealed class ServedPgSqlInstance : ServedSqlInstance
{
   ///<summary>See <see cref="DbPoolServiceConfiguration.HowLongTheServiceKeepsAnIdleSessionInADatabase"/>.</summary>
   readonly TimeSpan _howLongItKeepsAnIdleSessionInADatabase;

   internal ServedPgSqlInstance(string masterConnectionString, TimeSpan howLongItKeepsAnIdleSessionInADatabase) : base(masterConnectionString) =>
      _howLongItKeepsAnIdleSessionInADatabase = howLongItKeepsAnIdleSessionInADatabase;

   internal override SqlEngine Engine => SqlEngine.PostgreSql;

   internal override string Address => new NpgsqlConnectionStringBuilder(MasterConnectionString) is var builder ? $"{builder.Host}:{builder.Port}" : "";

   internal override string Description => $"PostgreSQL at {Address}";

   internal override DbConnection NewOwnershipConnection(string lockName) =>
      new NpgsqlConnection(new NpgsqlConnectionStringBuilder(MasterConnectionString) { Pooling = false, KeepAlive = 5, ApplicationName = NameOfTheOwnershipConnection(lockName) }.ConnectionString);

   protected override DbConnection NewConnectionToTheMasterDatabase() =>
      new NpgsqlConnection(new NpgsqlConnectionStringBuilder(MasterConnectionString) { Pooling = true, ApplicationName = ApplicationNameOfTheServicesConnections }.ConnectionString);

   ///<summary>A new connection to <paramref name="databaseName"/> from the service's own driver pool of the database, which closes a session<br/>
   /// once it has been idle for <see cref="_howLongItKeepsAnIdleSessionInADatabase"/>, down to none. A PostgreSQL session stays in the<br/>
   /// database it connected to: see <see cref="InTheDatabaseAsync"/>.</summary>
   NpgsqlConnection NewConnectionOfTheServiceTo(string databaseName)
   {
      var idleLifetime = (int)_howLongItKeepsAnIdleSessionInADatabase.TotalSeconds;
      return new NpgsqlConnection(new NpgsqlConnectionStringBuilder(MasterConnectionString)
                                  {
                                     Pooling = true,
                                     Database = databaseName,
                                     ApplicationName = ApplicationNameOfTheServicesConnections,
                                     MinPoolSize = 0,
                                     ConnectionIdleLifetime = idleLifetime,
                                     ConnectionPruningInterval = Math.Min(idleLifetime, DriversDefaultPruningInterval)
                                  }.ConnectionString);
   }

   ///<summary>How many seconds apart Npgsql looks for idle sessions to close by default: it closes a session once those looks found it idle<br/>
   /// for the idle lifetime, which is at least this long.</summary>
   const int DriversDefaultPruningInterval = 10;

   ///<summary>Closes the idle sessions of the service's own driver pool of the database <paramref name="databaseName"/>, and a session of it<br/>
   /// in use once its work is done: see <see cref="InTheDatabaseAsync"/>.</summary>
   void CloseTheServicesIdleSessionsIn(string databaseName)
   {
      using var connection = NewConnectionOfTheServiceTo(databaseName);
      NpgsqlConnection.ClearPool(connection);
   }

   protected override string SqlThatTriesToTakeTheLock(string lockName) => $"SELECT CASE WHEN pg_try_advisory_lock({AdvisoryLockKeyOf(lockName)}) THEN 1 ELSE 0 END";

   ///<summary>An advisory lock is known by a number: the first eight bytes of the SHA-256 hash of the lock's name.</summary>
   static long AdvisoryLockKeyOf(string lockName) => BitConverter.ToInt64(SHA256.HashData(Encoding.UTF8.GetBytes(lockName)), 0);

   ///<summary><c>pg_locks</c> shows an advisory lock's number in two halves, the high one as its <c>classid</c> and the low one as its <c>objid</c>.</summary>
   protected override string SqlThatSelectsTheSessionHoldingTheLock(string lockName)
   {
      var key = AdvisoryLockKeyOf(lockName);
      return $"""
              SELECT activity.application_name, COALESCE(host(activity.client_addr), 'a local socket of the server')
              FROM pg_locks locks JOIN pg_stat_activity activity ON activity.pid = locks.pid
              WHERE locks.locktype = 'advisory' AND locks.granted AND locks.objsubid = 1
                AND locks.classid = '{(uint)(key >> 32)}'::oid AND locks.objid = '{(uint)key}'::oid
              """;
   }

   ///<remarks>Each lock a session holds in a database names the database: an advisory lock the database it was taken in, a lock of a<br/>
   /// transaction the database of the table or row it locks. A session whose <c>backend_type</c> is other than <c>client backend</c> is one of<br/>
   /// the server's own, such as an autovacuum worker.</remarks>
   protected override string SqlThatSelectsTheUserSessionsHoldingLocksIn(string databaseName) => $"""
      SELECT DISTINCT activity.pid, activity.application_name, COALESCE(host(activity.client_addr), 'a local socket of the server')
      FROM pg_locks locks JOIN pg_stat_activity activity ON activity.pid = locks.pid
      WHERE {LocksOfTheDatabase(databaseName)} AND locks.pid <> pg_backend_pid() AND activity.backend_type = 'client backend'
      """;

   ///<remarks>The check and the termination are one statement, the check first, so that the process it ends is the one that holds the lock:<br/>
   /// one with the same id that holds no lock in the database is a new one. <c>pg_terminate_backend</c> of a process that ended meanwhile<br/>
   /// returns false.</remarks>
   internal override async Task<bool> TryToEndTheSessionIfItStillHoldsALockInAsync(long sessionId, string databaseName, CancellationToken cancellationToken) =>
      await ScalarOnMasterAsync($"""
                                WITH still_holding AS MATERIALIZED (
                                   SELECT activity.pid FROM pg_stat_activity activity
                                   WHERE activity.pid = {sessionId} AND activity.backend_type = 'client backend'
                                     AND EXISTS (SELECT 1 FROM pg_locks locks WHERE locks.pid = activity.pid AND {LocksOfTheDatabase(databaseName)}))
                                SELECT count(*) FROM still_holding WHERE pg_terminate_backend(still_holding.pid)
                                """, cancellationToken).caf() == 1;

   ///<summary>The locks of <c>pg_locks</c>, as <c>locks</c>, that a session holds in the database <paramref name="databaseName"/>.</summary>
   static string LocksOfTheDatabase(string databaseName) => $"locks.database = (SELECT oid FROM pg_database WHERE datname = '{databaseName}')";

   ///<summary>With the master connection string's login, and an option that has each session it starts commit as the pool asks:<br/>
   /// <c>synchronous_commit</c> on for <see cref="CommitDurability.Full"/>, and off for <see cref="CommitDurability.Delayed"/> and<br/>
   /// <see cref="CommitDurability.Fastest"/>, which is the same, a pool choosing here. With <c>fsync</c> off, the server refuses<br/>
   /// <see cref="CommitDurability.Full"/>, and no commit waits for the disk whatever the option. An<br/>
   /// option a session starts with is the value it goes back to as the driver resets it, whatever the database was set to, and whenever:<br/>
   /// <c>ALTER DATABASE … SET</c> reaches only the sessions started after it, and the process that borrows a database may keep sessions to it<br/>
   /// from an earlier borrower.</summary>
   internal override string ConnectionStringFor(string databaseName, WhereTheBorrowerRuns borrower, CommitDurability durability)
   {
      var connectionString = new NpgsqlConnectionStringBuilder(ConnectionStringWithTheMasterLoginTo(databaseName));
      connectionString.Options = $"{connectionString.Options} {SynchronousCommitOptionFor(durability)}".Trim();
      return connectionString.ConnectionString;
   }

   static string SynchronousCommitOptionFor(CommitDurability durability) => durability switch
   {
      CommitDurability.Full                               => "-c synchronous_commit=on",
      CommitDurability.Delayed or CommitDurability.Fastest => "-c synchronous_commit=off",
      _                                                   => throw new ArgumentOutOfRangeException(nameof(durability), durability, "A pool asks for Fastest, Full or Delayed.")
   };

   ///<summary>As <c>synchronous_commit</c> is for the service's login, <see cref="CommitDurability.Delayed"/> when it is off: a pool chooses it<br/>
   /// for its sessions (<see cref="ConnectionStringFor"/>). With <c>fsync</c> off, no commit waits for the disk, whatever a pool asks.</summary>
   internal override async Task<ServerCommitDurability> CommitDurabilityAsync(CancellationToken cancellationToken)
   {
      var values = await ValuesSelectedOnMasterAsync("SELECT current_setting('fsync'), current_setting('synchronous_commit')", cancellationToken).caf();
      var (fsync, synchronousCommit) = (values[0], values[1]);
      var settings = $"fsync = {fsync}, synchronous_commit = {synchronousCommit}";
      return fsync == "off"
                ? new ServerCommitDurability(CommitDurability.Delayed, aPoolMayChoose: false, settings)
                : new ServerCommitDurability(synchronousCommit == "off" ? CommitDurability.Delayed : CommitDurability.Full, aPoolMayChoose: true, settings);
   }

   ///<summary>A PostgreSQL database itself commits as the server is: the pool's sessions get its durability as they start<br/>
   /// (<see cref="ConnectionStringFor"/>). So the statements set back what a borrower set on the database itself, for every login: its<br/>
   /// <c>synchronous_commit</c>, and any other setting, which would reach the sessions of its next borrower.</summary>
   protected override IReadOnlyList<string> StatementsSettingTheDatabaseToCommit(CommitDurability? durability) => durability == null
      ? [ResetEverySettingOfTheDatabase]
      : throw new ArgumentOutOfRangeException(nameof(durability), durability, "A PostgreSQL database itself holds no commit durability: it commits as the server is.");

   const string ResetEverySettingOfTheDatabase = """
                                                 DO $$
                                                 DECLARE
                                                    setting RECORD;
                                                 BEGIN
                                                    FOR setting IN (SELECT settings.setrole FROM pg_catalog.pg_db_role_setting settings
                                                                    WHERE settings.setdatabase = (SELECT oid FROM pg_catalog.pg_database WHERE datname = current_database()))
                                                    LOOP
                                                       IF setting.setrole = 0 THEN
                                                          EXECUTE format('ALTER DATABASE %I RESET ALL', current_database());
                                                       ELSE
                                                          EXECUTE format('ALTER ROLE %I IN DATABASE %I RESET ALL', (SELECT rolname FROM pg_catalog.pg_roles WHERE oid = setting.setrole), current_database());
                                                       END IF;
                                                    END LOOP;
                                                 END; $$;
                                                 """;

   protected override string ConnectionStringWithTheMasterLoginTo(string databaseName) =>
      new NpgsqlConnectionStringBuilder(MasterConnectionString) { Database = databaseName, MinPoolSize = 1, ConnectionIdleLifetime = 10 }.ConnectionString;

   internal override async Task CreateEmptyDatabaseAsync(string databaseName, CancellationToken cancellationToken)
   {
      if(await ScalarOnMasterAsync($"SELECT count(*) FROM pg_database WHERE datname = '{databaseName}'", cancellationToken).caf() != 0) await ResetDatabaseAsync(databaseName, cancellationToken).caf();
      else await ExecuteOnMasterAsync($"CREATE DATABASE {databaseName}", cancellationToken).caf();
   }

   ///<summary>Drops every schema of the database and creates <c>public</c> anew, and sets back what a borrower set on the database: see<br/>
   /// <see cref="InTheDatabaseAsync"/>.</summary>
   internal override Task ResetDatabaseAsync(string databaseName, CancellationToken cancellationToken) =>
      InTheDatabaseAsync(databaseName, connection => ExecuteEachAsync(connection, [DropEverySchemaAndCreatePublicAnew, ResetEverySettingOfTheDatabase], cancellationToken), cancellationToken);

   static readonly string DropEverySchemaAndCreatePublicAnew = $"""
      DO $$
      DECLARE
         dbRecord RECORD;
      BEGIN
         FOR dbRecord IN (SELECT nspname FROM pg_catalog.pg_namespace WHERE {IsAUsersSchema("nspname")})
         LOOP
            EXECUTE format('DROP SCHEMA %I CASCADE;', dbRecord.nspname);
         END LOOP;

         CREATE SCHEMA public AUTHORIZATION postgres;
         COMMENT ON SCHEMA public IS 'standard public schema';
         GRANT ALL ON SCHEMA public TO PUBLIC;
         GRANT ALL ON SCHEMA public TO postgres;
      END; $$;
      """;

   ///<summary>On a connection from the service's own driver pool of the database. A PostgreSQL session can't switch databases, as SQL Server's<br/>
   /// and MySQL's do, so the service keeps a session of its own idle in each database it works in, for<br/>
   /// <see cref="_howLongItKeepsAnIdleSessionInADatabase"/>: checking and emptying a database its borrower returned, and setting it up for the<br/>
   /// next, then start no session each. On Windows, each session the server starts is a process of its own, which cost it about 55 ms of<br/>
   /// processor time on threadripper. The service closes its idle sessions in a database before it drops it, which needs the database to<br/>
   /// itself (<see cref="TryDropUnusedDatabaseAsync"/>).</summary>
   ///<remarks>A borrower may end every session in its database, the service's idle one included, as Compze's tests of a lost session do:<br/>
   /// Npgsql hands an ended session out as it is, so the service checks the session it gets with a statement, about a round trip, and opens<br/>
   /// another when it had ended. A session whose work fails leaves the pool, with any idle session of the pool, as on SQL Server.</remarks>
   protected override async Task InTheDatabaseAsync(string databaseName, Func<DbConnection, Task> work, CancellationToken cancellationToken)
   {
      var connection = await OpenAndCheckedSessionOfTheServiceInAsync(databaseName, cancellationToken).caf();
      await using(connection.caf())
      {
         try
         {
            await work(connection).caf();
         }
         catch
         {
            NpgsqlConnection.ClearPool(connection);
            throw;
         }
      }
   }

   ///<summary>An open connection to <paramref name="databaseName"/> from the service's own driver pool of the database, whose session runs<br/>
   /// statements: an idle one the server ended meanwhile is replaced by a new one. Npgsql clears its pool as a statement fails for its<br/>
   /// session having ended.</summary>
   async Task<NpgsqlConnection> OpenAndCheckedSessionOfTheServiceInAsync(string databaseName, CancellationToken cancellationToken)
   {
      var connection = NewConnectionOfTheServiceTo(databaseName);
      await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
      if(await Driver<NpgsqlConnection>.TryToRunAStatementOnAsync(connection, cancellationToken).caf()) return connection;

      await connection.DisposeAsync().caf();
      var replacement = NewConnectionOfTheServiceTo(databaseName);
      await replacement.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
      return replacement;
   }

   ///<summary>SQL that is true where the schema named in <paramref name="column"/> is a user's, not PostgreSQL's own.</summary>
   static string IsAUsersSchema(string column) => $"{column} NOT IN ('pg_catalog', 'information_schema') AND {column} !~ '^pg_(toast|temp)'";

   protected override IReadOnlyList<string> QueriesSelectingTheCatalog { get; } =
   [
      $"""
       SELECT 'schema', nspname, NULL::text FROM pg_namespace WHERE {IsAUsersSchema("nspname")}
       UNION ALL
       SELECT 'type', namespace.nspname, types.typname FROM pg_type types JOIN pg_namespace namespace ON namespace.oid = types.typnamespace
       WHERE {IsAUsersSchema("namespace.nspname")}
       UNION ALL
       SELECT 'trigger', namespace.nspname, pg_get_triggerdef(triggers.oid) FROM pg_trigger triggers JOIN pg_class tables ON tables.oid = triggers.tgrelid
       JOIN pg_namespace namespace ON namespace.oid = tables.relnamespace
       WHERE NOT triggers.tgisinternal AND {IsAUsersSchema("namespace.nspname")}
       UNION ALL
       SELECT 'dependency', namespace.nspname, pg_describe_object(objects.classid, objects.objid, objects.objsubid)
       FROM pg_depend objects JOIN pg_namespace namespace ON namespace.oid = objects.refobjid
       WHERE objects.refclassid = 'pg_namespace'::regclass AND {IsAUsersSchema("namespace.nspname")}
         AND objects.classid NOT IN ('pg_class'::regclass, 'pg_type'::regclass, 'pg_constraint'::regclass, 'pg_proc'::regclass)
       """,
      $"""
       SELECT 'relation', namespace.nspname, class.relname, class.relkind FROM pg_class class JOIN pg_namespace namespace ON namespace.oid = class.relnamespace
       WHERE {IsAUsersSchema("namespace.nspname")}
       """,
      $"""
       SELECT 'column', table_schema, table_name, column_name, data_type, is_nullable, column_default, is_identity FROM information_schema.columns
       WHERE {IsAUsersSchema("table_schema")}
       """,
      $"""
       SELECT 'constraint', namespace.nspname, constraints.conname, pg_get_constraintdef(constraints.oid)
       FROM pg_constraint constraints JOIN pg_namespace namespace ON namespace.oid = constraints.connamespace
       WHERE {IsAUsersSchema("namespace.nspname")}
       """,
      $"SELECT 'index', indexdef FROM pg_indexes WHERE {IsAUsersSchema("schemaname")}",
      $"""
       SELECT 'function', namespace.nspname, function.proname, pg_get_function_identity_arguments(function.oid)
       FROM pg_proc function JOIN pg_namespace namespace ON namespace.oid = function.pronamespace
       WHERE {IsAUsersSchema("namespace.nspname")}
       """
   ];

   const int CheckTotalSizeAtBytes = 64 * 1024;
   const int TruncateAboveBytes = 1024 * 1024;

   ///<summary>Whether to replace a table's files depends on its total size including indexes and TOAST. Checking every file<br/>
   /// on Windows is expensive, so first check the heap and TOAST heap and look for a large index in the catalog.<br/>
   /// On a small heap, growth confined to indexes can go unnoticed until VACUUM or ANALYZE updates <c>pg_class.relpages</c>.</summary>
   protected override string SelectTheTables { get; } =
      $"""
       WITH large_indexes AS (
          SELECT indexes.indrelid FROM pg_index indexes JOIN pg_class files ON files.oid = indexes.indexrelid
          WHERE files.relpages * current_setting('block_size')::bigint >= {CheckTotalSizeAtBytes}
       )
       SELECT format('%I.%I', namespace.nspname, tables.relname),
              CASE WHEN pg_relation_size(tables.oid) >= {CheckTotalSizeAtBytes}
                     OR pg_relation_size(NULLIF(tables.reltoastrelid, 0)) >= {CheckTotalSizeAtBytes}
                     OR tables.oid IN (SELECT indrelid FROM large_indexes)
                     OR tables.reltoastrelid IN (SELECT indrelid FROM large_indexes)
                   THEN pg_total_relation_size(tables.oid) > {TruncateAboveBytes}
                   ELSE false END
       FROM pg_class tables JOIN pg_namespace namespace ON namespace.oid = tables.relnamespace
       WHERE tables.relkind IN ('r', 'p') AND {IsAUsersSchema("namespace.nspname")}
       """;

   ///<summary>Truncate large tables together with every table that references them, directly or indirectly, as PostgreSQL requires.<br/>
   /// DELETE keeps the files of the remaining tables, which makes the usual return cheap.</summary>
   protected override async Task<IReadOnlyList<string>> StatementsEmptyingTablesAsync(DbConnection connection, CancellationToken cancellationToken)
   {
      var (toTruncate, toDeleteFrom) = await TablesBySizeAsync(connection, cancellationToken).caf();
      var referencedBy = await TablesReferencingEachTableAsync(connection, cancellationToken).caf();
      IncludeTablesReferencingThoseToTruncate();

      var deletes = StatementsDeletingEveryRowOf(TablesReferencingOthersFirst(toDeleteFrom, referencedBy));
      return toTruncate.Count == 0 ? deletes : [$"TRUNCATE TABLE {string.Join(", ", toTruncate)}", ..deletes];

      void IncludeTablesReferencingThoseToTruncate()
      {
         for(var index = 0; index < toTruncate.Count; index++)
            foreach(var referencing in referencedBy[toTruncate[index]])
               if(toDeleteFrom.Remove(referencing)) toTruncate.Add(referencing);
      }
   }

   async Task<(List<string> ToTruncate, HashSet<string> ToDeleteFrom)> TablesBySizeAsync(DbConnection connection, CancellationToken cancellationToken)
   {
      var toTruncate = new List<string>();
      var toDeleteFrom = new HashSet<string>(StringComparer.Ordinal);
      var command = CommandOn(connection, SelectTheTables);
      await using(command.caf())
      {
         var reader = await command.ExecuteReaderAsync(cancellationToken).caf();
         await using(reader.caf())
         {
            while(await reader.ReadAsync(cancellationToken).caf())
            {
               var table = reader.GetString(0);
               if(reader.GetBoolean(1)) toTruncate.Add(table);
               else toDeleteFrom.Add(table);
            }
         }
      }

      return (toTruncate, toDeleteFrom);
   }

   protected override string SelectTheForeignKeys => """
                                                     SELECT format('%I.%I', referencing_namespace.nspname, referencing.relname),
                                                            format('%I.%I', referenced_namespace.nspname, referenced.relname)
                                                     FROM pg_constraint constraints
                                                     JOIN pg_class referencing ON referencing.oid = constraints.conrelid
                                                     JOIN pg_namespace referencing_namespace ON referencing_namespace.oid = referencing.relnamespace
                                                     JOIN pg_class referenced ON referenced.oid = constraints.confrelid
                                                     JOIN pg_namespace referenced_namespace ON referenced_namespace.oid = referenced.relnamespace
                                                     WHERE constraints.contype = 'f'
                                                     """;

   ///<summary>Sets each sequence, an identity column's too, back to its start with <c>setval</c>. <c>ALTER SEQUENCE … RESTART</c> would give<br/>
   /// it a new file, which costs as much as creating it.</summary>
   protected override IReadOnlyList<string> StatementsRestartingTheRowNumbers { get; } =
      [$"SELECT setval(format('%I.%I', schemaname, sequencename)::regclass, start_value, false) FROM pg_sequences WHERE {IsAUsersSchema("schemaname")}"];

   ///<summary>Drops the database unless a connection to it is open, once it has closed the service's own idle sessions in it: see<br/>
   /// <see cref="InTheDatabaseAsync"/>. The server may show a closed session a moment longer: the drop is tried again later.</summary>
   internal override async Task<bool> TryDropUnusedDatabaseAsync(string databaseName, CancellationToken cancellationToken)
   {
      CloseTheServicesIdleSessionsIn(databaseName);
      if(await ScalarOnMasterAsync($"SELECT count(*) FROM pg_stat_activity WHERE datname = '{databaseName}'", cancellationToken).caf() != 0) return false;
      await ExecuteOnMasterAsync($"DROP DATABASE IF EXISTS {databaseName}", cancellationToken).caf();
      return true;
   }

   protected override string SelectTheNameOfEveryDatabase => "SELECT datname FROM pg_database";
}
