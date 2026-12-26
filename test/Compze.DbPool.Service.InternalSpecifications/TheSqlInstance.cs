using System.Data.Common;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Compze.DbPool.MicrosoftSql;
using Compze.DbPool.MySql;
using Compze.DbPool.PostgreSql;
using Compze.DbPool.Service._private.Engines;
using Compze.DbPool.Service._private.Instances;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Microsoft.Data.SqlClient;
using MySqlConnector;
using Npgsql;
using Xunit;
using System.Diagnostics;

namespace Compze.DbPool.Service.InternalSpecifications;

///<summary>The SQL instance of the engine a specification runs on (<see cref="TestEnv.SqlLayer"/>): the one the tests of this machine use,<br/>
/// as its master connection string in the environment says, or this machine's.</summary>
public sealed class TheSqlInstance
{
   readonly SqlLayer _layer;

   ///<summary>The master connection string of an instance other than the engine's own, such as <see cref="TheSecondMySqlServer"/>, else null.</summary>
   readonly MasterConnectionStringAndItsSource? _masterConnectionStringOfAnother;

   TheSqlInstance(SqlLayer layer, MasterConnectionStringAndItsSource? masterConnectionStringOfAnother = null)
   {
      _layer = layer;
      _masterConnectionStringOfAnother = masterConnectionStringOfAnother;
   }

   ///<summary>The second MySQL server of the machine of the first, whose commits a DbPool service reads as set up otherwise than the first's:<br/>
   /// the one the environment names, else the first's machine's, at port 3307, as C-Install-DelayedMySqlServer installs it, whose commits<br/>
   /// don't wait for the disk, unlike the first's as installed, as CI's second MySQL server is set up too. A MySQL server sets<br/>
   /// how its commits wait for the disk for every database on it, so a service lends the pools that ask for the other from a second.</summary>
   internal static TheSqlInstance TheSecondMySqlServer() =>
      new(SqlLayer.MySql, MasterConnectionStringAndItsSource.InTheEnvironmentVariable("COMPZE_MYSQL_SECOND_DATABASE_POOL_MASTER_CONNECTIONSTRING")
                       ?? new(new MySqlConnectionStringBuilder(Of(SqlLayer.MySql).MasterConnectionString) { Port = 3307 }.ConnectionString, "beside the first, as the environment names none"));

   ///<summary>The instance of the engine the specification runs on.</summary>
   internal static TheSqlInstance OfTheEngineTheSpecificationRunsOn() => new(TestEnv.SqlLayer);

   ///<summary>The instance of the engine of <paramref name="layer"/>: for a process that a specification started, which runs no specification on<br/>
   /// an engine of its own.</summary>
   internal static TheSqlInstance Of(SqlLayer layer) => new(layer);

   ///<summary>The SQL layer whose engine this is.</summary>
   internal SqlLayer Layer => _layer;

   ///<summary>The master connection string the specifications' services own the instance with: the one the environment names, else this<br/>
   /// machine's server with its password login and the development password, as CI's servers have. A password login on SQL Server too, so<br/>
   /// that a pool lent a Windows login logs in otherwise than the master connection string does.</summary>
   internal string MasterConnectionString => TheMasterConnectionStringAndItsSource.ConnectionString;

