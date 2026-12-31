# Changelog

All notable changes to the DbPool family will be documented in this file: Compze.DbPool, its SQL layers
Compze.DbPool.MicrosoftSql, Compze.DbPool.MySql and Compze.DbPool.PostgreSql,
Compze.DbPool.ServiceClient, and the DbPool service, Compze.DbPool.Service. They are released together, at one version.

Each package's history before it moved here, from Compze's repository, is in its own CHANGELOG.md under `src/`.

The format is based on [Keep a Changelog](https://keepachangelog.com/).

## [0.47.1-alpha] - 2026-12-31

**You don't need this release:** nothing changes for you in any of the six packages, nor in the action `start-dbpool-service`. Four
internal types moved to other namespaces.

Pools and services of 0.46.0-alpha to 0.47.1-alpha work together either way round.

## [0.47.0-alpha] - 2026-12-29

**This release matters if you catch `DbPoolServiceNotFoundException`: you now get it in fewer cases.** It tells your users that no
DbPool service was found, so it is now thrown only when what the test process met means that:

- every address of the service's machine refused the connection
- the machine's name doesn't resolve
- what answered is no DbPool service of this version

**The change is in the packages that your tests use.** Nothing changed in the DbPool service but its version.

- **Changed: every other failure throws another exception, whose type isn't public,** as it doesn't show whether the service runs. You no
  longer get `DbPoolServiceNotFoundException` when:
  - nothing answers within 5 seconds, as when the service's machine is switched off, or a firewall drops the connection
  - something accepts the connection, and then gives no answer within 45 seconds, or ends the connection each time for 5 seconds
  - the lookup of the machine's name doesn't end within 5 seconds, or fails with an error that doesn't mean that the name doesn't resolve
  - the connection fails with any other error, such as that the network is unreachable, or what Windows and Linux return when no port
    is free on the test's own machine
- **Changed: the process tries for 5 seconds before it gives up after such an error.** Before, it gave up at once. One such error is what
  Linux returns for `localhost`'s address `::1` when IPv6 is turned off. If no service runs there, a test at `localhost` now fails after
  5 seconds, and not with `DbPoolServiceNotFoundException`.
- **The messages say what happened, and no more.** They list each address of the service's machine with its own result, where they named
  only one of them before. A cause that isn't known is told as a possible one, and the advice begins with "If no DbPool service runs".
- **Fixed: with a host name of several addresses, such as `localhost`, a test could fail with "nothing listens",** although only one
  address had refused the connection, and the connection to the other had failed for want of a free port.

Pools and services of 0.46.0-alpha to 0.47.0-alpha work together either way round.

## [0.46.5-alpha] - 2026-12-29

**This release matters if your tests run on Windows, above all with Hyper-V on.** Windows has a defect there: once in a great while, it
fails a new connection as if the machine had no free port, although thousands are free.

**The fix is in the packages that your tests use, so raise their version.** In the DbPool service, only the last point below changed.

- **Fixed: tests could fail with `DbPoolServiceNotFoundException`, "No DbPool service was found", although the service ran.** It happened
  when Windows failed the first connection of a test process so. The process now connects once more, from another port, and writes a
  line about it to standard error. If that fails too, as when the machine really has no free port, you get the same exception as
  before.
- **The DbPool service also tries once more when Windows fails its listener so,** which can only happen with `Port` 0, where Windows
  picks the port. Before, the service didn't start.

Pools and services of 0.46.0-alpha to 0.46.5-alpha work together either way round.

## [0.46.4-alpha] - 2026-12-26

**This release matters if one of your DbPool service's database servers can be down, or too busy to answer,** as when a test run fills
the processors. The service then stopped answering for the databases of that server, and could give up the databases it had already
lent there.

**The fixes are in the DbPool service, so upgrade that:** in CI, raise the tag of the action `start-dbpool-service` to
`v0.46.4-alpha`. Nothing changed in the other packages but their version.

- **Fixed: while a server didn't answer, the service refused nothing and showed nothing.** It tried to connect to the server, and did
  nothing else for that server until the connection timed out. Your tests could give up after 45 seconds without learning why, and
  `compze-dbpool-service status` and the web pages waited too. The service now refuses a pool once it has waited for
  `HowLongAPoolWaits`, 30 seconds unless you set it, and says that it still waits for the server. `status` is answered at once. You can
  now set a long `Connect Timeout` in a master connection string without making this worse.
- **Fixed: a login that timed out could cost you every database the service had lent.** Each second, the service reads how the server's
  commits wait for the disk, which may take a new login. When that failed, the service gave up its lock on the server, and reset every
  database it had lent there, while your tests used them. It now logs the failure and goes on.
- **Lending goes on while the service waits to hear whether it still holds its lock on the server.** Before, every request waited for
  that answer, which it asks for each second. A server that hangs can keep it waiting for 30 seconds or more, and the service then
  gives the lock up, as before.
- **The service starts without a server that hasn't let it in within 5 seconds,** and goes on trying. Before, it waited for the
  connection to time out, and lent no server's databases until then.
- **A pool that asks for `CommitDurability.Full` or `CommitDurability.Delayed` waits for a server that the service hasn't owned yet.**
  Before, it was refused at once, as the service didn't know yet how that server commits.
- **Fixed, with two MySQL servers: a pool could be refused because "No pool with the id … is open".** It happened when the pool opened
  before the service had connected to the server that it lends from by default, and reserved its next database after.
- **The service stops within about 10 seconds although a server doesn't answer.** Before, it waited for its connections to time out.

**SQL Server on the service's own Windows machine:** if your connections to it time out while the processors are full, see
[the service's README](src/Compze.DbPool.Service/README.md) for the data source `lpc:localhost` with a longer `Connect Timeout`, and for
when not to use it.

Pools and services of 0.46.0-alpha to 0.46.4-alpha work together either way round.

## [0.46.3-alpha] - 2026-12-26

**This release matters only if you want to be sure that a refused return always reaches your test.** Everyone else can skip it: the
bug needs a connection to the DbPool service to break at the moment a pool is disposed.

**The fix is in the DbPool service, so upgrade that:** in CI, raise the tag of the action `start-dbpool-service` to
`v0.46.3-alpha`. Nothing changed in the other packages but their version.

- **Fixed: disposing a pool could succeed although the service had refused to take its databases back.** The service refuses when a test
  changed the tables its pool declared, or when a pool of another process that joined a shared reservation is still open. When the
  connection broke before the answer came, the pool asked again, and the service then accepted. So you weren't told of the mistake
  in your test. The service now gives the same answer as the first time.

Pools and services of 0.46.0-alpha to 0.46.3-alpha work together either way round.

## [0.46.2-alpha] - 2026-12-26

**This release matters only if you share a reservation with another process,** with `IReservedDatabase.ShareReservation` or
`IReservedDatabase.ShareReservationAsync`, and that process can end without disposing its pool, as when a test kills it. Everyone
else can skip the release.

**The fixes are in the DbPool service, so upgrade that:** in CI, raise the tag of the action `start-dbpool-service` to
`v0.46.2-alpha`. In the other packages, only documentation changed.

- **Fixed: disposing the pool that shared the reservation could throw although the other process had already exited,** saying that
  "a pool of another process that joined it was still open". The service hadn't noticed yet that the process had ended. It now
  waits for that, for at most five seconds.
- **Disposing the pool while the other process's pool really is open still throws,** with the same message, but only after those five
  seconds. In a service whose `HowLongAPoolWaits` is shorter than ten seconds, the wait is half of that.
- **Fixed: a killed process could leave locks behind in the shared database.** The database server may end the sessions of a killed
  process late. The service now ends those that still hold locks before it empties the database and lends it again. It already did so
  for the databases a killed process had reserved itself, but not for those it had joined.
- **Fixed: a pool that had shared nothing could be refused in the same way.** It happened to a pool that was lent the database next,
  while a process that had joined the earlier reservation still had its pool open.

Pools and services of 0.46.0-alpha, 0.46.1-alpha and 0.46.2-alpha work together either way round.

## [0.46.1-alpha] - 2026-12-24

**This release matters only if you cancel PostgreSQL connection opens over TLS on Windows.** Npgsql uses TLS by default when the
server offers it. Everyone else can skip the release: nothing else changed.

- **Fixed: on Windows, a PostgreSQL connection open that you cancelled could fail with an `NpgsqlException`** instead of an
  `OperationCanceledException` with your token. Code that takes any other exception for a failure then took your cancellation for
  one. It concerns the connections DbPool opens for you, with `IReservedDatabase.OpenConnectionAsync`.
- **It was very rare:** the cancellation had to come just as the TLS handshake began to read from the socket. Of 13,971 opens cancelled
  at about that moment on purpose, one failed so.

**The service needs no upgrade:** nothing changes for it. Pools and services of 0.46.0-alpha and 0.46.1-alpha work together either way
round.

## [0.46.0-alpha] - 2026-12-24

**All six packages require Compze.Threading 0.33.0 or later,** up from 0.32.1. Upgrading DbPool upgrades your Compze.Threading too,
or fails to restore if you pin an older version of it, and that release has breaking changes. DbPool's own API and behavior are
unchanged.

**What to change in code of yours that uses Compze.Threading:**

- **Its assertion exceptions are other types now,** those of Compze.Internals.Contracts in place of Compze.Contracts'. A `catch`
  or a specification that names one of the old types no longer finds it. Name the .NET exception instead:
  `InvalidOperationException` for `StateAssertionFailedException`, and `ArgumentException` for `ArgumentAssertionFailedException`.
- **It no longer brings in Compze.Contracts.** Code that uses Compze.Contracts without referencing it no longer compiles: reference
  Compze.Contracts 0.8.0, or move to Compze.Internals.Contracts.
- **If you use Compze.Threading.Interprocess, upgrade it to 0.34.0-alpha at the same time.** The version before it, 0.33.2-alpha,
  requires exactly Compze.Threading 0.32.1.

The changelog of
[Compze.Threading 0.33.0](https://github.com/mlidbom/Compze.Threading/blob/main/src/Compze.Threading/CHANGELOG.md) has the details.

**Compze.DbPool and Compze.DbPool.ServiceClient now depend on Compze.Unit 0.8.0 directly.** They used it before too, but got it only
through Compze.Threading's dependencies. You get the same package as before.

**The service needs no upgrade.** It brings its own copy of Compze.Threading, and nothing else changed in it. Pools and services of
0.45.0-alpha and 0.46.0-alpha work together either way round.

DbPool's specifications now use Compze.Must 0.23.0 and Compze.Threading.Testing 0.31.0-alpha, whose `ExhaustedThreadPool` replaces
their own copy of it. These are test dependencies only.

## [0.45.0-alpha] - 2026-12-24

**Compze.DbPool.Service: the service starts fewer databases that nobody waits for.** When no database with a pool's schema is
ready, the service prepares one for the reservation. Often another pool returns one first, and the reservation is lent that.
The preparation went on with nobody waiting for it, while the next reservation started one more. On a busy MySQL server they
piled up, and slowed down the tests' own statements too.

- **A reservation now takes over a preparation that no reservation waits for any longer,** when it gives the same schema and commit
  durability. If that preparation fails, the reservation gets another.
- **In our measurements on MySQL, the service started 37 % fewer preparations in one load, and 66 % fewer in the other,** by the
  medians of five runs each. The median wait for a database was shorter in eight of ten pairs of runs. Some waits were longer: in the
  second load, the 95th percentile rose from 7.8 to 11.5 seconds. The measurements are in
  [How DbPool lends a database with its schema](src/Compze.DbPool/dev_docs/lending-databases-with-their-schemas.md#measuring-it).
- **The log's line each minute, `compze-dbpool-service status` and the web page show it:** the databases lent once they were
  prepared, the preparations started, and those taken over. The wording of the line has changed: it said "prepared 75 first" of
  preparations that it had only started.
- **`status --json` has one more count in `LastMinute`: `PreparationsTakenOver`.**

**To have it, upgrade the service.** Nothing changed in the other packages but their version. Pools and services of 0.44.0-alpha and
0.45.0-alpha work together either way round.

## [0.44.0-alpha] - 2026-12-24

**The GitHub action `start-dbpool-service` now also starts PostgreSQL and MySQL on Linux,** the ones that GitHub's Linux image has
installed, when your job provides none. So a Linux job no longer needs to download their container images, which registries at
times refuse.

- **A server that your job provides is left as it is.** It is your job's when something answers at its port of localhost, or when the
  job sets the environment variable of its master connection string, such as `COMPZE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING`.
  Jobs with service containers work as before.
- **The servers it starts have what the tests need:** the development password and room for 2,000 connections. The action's log
  gives their versions, which are those of GitHub's image: PostgreSQL 18 and MySQL 8.4 on `ubuntu-latest` today.
- **For later steps, it sets `PGPASSWORD` and `POSTGRESQL_SERVICE`,** as on Windows, and `PGUSER` and `PGHOST`, when it has started
  PostgreSQL. So `psql` reaches the server without arguments.
- **SQL Server on Linux is still your job's to provide,** as GitHub's image has none. The action now fails at once, and says so, when
  it finds none, in place of after a minute.
- **When a server doesn't start, the action fails and prints that server's log.**

**What you can delete from a Linux job once you raise the tag to `v0.44.0-alpha`:**

1. **The service containers of PostgreSQL and MySQL,** with the steps that raise their limits of connections, or your own steps that
   start the image's servers. Keep a container when your tests need a version that the image doesn't have.
2. **`COMPZE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING` and `COMPZE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING`,** where the job sets
   them for those containers: while one is set, the action starts no such server.

A step before the action that uses one of the servers must move after it.

**The packages:** nothing changed in them but their version. Pools and services of 0.43.0-alpha and 0.44.0-alpha work together either way
round.

## [0.43.0-alpha] - 2026-12-24

**New: a GitHub action that starts the DbPool service in a CI job,** in place of scripts of your own:

```yaml
- uses: mlidbom/Compze.DbPool/.github/actions/start-dbpool-service@v0.43.0-alpha
  id: dbpool-service
  with:
    servers: MsSql MySql PgSql
```

- **It starts the service of the release whose tag you name.** The job needs the .NET 11 SDK and no tool manifest.
- **On Windows, it first starts SQL Server LocalDB and PostgreSQL,** which GitHub's image has installed. On Linux, your job
  provides the servers. Compze.DbPool.Service's README, "In a GitHub Actions job", has the details.
- **It fails when the service can't own one of the servers within a minute.** The scripts it replaces waited only until the
  service took connections, so a server that didn't run showed up as failed tests.
- **A later step can stop the service, start it again and print its log,** by the script that the action's output
  `service-script` names.

**To replace your copies of Compze's or DbPool's CI scripts:**

1. **Use the action where `start-dbpool-service.sh` ran,** after `actions/setup-dotnet` and, on Linux, once the servers run. Name
   the servers that the script was given.
2. **Delete the steps that used `sql-server-on-windows` and `postgresql-on-windows`.** The action does what they did, and sets
   the same environment variables: `COMPZE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING`, `PGPASSWORD` and `POSTGRESQL_SERVICE`.
   They are set from the action on, so move a step that needs them after it.
3. **Print the log with the action's script:** `bash "${{ steps.dbpool-service.outputs.service-script }}" log`. The log is no
   longer at `$RUNNER_TEMP/dbpool-service.log`.
4. **Replace `stop-dbpool-service.sh` and a later `start-dbpool-service.sh`** with the same script's `stop` and `start`. `start`
   fails when the service already runs.
5. **Delete the scripts, the two actions, and `compze.dbpool.service` from `.config/dotnet-tools.json`,** unless something else
   runs the tool from there. From then on, raise the tag as you upgrade DbPool's packages.

**The packages:** all six require Compze.Threading 0.32.1 or later, up from 0.32.0, which fixes a condition wait that could time
out without evaluating its condition after its timeout expired. Nothing else changed in them. Pools and services of 0.42.0-alpha
and 0.43.0-alpha work together either way round.

DbPool's specifications now use Compze.xUnitBDD and Compze.xUnitMatrix 0.18.1-beta. These are test dependencies only.

## [0.42.0-alpha] - 2026-12-21

**Upgrade DbPool to 0.42.0-alpha and Compze.Threading to 0.32.0 together.** Compze.Threading renamed the
return types of `ConfigureAwaitBX.caf`. Older DbPool binaries refer to those types and fail at runtime
with Compze.Threading 0.32.0. Rebuild other assemblies that call `ConfigureAwaitBX.caf` too.

**Breaking API renames.** Update the calls below and rebuild every library that uses them. Upgrade those
libraries together with DbPool. The arguments and return types are unchanged.

| Package | Operation | New call |
|---|---|---|
| Compze.DbPool | Get a database by reservation name | `IDbPool.GetDatabase(reservationName)` |
| Compze.DbPool | Get a database another process shares | `IDbPool.GetDatabase(sharedReservation)` |
| Compze.DbPool | Share a reservation | `IReservedDatabase.ShareReservation()` or `IReservedDatabase.ShareReservationAsync()` |
| Compze.DbPool.MicrosoftSql | Create a SQL Server pool | `IDbPool.NewMsSql()` |
| Compze.DbPool.PostgreSql | Create a PostgreSQL pool | `IDbPool.NewPgSql()` |
| Compze.DbPool.MySql | Create a MySQL pool | `IDbPool.NewMySql()` |

Both overloads of `IDbPool.GetDatabase` and `IDbPool<TConnection>.GetDatabase` return a handle.
The first connection opened through it reserves the database or joins the shared reservation.
Sharing a reservation before opening a connection still reserves the database.

The pool and service now refer to `TestDatabaseSchemas.CreatedByUsers` in their schema error messages,
as Compze.Sql.Testing 0.82.0-alpha calls it.

**Compze.DbPool.ServiceClient and Compze.DbPool.Service** use the same protocol as before.
A 0.41.0-alpha service can serve 0.42.0-alpha clients.

DbPool's specifications now use Compze.Must 0.21.0, Compze.xUnitBDD 0.18.0-beta and Compze.xUnitMatrix
0.18.0-beta. These are test dependencies only. If your tests use Compze.Must, upgrade it to 0.21.0 or
later before upgrading Compze.Threading so that `MustActions.ThrowAsync` continues to work.

## [0.41.0-alpha] - 2026-12-20

- **Compze.DbPool and Compze.DbPool.Service** now preserve your cancellation token when you cancel an
  asynchronous connection open and the driver reports cancellation with a different token. In particular,
  SqlClient can return `CancellationToken.None` on SQL Server. You can now match the cancellation to your
  request by checking `OperationCanceledException.CancellationToken`.
- Upgrade the pool packages for your opens and the service for its own opens. The public API and service
  protocol are unchanged.

## [0.40.0-alpha] - 2026-12-20

- **Compze.DbPool and Compze.DbPool.Service** now report cancellation when you cancel an asynchronous
  PostgreSQL connection open during the TLS handshake and Npgsql wraps the cancellation in an
  `Npgsql.NpgsqlException`. You get a `System.OperationCanceledException` with your token and the driver
  exception inside. A genuine handshake failure still reaches you unchanged.
- Upgrade the pool packages for your own opens and the service for its opens during shutdown.
  The public API and service protocol are unchanged.

## [0.39.0-alpha] - 2026-12-20

- **Compze.DbPool.Service on PostgreSQL** now reclaims space when a test returns a database with a declared
  schema. It truncates tables it finds larger than 1 MiB, counting indexes and TOAST, together with tables
  referencing them. Later tests avoid scanning the large files left by earlier tests. Growth confined to indexes
  can go unnoticed until PostgreSQL refreshes its size estimates.
- Upgrade the service to get this change. Existing clients keep working. The public API, protocol and emptying
  on SQL Server and MySQL are unchanged.

## [0.38.0-alpha] - 2026-12-19

- **Compze.DbPool.Service on SQL Server** removes schemas, sequences, user-defined types, table types and XML
  schema collections before lending a database again. A test can now create the same schema on each run.
  When dependencies such as a schema-bound view prevent the usual reset, the service closes idle connections
  and recreates the database.
- **Pools using `IDbPool.DeclareSchema`** now get a refusal on disposal for changes the service previously missed,
  even when the borrower left the tables alone. These include added schemas and types on SQL Server and PostgreSQL,
  PostgreSQL triggers and MySQL scheduled events. The service resets the database before lending it again.
- Upgrade the service to get these fixes. Existing clients can keep using it without changes.

## [0.37.0-alpha] - 2026-12-14

- **Requires a newer minor version of Compze.Threading:** 0.29.0 (was 0.28.0), which marks its bux classes BX, not CE: BX
  marks a bux, our word for beautifying, simplifying extensions for another library. Every package of the DbPool family
  takes it through Compze.DbPool. Upgrading to this version upgrades Compze.Threading, Compze.Underscore 0.8.0 and
  Compze.Unit 0.8.0 too, so their changelogs apply to this upgrade as well. What code of yours that uses them renames:
  - `LazyCE<TValue>` is `LazyBX<TValue>`.
  - `Unit` is in the root namespace `Compze`: `using Compze.SystemCE;` for it becomes `using Compze;`, needed only outside
    a namespace under `Compze`, and `using static Compze.SystemCE.UnitStatics;` becomes `using static Compze.UnitStatics;`.
  - Code compiled against Compze.Threading 0.28.0 that calls `caf()`, `Task.RunOnThreadPoolAsync`,
    `Task.RunOnDedicatedThreadAsync`, `TryWaitAsync` or `ThreadPool.DescribeState` compiles unchanged, but must be rebuilt.
  - Code of yours that also references Compze.Threading.Interprocess needs it at 0.29.0-alpha: each version of it
    requires exactly its own family's Compze.Threading.
- Nothing else changed.

## [0.36.0-alpha] - 2026-12-14

- **A pool that names no commit durability gets the fastest:** `CommitDurability.Fastest` replaces `AsTheServerIs`, in
  Compze.DbPool, as the default of `IDbPool.MsSql(…)`, `MySql(…)` and `PgSql(…)`. Code that wrote `AsTheServerIs` writes
  `Fastest`, or leaves the argument out. The database servers may then keep the settings they are installed with, whose
  commits wait for the disk, as production's do, and the tests still run fast.
  - **SQL Server and PostgreSQL:** the pool's databases commit `Delayed`, however the server is set up.
  - **MySQL:** the DbPool service lends the pool from a MySQL server it owns whose commits don't wait for the disk, wherever
    its configuration names it, and with none, from the first configured, committing as that server is set up.
  - `Full` and `Delayed` are as they were: a pool gets exactly what it asks for, or its first reservation throws.
- **Compze.DbPool.Service on SQL Server sets a database it creates or resets to `DELAYED_DURABILITY = FORCED`,** as a pool
  asking for `Fastest` needs it, so lending it to such a pool sets nothing; a database lent to a pool asking for `Full` is
  set to `DISABLED` as before.
- **Compze.DbPool.Service's `status` and web pages** show a pool that asked for the fastest as `Fastest: Delayed` or
  `Fastest: Full`, what its instance gives it.
- **Pools and services of 0.35.0-alpha and 0.36.0-alpha work together either way round:** the protocol stays at version 2,
  and names `Fastest` as 0.35.0-alpha named its default, `AsTheServerIs`. A pool of 0.35.0-alpha asking for its default
  gets `Fastest` from a service of 0.36.0-alpha. A pool of 0.36.0-alpha asking for `Fastest` gets from a service of
  0.35.0-alpha its databases as their server commits, which on a server with the settings it is installed with is `Full`,
  and on MySQL from the first MySQL server configured. Pools of 0.34.0-alpha and earlier, which name no durability, get
  `Fastest` from a service of 0.36.0-alpha.
- **Compze.DbPool.Service's README no longer has test servers set up for speed:** a server keeps the commit settings it
  is installed with, and a second MySQL server, set up for speed, lends the MySQL pools that ask for `Fastest` or
  `Delayed`. The development command `C-Install-DelayedMySqlServer` installs it on a Windows machine, in place of
  `C-Install-DurableMySqlServer`, whose second server waited for the disk.

## [0.35.0-alpha] - 2026-12-14

- **A pool chooses whether its databases' commits wait for the disk:** `IDbPool.MsSql(durability: CommitDurability.Full)`,
  `MySql(…)` and `PgSql(…)` take a new `CommitDurability`, in Compze.DbPool: `AsTheServerIs`, the default and what every
  pool got before, `Full`, each commit returning once it is on disk, as production servers are set up, or `Delayed`, for
  fast tests. A test server set up for speed doesn't wait, so a performance test that measures what production would see
  asks for `Full`. Every engine gives a pool what it asks, or its first reservation throws, naming the DbPool service and
  the server it lacks: never the other durability. A pool that joins a shared reservation asks for the durability of the
  pool that shares it, or the join is refused.
  - **SQL Server:** the service sets each database lent, its `DELAYED_DURABILITY`.
  - **PostgreSQL:** each session the pool opens starts with `synchronous_commit` set so, an option of the connection
    string the service lends: `ALTER DATABASE … SET` would reach only sessions started after it, while a process keeps
    pooled sessions to the databases it is lent again. `Options` a consumer gives through `WithConnectionSettings` come
    after the service's, rather than in their place. A server with `fsync` off can't give `Full`.
  - **MySQL:** a server sets it for every database on it, so Compze.DbPool.Service's configuration may name several MySQL
    instances, `"MySql": ["…", "…"]`, and the service lends each pool from one that commits as it asks; the first
    configured lends those that ask for neither. The development command `C-Install-DurableMySqlServer` installs a second
    MySQL server on a Windows machine, set up as production's are.
- **Compze.DbPool.Service sets a returned database back as its server is set up:** a SQL Server database's
  `DELAYED_DURABILITY`, and a PostgreSQL database's own settings, `ALTER DATABASE … SET`, which a test that set them left to
  the next borrower before.
- **Compze.DbPool.Service reads how each server commits** as it takes the server's lock, and each second after, and its
  `status` and web pages show it for each instance, with the settings that decide it, and for each pool and database lent
  what its pool asked for. In `status --json`, `ServerCommitDurability` of each instance and `Durability` of each pool.
- **Upgrade the services before asking for a durability:** the protocol stays at version 2, so clients and services of
  0.34.0-alpha and 0.35.0-alpha work together either way round. A pool of 0.35.0-alpha that asks an older service for
  `Full` or `Delayed` throws `NotSupportedException` as it first reserves, since such a service ignores the request and
  lends as the server commits; one that asks for neither reserves as before.

## [0.34.0-alpha] - 2026-12-11

- All six DbPool packages now require Compze.Threading 0.28.0 or later, up from 0.27.0-alpha.
  Compze.Threading now releases independently of Compze.Threading.Interprocess and Compze.Threading.Testing.
  Consumers that also use Compze.Threading.Interprocess need 0.28.0-alpha to pair with Compze.Threading 0.28.0.

## [0.33.0-alpha] - 2026-12-11

- **Requires a newer minor version of Compze.Threading:** 0.27.0-alpha (was 0.26.0-alpha), which renamed `LazyCE`'s
  `IsInitialized` to `IsValueCreated` and its `ValueIfInitialized()` to `ValueIfCreated()`: code of yours that reads them
  must change. Every package of the DbPool family takes it through Compze.DbPool. Upgrading to this version upgrades
  Compze.Threading too, so its changelog applies to this upgrade as well. Code of yours that also references
  Compze.Threading.Interprocess needs it at 0.27.0-alpha: each version of it requires exactly its own family's
  Compze.Threading.
- Nothing else changed.

## [0.32.0-alpha] - 2026-12-11

- **Compze.DbPool.Service, run by the scheduled task `install-logon-task` registers, runs at normal priority** for the
  processor, memory and the disk, as a process started from a console. The task named no priority, and Task Scheduler's
  default, 7, starts a task's process at below-normal priority for the processor, memory priority 2 and low I/O priority.
  On a busy machine the service's memory went to the pagefile first, and its threads waited for their pages to be read
  back behind every other process's reads and writes: it answered nothing for minutes while it listened, and tests
  failed with no answer within 45 seconds. **A task registered by an earlier version keeps its priority: raise it,** as
  `$task = Get-ScheduledTask Compze.DbPool.Service; $task.Settings.Priority = 4; Set-ScheduledTask -InputObject $task`
  does, and restart the task. A Windows service runs at normal priority already.
- **The service's line saying that it runs names its process id,** with which to find or dump it.
- **Compze.DbPool.ServiceClient says what it saw when a request got no answer:** that the connection was made and the
  request sent, and that no answer came within 45 seconds. It no longer guesses that an older DbPool service or another
  program listens there, nor says how to start a service, which may run and be too busy to answer: the service that
  went silent so was told of as both. A process's first request still ends with `DbPoolServiceNotFoundException`, now
  "No DbPool service answered: …". An answer of another protocol is still told of as from an older service or another
  program, with how to start a service.
- The other packages are unchanged but for their version.

## [0.31.1-alpha] - 2026-12-11

- **Compze.DbPool.ServiceClient says on the standard error when a lend or a join of a database took two seconds or more,**
  as it says what else it handled: the reservation, how long it took, the database lent, its engine, and the DbPool
  service that lent it. One of a database the service had ready takes milliseconds; one that waited seconds, such as for
  a database server that stalls on its disk, ate much of the time a test that waited for it had, and said nothing of it.

## [0.31.0-alpha] - 2026-12-10

- **Compze.DbPool.Service creates its SQL Server databases one at a time,** so that no CREATE DATABASE fails for want of
  the model database's lock. SQL Server's CREATE DATABASE copies model while it holds a lock on it, and one that can't
  take that lock in time fails, with error 1807, "Could not obtain exclusive lock on database 'model'": the service then
  retired the database. On a GitHub Windows runner's LocalDB, whose model is on a slow drive, one creation took 38 s, one
  begun beside it failed so after 27 s, and a test was refused a database. A creation now waits in the service for the
  one before it. Where creations are quick, those that ran side by side run one after another: about half a second to a
  second and a half each on that runner's LocalDB, 0.8 s at the median.
- **A connection open that its cancellation token cancels throws an `OperationCanceledException`,** as any cancelled
  open does, also when the cancellation comes just as the open looks up the database server's host name: .NET on Windows
  then throws a `SocketException` (WSA_E_CANCELLED, 10111), which Npgsql passes on. For `OpenConnectionAsync` of a
  database that a PostgreSQL pool reserved, and for Compze.DbPool.Service, whose stop could fail with that exception as
  the service took its lock on a PostgreSQL instance.
- **Requires a newer minor version of Compze.Threading:** 0.26.0-alpha (was 0.20.0-alpha), whose API added to what
  0.20.0-alpha had and changed none of it. Every package of the DbPool family takes it through Compze.DbPool, and runs
  its blocking work on a thread of its own with Compze.Threading's `Task.RunOnDedicatedThreadAsync`, in place of a copy
  of its own. Upgrading to this version upgrades Compze.Threading too, so its changelog applies to this upgrade as well.

## [0.30.0-alpha] - 2026-12-10

- **Compze.DbPool.Service can create its SQL Server databases' files in a folder of your choosing:**
  `"MicrosoftSqlDatabaseFolder"` in its configuration file names a folder on the SQL Server's machine, which must exist,
  and each database the service creates has its data file and its log there. Unless set, they go to the instance's
  default folder, as before. SQL Server LocalDB puts a database whose files CREATE DATABASE doesn't name in its Windows
  account's profile folder, whatever its default folder is set to: on a GitHub Windows runner that is C:, the
  operating-system disk, whose writes took 4 to 23 ms on average in Compze's CI against under 1 ms on D:. Eight
  databases created at once there took up to 21 s as the tests started, and in three jobs no database was ready within
  the 30 s a reservation waits. A database the service created before keeps its files where they are.
- The other packages are unchanged but for their version.

## [0.29.1-alpha] - 2026-12-09

- **Compze.DbPool.Service creates its SQL Server databases with AUTO_CLOSE off.** SQL Server Express, and so LocalDB,
  creates each database with it on, whatever the model database has: it then shut a pool's database down as its last
  connection closed, and the next login waited while it started it up again. On a GitHub Windows runner's LocalDB,
  Compze's suite had each database started up again up to 6 times, and a login timed out after 15 seconds in its
  post-login phase, where that wait is. Other editions create databases with it off, so nothing changes on them. A
  database that an earlier service created keeps its setting.
- The other packages are unchanged but for their version.

## [0.29.0-alpha] - 2026-12-08

- **`compze-dbpool-service status --json` prints the service's snapshot as JSON,** for a program to read, alone or with
  `--service <host:port>`: each property under the name it has in the service's code, as the service's README lists
  them. Like the text, it holds no credentials.
- **Each SQL instance of the snapshot has an `Address`:** where the service reaches it, `host:port` for PostgreSQL and
  MySQL, SQL Server's data source, beside its `Server`, such as `PostgreSQL at localhost:5432`. The status command of
  0.29.0-alpha still reads a service of 0.27.0-alpha on, whose snapshot has no `Address`: it is null in the JSON.
- The other packages are unchanged but for their version.

## [0.28.1-alpha] - 2026-12-08

- **Compze.DbPool.Service's web page is now three pages,** joined by a link bar on top of each, so that what a page
  shows no longer runs off below what its reload every two seconds brings back to the top:
  - `/`, an overview: the configuration, each SQL instance's counts, and the lending of the last minute. The counts of
    the databases lent and the pools open link to their pages.
  - `/databases-lent`: each database lent, with its reservation, the process holding it, its id and machine, since when,
    and until when.
  - `/pools-open`: each pool open.
  Still plain HTML with no script. `compze-dbpool-service status` prints the same as before.
- The other packages are unchanged but for their version.

## [0.28.0-alpha] - 2026-12-08

- **Compze.DbPool.Service can have the tests on its own machine log in to SQL Server as their Windows accounts:**
  `"MicrosoftSqlWindowsAuthenticationOnThisMachine": true` in its configuration file has it lend a pool whose process runs
  on Windows on its machine a connection string with Windows authentication and no password. Pools on other machines keep
  the master connection string's login, as do the service's own connections. Off unless set: nothing changes without it.
  SQL Server 2025 checks a password with PBKDF2 at each login, about 144 ms of processor time on threadripper, against
  2.4 ms for a Windows login; logins were two-thirds of its processor time in a run of Compze's suite there.
  - For a SQL Server on the service's machine, where each account the tests there run as has a login with rights in the
    pool's databases, such as a sysadmin's.
  - The service knows a pool's process runs there when the connection that opened the pool came from the machine, and the
    pool's client says its process runs on Windows on a machine of the service's name.
  - The status command and web page show the setting.
- **Compze.DbPool.ServiceClient** tells the service whether a pool's process runs on Windows. A client of 0.27.0-alpha or
  earlier doesn't, and keeps the password login with any service; clients and services of 0.25.0-alpha on still work
  together in either order of upgrade.
- **Compze.DbPool.MicrosoftSql:** when SQL Server refuses a Windows login the service lent, opening the connection throws
  an exception that names the account, the server and the database, says the service lent a Windows login, and what to
  do, with SqlClient's "Login failed" inside. It never falls back to the password.
- The other packages are unchanged but for their version.

## [0.27.0-alpha] - 2026-12-08

- **`compze-dbpool-service status` shows what a running Compze.DbPool.Service is doing:** its configuration; for each
  SQL instance, the databases there, those lent, those free and those on their way to ready; each database lent, its
  reservation, the process holding it, with its id and machine, and since when; the pools open; and how it lent its
  databases in the last whole minute. `--service <host:port>` asks a service on another machine. It asks over the
  service's own protocol, at the port it lends at; a service of 0.26.1-alpha or earlier can't answer it, and the command
  says so.
- **The service serves the same as a web page,** at `http://<ListenOn>:<WebPagePort>/`, when its configuration names a
  `WebPagePort`: plain HTML that loads itself again every two seconds. No page unless configured; the configuration file
  the first run writes names 7532.
- **The service now needs the ASP.NET Core runtime,** which the .NET SDK includes. A machine with only the .NET runtime
  needs the ASP.NET Core runtime of the same version too.
- The service's log line as it takes an instance says how many databases of its pool it may have there. Its README
  documents the configuration's optional properties, and the settings of a test database server.
- **Compze.DbPool.ServiceClient:** the protocol has the new request internally, at the same version, 2: clients and
  services of 0.25.0-alpha on still work together in either order of upgrade. Nothing changes for its users.
- The other packages are unchanged but for their version.

## [0.26.1-alpha] - 2026-12-07

- **Compze.DbPool.ServiceClient** now reports the host name and how long it waited when DNS resolution times out
  while connecting to the DbPool service.

## [0.26.0-alpha] - 2026-12-07

- When a database reservation times out, **Compze.DbPool.Service identifies the three processes holding the most
  databases**. For each, the refusal gives its process name, id, machine, and how many databases and pools it holds.
  It totals the remaining processes and counts pools whose clients omitted the process separately. The service also
  identifies the process in its log when it takes back a pool's databases after its connection ends.
- **Compze.DbPool.ServiceClient** reports the process when it opens a pool. Clients and services using protocol version 2,
  including 0.25.0-alpha, can be upgraded in either order.

## [0.25.0-alpha] - 2026-12-07

- **Compze.DbPool.Service starts a session for its own work in a PostgreSQL or MySQL database rarely, rather than for each
  step.** Checking the tables of a returned database, emptying it, setting it up and resetting it each opened a session of
  its own: about 2,200 of the 5,000 PostgreSQL sessions of a run of Compze's suite, each a process of the server's on
  Windows. On MySQL the service now works on a pooled session to the master database, switched into the database and back
  out, as it did on SQL Server. A PostgreSQL session can't switch databases, so the service keeps a pooled session of its
  own in each database it works in, idle there for up to five minutes, and closes it before it drops the database. In
  Compze's suite, PostgreSQL started 43% fewer sessions and used about 30% less processor time, and MySQL 43% fewer
  connections.
- **A borrower that counts the sessions in its PostgreSQL database counts the service's idle one,** which goes by the
  application name `Compze.DbPool.Service`. A borrower may end it, as one that ends every session in its database does: the
  service replaces it.
- **The MySQL master connection string's database is where the service's sessions go back to:** the `mysql` database, as
  the configuration file the service writes names it. One naming no database has them go back to `information_schema`.
- The other packages are unchanged but for their version.

## [0.24.1-alpha] - 2026-12-06

- **Fixed: disposing a pool could fail after the driver's timeout, "The connection pool has been exhausted",** since
  0.23.0-alpha, when a consumer's connection settings limit the driver's pool, as `Max Pool Size` does, and the driver had
  discarded a session the pool used, as one whose command was cancelled. The reset before a return waited for a session
  more than the driver's pool may hold. It now stops once it holds as many as the pool may: it has had every session by then.

## [0.24.0-alpha] - 2026-12-06

- **Compze.DbPool.Service lends a process the databases it keeps connections to first.** A pool's reservation names the
  databases whose idle connections its process keeps, and the service lends a ready one of those with the tables asked
  for before any other. When none is ready but one is being emptied or reset, the reservation waits for it, up to
  a second, before the service lends it another.
- **Older clients and services keep working together.** The service reads a reservation of a client of 0.23.0-alpha and
  earlier, which names no database, as it always did. A service of 0.23.0-alpha and earlier skips what this client's
  reservation names, and lends as it always did: upgrade the clients and the services in either order.
- **Fixed: Compze.DbPool.PostgreSql: a returned database kept its borrower's prepared statements** in the sessions the
  process keeps, since 0.23.0-alpha: Npgsql keeps them through its reset, so a later borrower that prepared the same SQL
  against tables created anew with other columns failed with 0A000, "cached plan must not change result type". The reset
  before a return now unprepares them.
- **Compze.DbPool.PostgreSql: an asynchronous reservation checks the sessions the process kept asynchronously,** rather
  than blocking a thread for a round trip each.

## [0.23.0-alpha] - 2026-12-06

- **Compze.DbPool.PostgreSql and Compze.DbPool.MySql: a process keeps its idle connections to the 64 databases it returned
  last,** as it has kept SQL Server's since 0.21.0-alpha: its next borrower of one reuses them rather than starting new
  sessions, each a process of its own for PostgreSQL on Windows. Before a pool returns a database, the process has the
  server reset each session it keeps, as it has SQL Server's since 0.22.0-alpha.
- **Their servers need their limit of connections raised:** PostgreSQL's default of 100 and MySQL's of 151 leave no room
  for the connections every process of a test run keeps. DbPool's and Compze's CI allow 2,000: see Compze.DbPool.Service's
  README.
- **A borrower's PostgreSQL and MySQL connections prune as their drivers do by default:** Npgsql closes a connection idle
  for 5 minutes, MySqlConnector one idle for 3, down to none. The connection strings the service lends keep one connection
  to each database for good and close the others after 10 seconds, as older clients needed.
- **Settings that would have the driver hand out a pooled session unreset throw:** Npgsql's `No Reset On Close` and
  MySqlConnector's `Connection Reset`, through `WithConnectionSettings`. The reset before a return relies on the driver's.
- **Fixed: the reset before a return reaches every session the pool used** on SQL Server, since 0.22.0-alpha, when the
  server had ended one of them while it sat idle in the driver's pool. SqlClient replaces such a session with a new one
  as it comes to it, and the reset stopped there, leaving the sessions after it with their transactions and locks.
- **Compze.DbPool.PostgreSql: the sessions a process kept are checked as their database is lent to it again:** Npgsql
  hands out a session the server ended as it is, as when another borrower of the database ended every session in it, and
  the next borrower's first statement would fail. About a round trip for each session kept.

## [0.22.1-alpha] - 2026-12-06

- **Compze.DbPool.Service serves clients of 0.21.0-alpha and earlier again.** 0.22.0-alpha refused every pool they opened: its
  request to open a pool required `ReturnsNoSessionHoldingLocks`, which they don't send. Its absence now reads as false, so the
  service looks for sessions holding locks in the databases such a pool returns, as it did before 0.22.0-alpha.

## [0.22.0-alpha] - 2026-12-06

- **Breaking: a pool hands out connections, never a connection string.** `IDbPool.ConnectionStringFor` and
  `ConnectionStringForAsync` are gone. `IDbPool.DatabaseFor(reservationName)` returns the `IReservedDatabase` of the name,
  whose `OpenConnection` and `OpenConnectionAsync` open connections to it; the first one to open reserves the database, as
  the first call for the name did. `IDbPool.MsSql()`, `IDbPool.PgSql()` and `IDbPool.MySql()` return an `IDbPool<TConnection>`
  of their driver's connections, `SqlConnection`, `NpgsqlConnection` and `MySqlConnection`, whose databases open those.
- **Settings of the driver's connection strings go through `WithConnectionSettings`,** an extension of each SQL layer on
  its `IReservedDatabase<TConnection>`, which sets them on the driver's empty connection string builder: as `Pooling = false`
  for connections of their own, `ApplicationName`, or `MaxPoolSize`. The pool applies them to the connection string it was
  lent. Settings that change the server, the database, the login, or whether an open connection tells its password, throw.
- **Disposing a pool closes each connection it opened that is still open, and then throws, naming them,** once it has
  returned its databases.
- **Before a pool returns a SQL Server database, the process has the server reset each session it keeps of it** that a
  connection used since the last reset: closing a pooled connection leaves its session to the driver as it was, with a
  transaction begun in SQL and a lock the session took, until the driver hands it out again. The process opens connections
  from the driver's pool until it has had each such session back, and runs a statement on each, which carries the reset:
  about a round trip each. PostgreSQL and MySQL clear their pools as before, which ends the sessions.
- **Breaking: `closeIdleConnectionsToEachDatabase` is gone** from `IDbPool.MsSql()`, `IDbPool.PgSql()` and `IDbPool.MySql()`:
  the pool opened every connection to its databases, so it closes the idle ones of each driver pool itself.
- **A pool shares a reservation with another process's pool:** `IReservedDatabase.SharedWithAnotherProcess()` returns a
  `SharedReservation`, passed to the other process as its text, whose pool joins it with `DatabaseFor(SharedReservation)`.
  The pool that joined must be disposed first: the sharing pool's disposal throws while one is open.
- **Compze.DbPool.Service: no look for sessions holding locks in a database a pool of this version returns.** That look
  listed every lock of the instance, `sys.dm_tran_locks` on SQL Server, about 26 ms of SQL Server's processor time each
  once the client keeps idle sessions in the database: 82 s in a Compze SQL Server run. The service still looks in a
  database returned by an older client, which handed out connection strings, in one taken back as the connection holding its
  pool open ended, and in one an earlier ownership left.

## [0.21.0-alpha] - 2026-12-06

- **Compze.DbPool.MicrosoftSql: a process keeps its idle connections to the 16 SQL Server databases it returned last,** so
  that its next borrower of one reuses them rather than logging in anew: a password login to SQL Server 2025 costs the
  server about 200 ms of processor time. A pool that returns a database no longer closes the process's connections to it;
  the process closes them once it has returned 16 other databases since. SqlClient also closes a connection that has
  been idle for 4 to 8 minutes. SQL Server's default limit of 32,767 connections leaves room for 16 databases' idle
  connections in every process of a test run.
- **Compze.DbPool.PostgreSql and Compze.DbPool.MySql: unchanged,** a pool that returns a database closes the process's
  idle connections to it first: their servers' default limits of 100 and 151 connections leave no room for kept ones.
- **Compze.DbPool.MicrosoftSql: the connection string a borrower gets never blocks its pool after a failed login**
  (`Pool Blocking Period=Never Block`): SqlClient otherwise fails each opening of the pool, for 5 seconds up to a minute,
  with the error of the login that failed, and the process's next borrower of the database would get it.
- **Breaking: the parameter `beforeReturningEachDatabase` of `IDbPool.MsSql()`, `IDbPool.PgSql()` and `IDbPool.MySql()`
  is `closeIdleConnectionsToEachDatabase`,** and runs when the process lets go of its idle connections to a database the
  pool returned: as the pool returns it on PostgreSQL and MySQL, and once the process has returned 16 other databases
  since on SQL Server. A caller that passes it by position compiles unchanged.
- **Compze.DbPool.Service: resetting a SQL Server database turns read-committed snapshot isolation on only when a borrower
  turned it off,** and then ends the other sessions in the database, whose idle connections would keep the change
  waiting. With it on, as the service creates every database, no step of a reset waits for a borrower's idle connection.

## [0.20.0-alpha] - 2026-12-06

- **Requires newer minor versions of other Compze packages:** Compze.Threading 0.20.0-alpha (was 0.17.0-alpha), and with it
  Compze.Contracts 0.7.3 (was 0.7.2) and Compze.Underscore 0.6.1-beta (was 0.6.0-beta). Compze.Threading is released from
  [mlidbom/Compze.Utilities](https://github.com/mlidbom/Compze.Utilities) now, with Compze.Threading.Interprocess and
  Compze.Threading.Testing, at the family's one version; nothing in its API changed. Every package of the DbPool family
  takes it through Compze.DbPool. Upgrading to this version upgrades each package listed here too, so their changelogs
  apply to this upgrade as well.
- Nothing else changes, in the packages, the protocol or the service.

## [0.19.0-alpha] - 2026-12-05

- **Compze.DbPool.Sqlite ended at 0.18.1-alpha.** For an upgrade, choose Compze.DbPool.MicrosoftSql,
  Compze.DbPool.PostgreSql or Compze.DbPool.MySql. Replace `IDbPool.Sqlite()` or `IDbPool.SqliteMemory()` with
  `IDbPool.MsSql()`, `IDbPool.PgSql()` or `IDbPool.MySql()` and configure a DbPool service for that database server.
- **Compze.DbPool** removes the machine-wide pools and their reservation files. This drops its dependencies on
  Compze.Threading.Interprocess and MemoryPack. The public `IDbPool` reservation and disposal APIs stay the same.
- **Compze.DbPool.MicrosoftSql, Compze.DbPool.PostgreSql and Compze.DbPool.MySql** continue to reserve databases through
  the service. Existing server consumers can upgrade their package references together without changing their code.
- **Compze.DbPool.ServiceClient and Compze.DbPool.Service** take the smaller core package. This release requires no
  change to the wire protocol, service configuration or project setting.

## [0.18.1-alpha] - 2026-12-05

- **Compze.DbPool.Sqlite is discontinued: this is its last version.** Compze no longer supports SQLite: it runs one writer at a time, so it could never be a fully supported persistence layer. Use
  Compze.DbPool.MicrosoftSql, Compze.DbPool.PostgreSql or Compze.DbPool.MySql, with a DbPool service.
- The other packages are unchanged, released at the family's version.

## [0.18.0-alpha] - 2026-12-05

- **Compze.DbPool's SQLite pools name their machine-wide state file and their databases by the format of the interprocess
  object they keep the reservations in, too:** `{layer}_v5_f2.mmf` and `Compze_DbPool_v5_f2_0001`, where the `2` is
  `IInterprocessObject.FileFormatVersion` of the Compze.Threading.Interprocess the pool runs on. Pools that run on
  Compze.Threading.Interprocess versions of different file formats, as in two checkouts of different ages on one machine, share
  neither the reservations nor the databases, where before the later one failed on the earlier one's file. A pool of this
  version shares neither with a pool of 0.17.1-alpha or earlier, whose state file is `{layer}_v5.mmf`.
- **Requires newer minor versions of other Compze packages:** Compze.Threading.Interprocess 0.18.0-alpha (was 0.17.0-alpha),
  Compze.Threading 0.17.0-alpha (was 0.16.3-alpha), exactly, as Compze.Threading.Interprocess requires.
- The other packages are unchanged, released at the family's version.

## [0.17.1-alpha] - 2026-12-05

- **Compze.DbPool.Service's check of a database returned to it on SQL Server takes a moment again, however busy the server.**
  Its search for the sessions still holding locks in the database, while a session was still connected to it, could list
  every lock of the instance once for each of the instance's user sessions: SQL Server kept that plan from when the instance
  held few locks, as when the service starts. Under two test suites on one server, a search took up to 45 seconds and 19
  seconds of processor time. The service refused the returns of databases with tables that waited for it, after the 30
  seconds a pool waits, and the searches kept most of the server's processors busy, slowing every test using it. The
  search now lists the locks once.
- **A return refused because the check of its databases' tables didn't end in time says so,** instead of saying that the
  service never got to it. **Each request the service refuses after it waited its time is a warning in the service's log,**
  naming the request and why.
- The other packages are unchanged, released at the family's version.

## [0.17.0-alpha] - 2026-12-05

- **Compze.DbPool.Service serves version 2 of the protocol alone.** It refuses the clients of 0.15.1-alpha and earlier, which
  speak version 1, saying which version it serves. Every pool is now held open by the connection it was opened over, so the
  service no longer forgets, after a day, an unreturned pool of a version-1 client that had nothing reserved.
- **The service's log each minute no longer tells how many open pools their connections held open:** all of them are.
- The other packages are unchanged, released at the family's version.

## [0.16.0-alpha] - 2026-12-05

- **Compze.DbPool.Service takes back a pool's databases as soon as the process holding the pool ends,** however it ends:
  crashed, killed, or exited without returning the pool. The connection a pool was opened over now holds the pool open, and
  the client keeps it open until the pool is returned. If that connection ends first, the service takes the pool back as a
  return would, and logs a warning naming the pool and its databases. TCP keepalive ends the connection of a client machine
  that vanished, some 20 seconds later. Before, such a pool's databases stayed reserved until their reservations lapsed: one
  experiment's leaked pools held every SQL Server database for 30 minutes.
- **Version 2 of the protocol between the client and the service.** Compze.DbPool.ServiceClient speaks it, and needs
  Compze.DbPool.Service 0.16.0-alpha or later. The service still serves version 1, the clients of 0.15.0-alpha and earlier,
  whose pools no connection holds open.
- **The service's log each minute also tells how many pools were open at most,** how many of them their connections held
  open, and how many it took back as their connections ended.
- The other packages are unchanged, released at the family's version.

## [0.15.1-alpha] - 2026-12-05

- **Compze.DbPool.Service ends only the user sessions still holding locks in a returned database, and only one that still holds
  a lock there as it ends it.** 0.15.0-alpha's ending of those sessions had two bugs, both seen in a Compze CI run:
  - It took SQL Server's own sessions too, which its background work runs on. Their `KILL` fails, and that failure failed the
    check of the returned databases, which retired them. Now it takes user sessions alone, on each server.
  - It ended a session by an id it had selected a moment before, and SQL Server gives a new session the id of one that ended at
    once. A test's session, connected to the test's own database, was ended as the service checked another database: most
    likely that way. Now one statement checks that the session holds a lock in the returned database and ends it, on SQL Server
    and on PostgreSQL. MySQL never gives two sessions one id.
- **A failure to end the sessions no longer retires the database.** It is logged, and the database's check or reset goes on.
- **`C-Update-InstalledDbPoolService` puts back an earlier version** too, as `dotnet tool update` does only with
  `--allow-downgrade`.
- The other packages are unchanged, released at the family's version.

## [0.15.0-alpha] - 2026-12-05

- **Compze.DbPool.Service lends a database again that came back while a session still held a lock in it.** It ends just those
  sessions, which a borrower's leaked connection may leave: one in a transaction left open, or one holding a lock it took,
  such as an advisory, application or named lock. It logs a warning naming the reservation that returned the database and the
  sessions it ended. Before, the database's reset waited for the lock, and the database wasn't lent again until its holder
  released it, or until the reset gave up and the database was retired. A connection idle in a client's pool holds no lock,
  and is left alone.
- **Compze.DbPool.Service logs, each minute it lent or took back databases, what it did with them:** how many it lent ready
  with the tables their pools declared, ready empty, or prepared first, set up on an empty database, created or reset from
  other tables, with how many distinct schemas; and how many came back and were emptied keeping their tables, refused for
  changed tables, or reset, and how many reservations ended before their return.
- The other packages are unchanged, released at the family's version.

## [0.14.0-alpha] - 2026-12-05

- **The family's first release from its own repository, [mlidbom/Compze.DbPool](https://github.com/mlidbom/Compze.DbPool),**
  which has its history. Nothing a consumer uses changed since Compze.DbPool 0.13.0-alpha, Compze.DbPool.MicrosoftSql
  0.8.2-alpha, Compze.DbPool.MySql 0.9.2-alpha, Compze.DbPool.PostgreSql 0.8.2-alpha, Compze.DbPool.Sqlite 0.7.1-alpha,
  Compze.DbPool.ServiceClient 0.7.2-alpha and Compze.DbPool.Service 0.5.2-alpha.
- **One version for all seven packages from now on,** released together. Each depends on the others of the family at
  exactly that version, as before: they use each other's internals.
- **The packages' project and repository links** point at the new repository.