   MasterConnectionStringAndItsSource TheMasterConnectionStringAndItsSource => _masterConnectionStringOfAnother ?? _layer switch
   {
      SqlLayer.PgSql => MasterConnectionStringAndItsSource.InTheEnvironmentVariable("COMPZE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")
                     ?? MasterConnectionStringAndItsSource.OfThisMachine("Host=localhost;Database=postgres;Username=postgres;Password=Development!1;"),
      SqlLayer.MySql => MasterConnectionStringAndItsSource.InTheEnvironmentVariable("COMPZE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")
                     ?? MasterConnectionStringAndItsSource.OfThisMachine("Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;"),
      SqlLayer.MsSql => MasterConnectionStringAndItsSource.InTheEnvironmentVariable("COMPZE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING")
                     ?? MasterConnectionStringAndItsSource.OfThisMachine("Data Source=localhost;Initial Catalog=master;User Id=sa;Password=Development!1;TrustServerCertificate=True;"),
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>Which instance this is, for the run's output: its engine and its server's address, as the service's log names it, and where its<br/>
   /// master connection string comes from, never its credentials. Such as<br/>
   /// <c>MySQL at 192.168.0.11:3306, from the environment variable COMPZE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING</c>.</summary>
   internal string Description => $"{Served().Description}, {TheMasterConnectionStringAndItsSource.Source}";

   ///<summary>A master connection string, and where it comes from, as <see cref="Description"/> tells it.</summary>
   sealed record MasterConnectionStringAndItsSource(string ConnectionString, string Source)
   {
      ///<summary>The master connection string the environment variable <paramref name="variable"/> holds, else null.</summary>
      internal static MasterConnectionStringAndItsSource? InTheEnvironmentVariable(string variable) =>
         Environment.GetEnvironmentVariable(variable) is {} connectionString ? new(connectionString, $"from the environment variable {variable}") : null;

      ///<summary>The master connection string of this machine's server, used when the environment names none.</summary>
      internal static MasterConnectionStringAndItsSource OfThisMachine(string connectionString) => new(connectionString, "this machine's, as the environment names none");
   }

   ///<summary>A configuration of a service whose only instance is this one, but for <paramref name="andAnother"/>, if given, with <paramref name="builtInSettings"/>, a web page at<br/>
   /// <paramref name="webPagePort"/>, or none, and on SQL Server <paramref name="windowsAuthenticationOnThisMachine"/> and<br/>
   /// <paramref name="databaseFolder"/>: see <see cref="DbPoolServiceConfiguration.MicrosoftSqlWindowsAuthenticationOnThisMachine"/> and<br/>
   /// <see cref="DbPoolServiceConfiguration.MicrosoftSqlDatabaseFolder"/>. The other is of another engine, or on MySQL a second server, after this.</summary>
   internal DbPoolServiceConfiguration ConfigurationOwningThis(DbPoolServiceBuiltInSettings builtInSettings, int port, int maximumNumberOfDatabases, TimeSpan howLongAPoolWaits,
                                                                   int? webPagePort = null, bool windowsAuthenticationOnThisMachine = false, string? databaseFolder = null,
                                                                   TheSqlInstance? andAnother = null) => new()
   {
      ListenOn = IPAddress.Loopback,
      Port = port,
      PoolName = builtInSettings.PoolName,
      HowLongAReservationWaitsForADatabaseItsProcessKeeps = builtInSettings.HowLongAReservationWaitsForADatabaseItsProcessKeeps,
      HowLongTheServiceKeepsAnIdleSessionInADatabase = builtInSettings.HowLongTheServiceKeepsAnIdleSessionInADatabase,
      PostgreSql = MasterConnectionStringsOn(SqlLayer.PgSql, andAnother).SingleOrDefault(),
      MySql = MasterConnectionStringsOn(SqlLayer.MySql, andAnother),
      MicrosoftSql = MasterConnectionStringsOn(SqlLayer.MsSql, andAnother).SingleOrDefault(),
      MicrosoftSqlWindowsAuthenticationOnThisMachine = _layer == SqlLayer.MsSql && windowsAuthenticationOnThisMachine,
      MicrosoftSqlDatabaseFolder = _layer == SqlLayer.MsSql ? databaseFolder : null,
      MaximumNumberOfDatabases = maximumNumberOfDatabases,
      HowLongAPoolWaits = howLongAPoolWaits,
      WebPagePort = webPagePort
   };

   ///<summary>The master connection strings of this instance and <paramref name="another"/>, those of them that are of the engine of <paramref name="layer"/>.</summary>
   IReadOnlyList<string> MasterConnectionStringsOn(SqlLayer layer, TheSqlInstance? another) => [..new[] { this, another }.OfType<TheSqlInstance>().Where(it => it._layer == layer).Select(it => it.MasterConnectionString)];

   ///<summary>The text of a configuration file of a service whose only instance is this one: listening on the loopback address, at<br/>
   /// <paramref name="port"/>, or at a port the operating system picks.</summary>
   internal string ConfigurationFileOwningOnlyThis(int port = 0) => JsonSerializer.Serialize(new Dictionary<string, object>
   {
      [nameof(DbPoolServiceConfiguration.ListenOn)] = IPAddress.Loopback.ToString(),
      [nameof(DbPoolServiceConfiguration.Port)] = port,
      [_layer switch
      {
         SqlLayer.PgSql => nameof(DbPoolServiceConfiguration.PostgreSql),
         SqlLayer.MySql => nameof(DbPoolServiceConfiguration.MySql),
         SqlLayer.MsSql => nameof(DbPoolServiceConfiguration.MicrosoftSql),
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      }] = MasterConnectionString
   });

   ///<summary>Where the instance's server listens, as its master connection string names it: SQL Server's data source as <c>host</c> or<br/>
   /// <c>host,port</c>, with <c>tcp:</c> or without. An instance that only a name or shared memory reaches listens nowhere.</summary>
   internal DnsEndPoint WhereItListens
   {
      get
      {
         switch(_layer)
         {
            case SqlLayer.PgSql:
               var pgSql = new NpgsqlConnectionStringBuilder(MasterConnectionString);
               return new DnsEndPoint(pgSql.Host!, pgSql.Port);
            case SqlLayer.MySql:
               var mySql = new MySqlConnectionStringBuilder(MasterConnectionString);
               return new DnsEndPoint(mySql.Server, (int)mySql.Port);
            case SqlLayer.MsSql:
               var dataSource = new SqlConnectionStringBuilder(MasterConnectionString).DataSource;
               if(dataSource.Contains('\\', StringComparison.Ordinal) || dataSource.StartsWith("lpc:", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException($"{dataSource} names no port that its SQL Server listens at.");
               var hostAndPort = dataSource.Replace("tcp:", "", StringComparison.OrdinalIgnoreCase).Split(',');
               return new DnsEndPoint(hostAndPort[0], hostAndPort.Length == 2 ? int.Parse(hostAndPort[1], CultureInfo.InvariantCulture) : 1433);
            default:
               throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.");
         }
      }
   }

   ///<summary>This instance as a service reaches it at <paramref name="address"/>, where a proxy forwards to it, on a connection that it waits<br/>
   /// <paramref name="connectTimeout"/> to be let in on.</summary>
   internal TheSqlInstance ReachedAt(IPEndPoint address, TimeSpan connectTimeout)
   {
      var seconds = (int)connectTimeout.TotalSeconds;
      return new TheSqlInstance(_layer, new MasterConnectionStringAndItsSource(_layer switch
      {
         SqlLayer.PgSql => new NpgsqlConnectionStringBuilder(MasterConnectionString) { Host = address.Address.ToString(), Port = address.Port, Timeout = seconds }.ConnectionString,
         SqlLayer.MySql => new MySqlConnectionStringBuilder(MasterConnectionString) { Server = address.Address.ToString(), Port = (uint)address.Port, ConnectionTimeout = (uint)seconds }.ConnectionString,
         SqlLayer.MsSql => new SqlConnectionStringBuilder(MasterConnectionString) { DataSource = $"tcp:{address.Address},{address.Port}", ConnectTimeout = seconds }.ConnectionString,
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      }, $"through a proxy, {TheMasterConnectionStringAndItsSource.Source}"));
   }

   ///<summary>The instance as the service serves it, through its master connection string.</summary>
   internal ServedSqlInstance Served() => _layer switch
   {
      SqlLayer.PgSql => new ServedPgSqlInstance(MasterConnectionString, DbPoolServiceBuiltInSettings.Default.HowLongTheServiceKeepsAnIdleSessionInADatabase),
      SqlLayer.MySql => new ServedMySqlInstance(MasterConnectionString),
      SqlLayer.MsSql => new ServedMsSqlInstance(MasterConnectionString, windowsAuthenticationOnThisMachine: false, databaseFolder: null),
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>The id of one of the server's own sessions, which its background work runs on: a test that needs one is skipped on a MySQL<br/>
   /// server whose background threads have no ids that KILL takes, as when its event scheduler is off.</summary>
   internal async Task<long> IdOfOneOfTheServersOwnSessionsAsync()
   {
      await using var connection = ConnectionToTheMasterDatabase();
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => "SELECT pid FROM pg_stat_activity WHERE backend_type <> 'client backend' LIMIT 1",
         SqlLayer.MySql => "SELECT PROCESSLIST_ID FROM performance_schema.threads WHERE TYPE = 'BACKGROUND' AND PROCESSLIST_ID IS NOT NULL LIMIT 1",
         SqlLayer.MsSql => "SELECT TOP 1 session_id FROM sys.dm_exec_sessions WHERE is_user_process = 0",
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      var id = await command.ExecuteScalarAsync();
      if(id is null or DBNull) Assert.Skip("The server has none of its own sessions with an id that ends a session.");
      return Convert.ToInt64(id, CultureInfo.InvariantCulture);
   }

   ///<summary>A pool of this engine's databases, reserved from the DbPool service, whose reservations last <paramref name="reservationLength"/>,<br/>
   /// and whose databases commit with <paramref name="durability"/>.</summary>
   internal IDbPool NewPool(TimeSpan reservationLength, CommitDurability durability = CommitDurability.Fastest) => _layer switch
   {
      SqlLayer.PgSql => IDbPool.NewPgSql(reservationLength, durability),
      SqlLayer.MySql => IDbPool.NewMySql(reservationLength, durability),
      SqlLayer.MsSql => IDbPool.NewMsSql(reservationLength, durability),
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>How the commits of the session of <paramref name="openConnection"/> wait for the disk, as the server tells that session: on SQL<br/>
   /// Server as its database's <c>DELAYED_DURABILITY</c> says, on PostgreSQL as the session's <c>synchronous_commit</c> and the server's<br/>
   /// <c>fsync</c> say, and on MySQL as the server's settings say. <see cref="CommitDurability.Full"/> or <see cref="CommitDurability.Delayed"/>.</summary>
   internal async Task<CommitDurability> CommitDurabilityOfAsync(DbConnection openConnection)
   {
      await using var command = openConnection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => "SELECT CASE WHEN current_setting('fsync') = 'on' AND current_setting('synchronous_commit') <> 'off' THEN 'Full' ELSE 'Delayed' END",
         SqlLayer.MySql => "SELECT IF(@@GLOBAL.innodb_flush_log_at_trx_commit = 1 AND (@@GLOBAL.log_bin = 0 OR @@GLOBAL.sync_binlog = 1), 'Full', 'Delayed')",
         SqlLayer.MsSql => "SELECT CASE delayed_durability_desc WHEN 'FORCED' THEN 'Delayed' ELSE 'Full' END FROM sys.databases WHERE database_id = DB_ID()",
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      return Enum.Parse<CommitDurability>((string)(await command.ExecuteScalarAsync())!);
   }

   ///<summary>How the commits of a session in <paramref name="database"/> wait for the disk when the session starts with nothing but the settings<br/>
   /// of the database itself and of its server, as one with the master login starts: not those of the connection string a pool is lent.</summary>
   internal async Task<CommitDurability> CommitDurabilityOfTheDatabaseItselfAsync(IReservedDatabase database)
   {
      string name;
      await using(var lent = await database.OpenConnectionAsync()) name = lent.Database;
      await using var itself = ConnectionTo(ConnectionStringTo(name));
      await itself.OpenAsync();
      return await CommitDurabilityOfAsync(itself);
   }

   ///<summary>The statement a borrower runs in its database to have it commit with <paramref name="durability"/>, <see cref="CommitDurability.Full"/><br/>
   /// or <see cref="CommitDurability.Delayed"/>, for every session that starts in it: on SQL Server and PostgreSQL alone, as a MySQL server<br/>
   /// sets it for every database on it.</summary>
   internal string StatementSettingTheDatabaseToCommit(CommitDurability durability) => _layer switch
   {
      SqlLayer.MsSql => $"ALTER DATABASE CURRENT SET DELAYED_DURABILITY = {(durability == CommitDurability.Full ? "DISABLED" : "FORCED")}",
      SqlLayer.PgSql => $"DO $$ BEGIN EXECUTE format('ALTER DATABASE %I SET synchronous_commit = {(durability == CommitDurability.Full ? "on" : "off")}', current_database()); END $$",
      _ => throw new InvalidOperationException($"A borrower sets how its database's commits wait on SQL Server and PostgreSQL alone, not on {_layer}.")
   };

   ///<summary>Closes the idle connections of this process's driver pools, so that the next connection to a database starts a session of its own.</summary>
   internal static async Task ClearTheDriverPoolsOfThisProcessAsync()
   {
      NpgsqlConnection.ClearAllPools();
      await MySqlConnection.ClearAllPoolsAsync();
      SqlConnection.ClearAllPools();
   }

   ///<summary>How the instance's commits wait for the disk as its server is set up: <see cref="CommitDurability.Full"/> or<br/>
   /// <see cref="CommitDurability.Delayed"/>, as the service reads it.</summary>
   internal async Task<CommitDurability> CommitDurabilityAsTheServerIsAsync() => (await Served().CommitDurabilityAsync(CancellationToken.None)).AsTheServerIs;

   ///<summary>Limits the driver's pool to a single physical connection, so that reuse of a session can be checked by its identity.</summary>
   internal IReservedDatabase WithOneConnectionInTheDriversPool(IReservedDatabase database) => _layer switch
   {
      SqlLayer.MsSql => ((IReservedDatabase<SqlConnection>)database).WithConnectionSettings(it => { it.MinPoolSize = 0; it.MaxPoolSize = 1; }),
      SqlLayer.PgSql => ((IReservedDatabase<NpgsqlConnection>)database).WithConnectionSettings(it => { it.MinPoolSize = 0; it.MaxPoolSize = 1; }),
      SqlLayer.MySql => ((IReservedDatabase<MySqlConnection>)database).WithConnectionSettings(it => { it.MinimumPoolSize = 0; it.MaximumPoolSize = 1; }),
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   internal DbConnection ConnectionTo(string connectionString) => _layer switch
   {
      SqlLayer.PgSql => new NpgsqlConnection(connectionString),
      SqlLayer.MySql => new MySqlConnection(connectionString),
      SqlLayer.MsSql => new SqlConnection(connectionString),
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>A connection string to the database <paramref name="databaseName"/>, with the master login: what the service lends.</summary>
   internal string ConnectionStringTo(string databaseName) => _layer switch
   {
      SqlLayer.PgSql => new NpgsqlConnectionStringBuilder(MasterConnectionString) { Database = databaseName }.ConnectionString,
      SqlLayer.MySql => new MySqlConnectionStringBuilder(MasterConnectionString) { Database = databaseName }.ConnectionString,
      SqlLayer.MsSql => new SqlConnectionStringBuilder(MasterConnectionString) { InitialCatalog = databaseName }.ConnectionString,
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>The name of the database <paramref name="connectionString"/> connects to.</summary>
   internal string DatabaseNamed(string connectionString)
   {
      using var connection = ConnectionTo(connectionString);
      return connection.Database;
   }

   internal async Task CreateTableAsync(string connectionString, string table) => await ExecuteAsync(connectionString, StatementCreating(table));

   ///<summary>The statement that creates <paramref name="table"/>, with one column, <c>id</c>.</summary>
   internal static string StatementCreating(string table) => $"CREATE TABLE {table} (id int)";

   ///<summary>Adds a row to <paramref name="table"/>, which <see cref="StatementCreating"/> created.</summary>
   internal async Task InsertARowIntoAsync(string connectionString, string table) => await ExecuteAsync(connectionString, $"INSERT INTO {table} (id) VALUES (1)");

   ///<summary>What identifies <paramref name="table"/> in its database's catalog, which a table created anew under the same name after this<br/>
   /// returns doesn't keep: its object id on PostgreSQL and SQL Server, the second it was created in on MySQL.</summary>
   ///<remarks>MySQL's table id is in <c>information_schema.INNODB_TABLES</c>, which a query reads whole, for every database of the instance:<br/>
   /// in a full test run it waited past its 30-second timeout behind the other pools' creating and dropping of tables. Its creation time is<br/>
   /// read for this table alone, and is a whole second: so that a table created anew is created in a later second, this returns once the<br/>
   /// server's clock has passed the second of the creation.</remarks>
   internal async Task<string> IdentityOfAsync(string connectionString, string table)
   {
      await using var connection = ConnectionTo(connectionString);
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      if(_layer == SqlLayer.MySql) return await CreationSecondOfAsync();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => $"SELECT '{table}'::regclass::oid",
         SqlLayer.MsSql => $"SELECT OBJECT_ID('{table}')",
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      return Convert.ToString(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture)!;

      async Task<string> CreationSecondOfAsync()
      {
         command.CommandText = $"SELECT CREATE_TIME, CREATE_TIME = NOW() FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = '{table}'";
         await using var reader = await command.ExecuteReaderAsync();
         Assert.True(await reader.ReadAsync(), $"The database has no table {table}.");
         var created = reader.GetDateTime(0).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
         if(reader.GetBoolean(1)) await Task.Delay(TimeSpan.FromSeconds(1));
         return created;
      }
   }

   ///<summary>How many rows <paramref name="table"/> holds.</summary>
   internal async Task<long> RowsInAsync(string connectionString, string table)
   {
      await using var connection = ConnectionTo(connectionString);
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = $"SELECT COUNT(*) FROM {table}";
      return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
   }

   ///<summary>Whether the database <paramref name="connectionString"/> connects to has a table named <paramref name="table"/>.</summary>
   internal async Task<bool> HasTableAsync(string connectionString, string table)
   {
      await using var connection = ConnectionTo(connectionString);
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.MySql => $"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE() AND table_name = '{table}'",
         _ => $"SELECT COUNT(*) FROM information_schema.tables WHERE table_name = '{table}'"
      };
      return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) != 0;
   }

   ///<summary>How long a drop of a database may take: PostgreSQL's <c>DROP DATABASE</c> waits for a checkpoint of the whole server, and on<br/>
   /// threadripper, while a test suite ran, one took nearly six minutes, most of it syncing 122,659 files.</summary>
   static readonly TimeSpan PatienceWithADrop = TimeSpan.FromMinutes(10);

   static async Task ExecuteAsync(DbConnection connection, string sql, TimeSpan? patience = null)
   {
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = sql;
      if(patience is {} timeout) command.CommandTimeout = (int)timeout.TotalSeconds;
      await command.ExecuteNonQueryAsync();
   }

   async Task ExecuteAsync(string connectionString, string sql)
   {
      await using var connection = ConnectionTo(connectionString);
      await ExecuteAsync(connection, sql);
   }

   ///<summary>An unpooled connection to the master database, which a specification observes the instance through.</summary>
   internal DbConnection ConnectionToTheMasterDatabase() => _layer switch
   {
      SqlLayer.PgSql => new NpgsqlConnection(new NpgsqlConnectionStringBuilder(MasterConnectionString) { Pooling = false }.ConnectionString),
      SqlLayer.MySql => new MySqlConnection(new MySqlConnectionStringBuilder(MasterConnectionString) { Pooling = false }.ConnectionString),
      SqlLayer.MsSql => new SqlConnection(new SqlConnectionStringBuilder(MasterConnectionString) { Pooling = false }.ConnectionString),
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary>The names of the databases on the instance whose names start with <paramref name="prefix"/>.</summary>
   internal async Task<IReadOnlyList<string>> DatabasesNamedStartingWithAsync(string prefix)
   {
      await using var connection = ConnectionToTheMasterDatabase();
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => "SELECT datname FROM pg_database",
         SqlLayer.MySql => "SELECT SCHEMA_NAME FROM information_schema.SCHEMATA",
         SqlLayer.MsSql => "SELECT name FROM sys.databases",
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      await using var reader = await command.ExecuteReaderAsync();
      var names = new List<string>();
      while(await reader.ReadAsync()) names.Add(reader.GetString(0));
      return [..names.Where(name => name.StartsWith(prefix, StringComparison.Ordinal))];
   }

   ///<summary>Inserts a row into <paramref name="table"/> of the database <paramref name="connectionString"/> connects to, on a connection of its<br/>
   /// own, in a transaction left open: until the returned <see cref="OpenTransaction"/> is disposed, its locks keep a drop of the table, or of<br/>
   /// its database, waiting.</summary>
   internal async Task<OpenTransaction> OpenTransactionHoldingALockOnAsync(string connectionString, string table)
   {
      var (connection, session) = await OpenConnectionOfItsOwnAsync(connectionString);
      var transaction = await connection.BeginTransactionAsync();
      await using var command = connection.CreateCommand();
      command.Transaction = transaction;
      command.CommandText = $"INSERT INTO {table} (id) VALUES (1)";
      await command.ExecuteNonQueryAsync();
      return new OpenTransaction(connection, transaction, session, () => HasEndedWithinAsync(session, TimeSpan.Zero));
   }

   ///<summary>Has every reading of the catalog of the PostgreSQL database <paramref name="connectionString"/> connects to wait, on a connection of<br/>
   /// its own, until the returned <see cref="OpenTransaction"/> is disposed: so that a specification keeps the service checking the tables of a<br/>
   /// returned database for as long as it likes. On PostgreSQL alone, whose catalog a transaction can lock.</summary>
   ///<remarks>It locks <c>pg_depend</c>, which the service's first query of the catalog reads, and which starting a session doesn't.</remarks>
   internal async Task<OpenTransaction> OpenTransactionHoldingUpEveryReadingOfTheCatalogAsync(string connectionString)
   {
      if(_layer != SqlLayer.PgSql) throw new InvalidOperationException($"A transaction locks the catalog of a database on PostgreSQL alone, not on {_layer}.");
      var (connection, session) = await OpenConnectionOfItsOwnAsync(connectionString);
      var transaction = await connection.BeginTransactionAsync();
      await using var command = connection.CreateCommand();
      command.Transaction = transaction;
      command.CommandText = "LOCK TABLE pg_catalog.pg_depend IN ACCESS EXCLUSIVE MODE";
      await command.ExecuteNonQueryAsync();
      return new OpenTransaction(connection, transaction, session, () => HasEndedWithinAsync(session, TimeSpan.Zero));
   }

   ///<summary>A connection of its own to the database <paramref name="connectionString"/> connects to, open and idle: it holds no lock.</summary>
   internal async Task<LeakedConnection> IdleConnectionToAsync(string connectionString)
   {
      var (connection, session) = await OpenConnectionOfItsOwnAsync(connectionString);
      return new LeakedConnection(connection, session);
   }

   ///<summary>A connection of its own to the database <paramref name="connectionString"/> connects to, open, whose session holds a lock it took<br/>
   /// in the database, as Compze's process locks are taken: an advisory lock on PostgreSQL, an application lock on SQL Server, and on MySQL<br/>
   /// a named lock, which a session takes on a connection to the database. MySQL's named locks are the server's, so this one is named for<br/>
   /// the database.</summary>
   internal async Task<LeakedConnection> ConnectionHoldingALockItTookInAsync(string connectionString)
   {
      var (connection, session) = await OpenConnectionOfItsOwnAsync(connectionString);
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => "SELECT pg_advisory_lock(4242)",
         SqlLayer.MySql => "SELECT GET_LOCK(CONCAT('a lock a test took in ', DATABASE()), 0)",
         SqlLayer.MsSql => "EXEC sp_getapplock @Resource = 'a lock a test took', @LockMode = 'Exclusive', @LockOwner = 'Session'",
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      await command.ExecuteNonQueryAsync();
      return new LeakedConnection(connection, session);
   }

   ///<summary>A statement that waits while a connection holds the lock of <see cref="ConnectionHoldingALockItTookInAsync"/> in the database it<br/>
   /// runs in, and holds nothing once it ends: as a statement of a schema, it lets a specification keep the service preparing one database<br/>
   /// for as long as it likes, and prepare the others meanwhile.</summary>
   internal string StatementWaitingForTheLockOfATest => _layer switch
   {
      SqlLayer.PgSql => "SELECT pg_advisory_xact_lock(4242)",
      SqlLayer.MySql => "DO GET_LOCK(CONCAT('a lock a test took in ', DATABASE()), -1), RELEASE_LOCK(CONCAT('a lock a test took in ', DATABASE()))",
      SqlLayer.MsSql => """
                        EXEC sp_getapplock @Resource = 'a lock a test took', @LockMode = 'Exclusive', @LockOwner = 'Session';
                        EXEC sp_releaseapplock @Resource = 'a lock a test took', @LockOwner = 'Session';
                        """,
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   };

   ///<summary><paramref name="sessions"/> connections of their own to the master database, each of whose sessions holds<br/>
   /// <paramref name="locksEach"/> application locks: on SQL Server alone, whose <c>sys.dm_tran_locks</c> lists every lock of the instance.</summary>
   internal async Task<SessionsHoldingLocks> SessionsHoldingLocksAsync(int sessions, int locksEach)
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"Sessions holding many locks are taken on SQL Server alone, not on {_layer}.");
      var connections = await Task.WhenAll(Enumerable.Range(0, sessions).Select(async _ =>
      {
         var connection = (await OpenConnectionOfItsOwnAsync(MasterConnectionString)).Connection;
         await using var command = connection.CreateCommand();
         command.CommandText = $"""
                                DECLARE @lock int = 0;
                                WHILE @lock < {locksEach}
                                BEGIN
                                   DECLARE @resource nvarchar(64) = CONCAT(N'one of many locks ', @lock);
                                   EXEC sp_getapplock @Resource = @resource, @LockMode = 'Shared', @LockOwner = 'Session';
                                   SET @lock += 1;
                                END
                                """;
         await command.ExecuteNonQueryAsync();
         return connection;
      }));
      return new SessionsHoldingLocks(connections);
   }

   ///<summary>How long SQL Server takes to list every lock of the instance once, in <c>sys.dm_tran_locks</c>, as the instance is now.</summary>
   internal async Task<TimeSpan> TimeOfALookAtEveryLockAsync()
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"Every lock of the instance is looked at on SQL Server alone, not on {_layer}.");
      await using var connection = ConnectionToTheMasterDatabase();
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = "SELECT COUNT(*) FROM sys.dm_tran_locks";
      var watch = System.Diagnostics.Stopwatch.StartNew();
      await command.ExecuteScalarAsync();
      return watch.Elapsed;
   }

   ///<summary>Whether <paramref name="session"/> has ended within <paramref name="patience"/>: the server ends a session it was told to end a<br/>
   /// moment after it was told.</summary>
   internal async Task<bool> HasEndedWithinAsync(SqlSession session, TimeSpan patience)
   {
      var deadline = DateTime.UtcNow + patience;
      while(await IsRunningAsync(session))
      {
         if(DateTime.UtcNow >= deadline) return false;
         await Task.Delay(TimeSpan.FromMilliseconds(50));
      }

      return true;
   }

   async Task<bool> IsRunningAsync(SqlSession session)
   {
      await using var connection = ConnectionToTheMasterDatabase();
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => $"SELECT count(*) FROM pg_stat_activity WHERE pid = {session.Id} AND CAST(backend_start AS text) = '{session.Began}'",
         SqlLayer.MySql => $"SELECT COUNT(*) FROM information_schema.PROCESSLIST WHERE ID = {session.Id}",
         SqlLayer.MsSql => $"SELECT COUNT(*) FROM sys.dm_exec_connections WHERE session_id = {session.Id} AND parent_connection_id IS NULL AND CONVERT(varchar(30), connect_time, 126) = '{session.Began}'",
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      return Convert.ToInt64(await command.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture) > 0;
   }

   ///<summary>An open connection to the database <paramref name="connectionString"/> connects to that no driver pool shares, and its session.</summary>
   async Task<(DbConnection Connection, SqlSession Session)> OpenConnectionOfItsOwnAsync(string connectionString)
   {
      var connection = _layer switch
      {
         SqlLayer.PgSql => (DbConnection)new NpgsqlConnection(new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString),
         SqlLayer.MySql => new MySqlConnection(new MySqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString),
         SqlLayer.MsSql => new SqlConnection(new SqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString),
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      await connection.OpenAsync();
      return (connection, await SessionOfAsync(connection));
   }

   ///<summary>The session of a connection to <paramref name="database"/>, from this process's driver pool, as a consumer of a pool opens one,<br/>
   /// after it ran <paramref name="statements"/>: the connection goes back into the driver's pool as this returns.</summary>
   internal async Task<SqlSession> SessionOfAConnectionFromTheDriversPoolAsync(IReservedDatabase database, params IReadOnlyList<string> statements)
   {
      await using var connection = await database.OpenConnectionAsync();
      foreach(var statement in statements)
      {
         await using var command = connection.CreateCommand();
         command.CommandText = statement;
         await command.ExecuteNonQueryAsync();
      }

      return await SessionOfAsync(connection);
   }

   async Task<SqlSession> SessionOfAsync(DbConnection connection)
   {
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => "SELECT pg_backend_pid(), CAST(backend_start AS text) FROM pg_stat_activity WHERE pid = pg_backend_pid()",
         SqlLayer.MySql => "SELECT CONNECTION_ID(), ''", //MySQL never gives a later connection the id of an earlier one.
         SqlLayer.MsSql => "SELECT @@SPID, CONVERT(varchar(30), connect_time, 126) FROM sys.dm_exec_connections WHERE session_id = @@SPID AND parent_connection_id IS NULL", //A pooled session's login_time is that of its last reuse.
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      await using var reader = await command.ExecuteReaderAsync();
      await reader.ReadAsync();
      return new SqlSession(Convert.ToInt64(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture), reader.GetString(1));
   }

   ///<summary>Whether the master connection string logs in to SQL Server with Windows authentication, as this process's Windows account.</summary>
   internal bool MasterLoginIsAWindowsAccount => _layer == SqlLayer.MsSql && new SqlConnectionStringBuilder(MasterConnectionString).IntegratedSecurity;

   ///<summary>Whether the SQL Server runs on this machine, as it tells the name of its machine: a process of this machine logs in to it with<br/>
   /// Windows authentication, while a server of another machine with no domain refuses that.</summary>
   internal async Task<bool> RunsOnThisMachineAsync()
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"Whether the server runs on this machine is read from SQL Server alone, not from {_layer}.");
      await using var connection = ConnectionToTheMasterDatabase();
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = "SELECT CAST(SERVERPROPERTY('MachineName') AS nvarchar(128))";
      return string.Equals((string)(await command.ExecuteScalarAsync())!, Environment.MachineName, StringComparison.OrdinalIgnoreCase);
   }

   ///<summary>The login of SQL Server that <paramref name="connectionString"/> logs in as, in capitals, as SQL Server names it: a Windows<br/>
   /// account's, such as <c>THREADRIPPER\MAGNU</c>, or another, such as <c>SA</c>.</summary>
   internal async Task<string> LoginOfAsync(string connectionString)
   {
      await using var connection = ConnectionTo(connectionString);
      await connection.OpenAsync();
      return await LoginOfAsync(connection);
   }

   ///<summary>The login of SQL Server that <paramref name="openConnection"/> logged in as: see <see cref="LoginOfAsync(string)"/>.</summary>
   internal async Task<string> LoginOfAsync(DbConnection openConnection)
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"Logins are read from SQL Server alone, not from {_layer}.");
      await using var command = openConnection.CreateCommand();
      command.CommandText = "SELECT SUSER_SNAME()";
      return ((string)(await command.ExecuteScalarAsync())!).ToUpperInvariant();
   }

   ///<summary>The login of SQL Server that this process's Windows account logs in as with Windows authentication, in capitals, as<br/>
   /// <see cref="LoginOfAsync(string)"/> reads it.</summary>
   internal static string LoginOfTheWindowsAccountOfThisProcess => (OperatingSystem.IsWindows() ? System.Security.Principal.WindowsIdentity.GetCurrent().Name : $@"{Environment.UserDomainName}\{Environment.UserName}").ToUpperInvariant();

   ///<summary>Whether read-committed snapshot isolation is on in the SQL Server database <paramref name="connectionString"/> connects to.</summary>
   internal async Task<bool> ReadCommittedSnapshotIsOnInAsync(string connectionString)
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"Read-committed snapshot isolation is a setting of SQL Server's databases, not of {_layer}'s.");
      await using var connection = ConnectionTo(connectionString);
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE database_id = DB_ID()";
      return (bool)(await command.ExecuteScalarAsync())!;
   }

   ///<summary>The folder <paramref name="name"/> below the SQL Server instance's default folder for databases, on the instance's machine, which<br/>
   /// this creates there unless it exists: a folder other than the default, for a service to create its databases in.</summary>
   internal async Task<string> FolderBelowTheDefaultDatabaseFolderAsync(string name)
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"A folder for a service's databases is a setting of SQL Server, not of {_layer}.");
      await using var connection = ConnectionTo(MasterConnectionString);
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = "SELECT CAST(SERVERPROPERTY('InstanceDefaultDataPath') AS nvarchar(400))";
      var folder = (string)(await command.ExecuteScalarAsync())! + name;
      command.CommandText = "EXEC master.dbo.xp_create_subdir @folder";
      command.Parameters.Add(new SqlParameter("@folder", folder));
      await command.ExecuteNonQueryAsync();
      return folder;
   }

   ///<summary>The full path of each file, its data and its log, of the SQL Server database <paramref name="connectionString"/> connects to.</summary>
   internal async Task<IReadOnlyList<string>> FilesOfTheDatabaseAsync(string connectionString)
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"A database's files are read here from SQL Server's catalog, not from {_layer}'s.");
      await using var connection = ConnectionTo(connectionString);
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = "SELECT physical_name FROM sys.database_files";
      await using var reader = await command.ExecuteReaderAsync();
      var files = new List<string>();
      while(await reader.ReadAsync()) files.Add(reader.GetString(0));
      return files;
   }

   ///<summary>Whether AUTO_CLOSE is on in the SQL Server database <paramref name="connectionString"/> connects to: whether SQL Server shuts<br/>
   /// the database down as its last connection closes.</summary>
   internal async Task<bool> AutoCloseIsOnInAsync(string connectionString)
   {
      if(_layer != SqlLayer.MsSql) throw new InvalidOperationException($"AUTO_CLOSE is a setting of SQL Server's databases, not of {_layer}'s.");
      await using var connection = ConnectionTo(connectionString);
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = "SELECT is_auto_close_on FROM sys.databases WHERE database_id = DB_ID()";
      return (bool)(await command.ExecuteScalarAsync())!;
   }

   ///<summary>The session of the connection that holds the lock of the service with the pool name <paramref name="poolName"/> on the instance,<br/>
   /// its ownership connection, which goes by the lock's name, followed by the service's machine and process: null while none holds it.</summary>
   internal async Task<SqlSession?> SessionHoldingTheLockOfAsync(string poolName)
   {
      var lockName = $"Compze.DbPool:{poolName}";
      await using var connection = ConnectionToTheMasterDatabase();
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => $"SELECT activity.pid, CAST(activity.backend_start AS text) FROM pg_stat_activity activity JOIN pg_locks locks ON locks.pid = activity.pid WHERE locks.locktype = 'advisory' AND locks.granted AND activity.application_name LIKE '{lockName} on %'",
         SqlLayer.MySql => $"SELECT IS_USED_LOCK('{lockName}'), ''", //MySQL never gives a later connection the id of an earlier one.
         SqlLayer.MsSql => $"SELECT sessions.session_id, CONVERT(varchar(30), connections.connect_time, 126) FROM sys.dm_exec_sessions sessions JOIN sys.dm_exec_connections connections ON connections.session_id = sessions.session_id AND connections.parent_connection_id IS NULL WHERE sessions.program_name LIKE '{lockName} on %' AND EXISTS (SELECT 1 FROM sys.dm_tran_locks locks WHERE locks.request_session_id = sessions.session_id AND locks.resource_type = 'APPLICATION' AND locks.request_status = 'GRANT')",
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      await using var reader = await command.ExecuteReaderAsync();
      if(!await reader.ReadAsync() || await reader.IsDBNullAsync(0)) return null;
      return new SqlSession(Convert.ToInt64(reader.GetValue(0), System.Globalization.CultureInfo.InvariantCulture), reader.GetString(1));
   }

   ///<summary>The sessions of the DbPool service, those of its connections but the ownership connection, that are connected to<br/>
   /// <paramref name="databaseName"/>.</summary>
   internal async Task<IReadOnlyList<SqlSession>> SessionsOfTheServiceConnectedToAsync(string databaseName)
   {
      await using var connection = ConnectionToTheMasterDatabase();
      await connection.OpenAsync();
      await using var command = connection.CreateCommand();
      command.CommandText = _layer switch
      {
         SqlLayer.PgSql => $"SELECT pid, CAST(backend_start AS text) FROM pg_stat_activity WHERE datname = '{databaseName}' AND application_name = 'Compze.DbPool.Service'",
         SqlLayer.MySql => $"""
                            SELECT processes.ID, '' FROM information_schema.PROCESSLIST processes
                            JOIN performance_schema.session_connect_attrs attributes ON attributes.PROCESSLIST_ID = processes.ID AND attributes.ATTR_NAME = 'program_name'
                            WHERE processes.DB = '{databaseName}' AND attributes.ATTR_VALUE = 'Compze.DbPool.Service'
                            """,
         SqlLayer.MsSql => $"""
                            SELECT sessions.session_id, CONVERT(varchar(30), connections.connect_time, 126)
                            FROM sys.dm_exec_sessions sessions JOIN sys.dm_exec_connections connections ON connections.session_id = sessions.session_id AND connections.parent_connection_id IS NULL
                            WHERE sessions.database_id = DB_ID('{databaseName}') AND sessions.program_name = 'Compze.DbPool.Service'
                            """,
         _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
      };
      await using var reader = await command.ExecuteReaderAsync();
      var sessions = new List<SqlSession>();
      while(await reader.ReadAsync()) sessions.Add(new SqlSession(Convert.ToInt64(reader.GetValue(0), CultureInfo.InvariantCulture), reader.GetString(1)));
      return sessions;
   }

   ///<summary>The sessions of the DbPool service connected to <paramref name="databaseName"/> once none is, or once <paramref name="patience"/><br/>
   /// has passed: the sessions the service keeps open that long.</summary>
   internal async Task<IReadOnlyList<SqlSession>> SessionsOfTheServiceLeftConnectedToAsync(string databaseName, TimeSpan patience)
   {
      var deadline = DateTime.UtcNow + patience;
      var connected = await SessionsOfTheServiceConnectedToAsync(databaseName);
      while(connected.Count != 0 && DateTime.UtcNow < deadline)
      {
         await Task.Delay(TimeSpan.FromMilliseconds(100));
         connected = await SessionsOfTheServiceConnectedToAsync(databaseName);
      }

      return connected;
   }

   ///<summary>Has the SQL server end <paramref name="session"/>, and with it the connection whose session it is.</summary>
   internal async Task EndAsync(SqlSession session) => await ExecuteOnTheMasterDatabaseAsync(_layer switch
   {
      SqlLayer.PgSql => $"SELECT pg_terminate_backend({session.Id})",
      SqlLayer.MySql or SqlLayer.MsSql => $"KILL {session.Id}",
      _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
   });

   ///<summary>Drops the databases of each specification's pool on the instance that no service owns, as its lock tells: those a run killed<br/>
   /// before its specifications' disposal left. A pool whose service runs, in this run or another, keeps its databases.</summary>
   ///<remarks>A specification of another run that just stopped its service drops its pool's databases meanwhile: the same database may be<br/>
   /// dropped by both, which <see cref="DropEverythingOfThePoolAsync"/> allows.</remarks>
   internal async Task DropThePoolsOfKilledRunsAsync()
   {
      var served = Served();
      var pools = (await DatabasesNamedStartingWithAsync("spec_")).Select(name => DatabaseOfASpecificationsPool.Match(name))
                                                                  .Where(it => it.Success)
                                                                  .Select(it => it.Groups["pool"].Value)
                                                                  .Distinct()
                                                                  .ToList();
      foreach(var pool in pools)
      {
         var lockName = OwnedSqlInstance.LockNameOf(pool);
         await using var ownershipConnection = served.NewOwnershipConnection(lockName);
         await ownershipConnection.OpenAsync();
         if(await served.TryTakeTheLockAsync(ownershipConnection, lockName, CancellationToken.None)) await DropEverythingOfThePoolAsync(pool);
      }
   }

   ///<summary>The name of a database of a specification's pool, named as <see cref="DbPoolServiceSpecification.PoolName"/> names it.</summary>
   static readonly Regex DatabaseOfASpecificationsPool = new("^(?<pool>spec_[0-9a-f]{8})_[0-9]+$", RegexOptions.CultureInvariant);

   ///<summary>Drops the databases a service with the pool name <paramref name="poolName"/> left on the instance, with whoever is connected<br/>
   /// to them. A database already gone, as one another run dropped meanwhile, is passed over.</summary>
   internal async Task DropEverythingOfThePoolAsync(string poolName)
   {
      NpgsqlConnection.ClearAllPools();
      await MySqlConnection.ClearAllPoolsAsync();
      SqlConnection.ClearAllPools();
      foreach(var database in await DatabasesNamedStartingWithAsync($"{poolName}_"))
         await ExecuteOnTheMasterDatabaseAsync(_layer switch
         {
            SqlLayer.PgSql => $"DROP DATABASE IF EXISTS {database} WITH (FORCE)",
            SqlLayer.MySql => $"DROP DATABASE IF EXISTS {database}",
            SqlLayer.MsSql => $"""
                               IF DB_ID(N'{database}') IS NOT NULL
                               BEGIN TRY
                                  ALTER DATABASE [{database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                                  DROP DATABASE [{database}];
                               END TRY
                               BEGIN CATCH
                                  IF DB_ID(N'{database}') IS NOT NULL THROW;
                               END CATCH
                               """,
            _ => throw new UnreachableException($"{_layer} is not a {nameof(SqlLayer)}.")
         }, PatienceWithADrop);
   }

   async Task ExecuteOnTheMasterDatabaseAsync(string sql, TimeSpan? patience = null)
   {
      await using var connection = ConnectionToTheMasterDatabase();
      await ExecuteAsync(connection, sql, patience);
   }
}
