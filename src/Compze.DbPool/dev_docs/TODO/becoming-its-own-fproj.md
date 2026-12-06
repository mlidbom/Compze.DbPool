# DbPool becomes its own fproj: the plan

Magnus's go, 2026-12-05, on topic `19b92c97e9604146a4c12d503fa6bdc6`; the decisions are on topic
`5b3e4b0e1b0141da9a334a585cad5dc8`, and the evidence is in `dev_docs/dbpool-coupling-inventory.md` at the repository
root. Built by `dbpool-service`, on its branch of that name, one release per step, each through `compze-owner-rep`.

**Where it ends:** the repository `mlidbom/Compze.DbPool`, checked out at `C:\Dev\Compze.DbPool`, with the seven
`Compze.DbPool*` packages under their names of today. Its shipped code uses Compze.Threading alone, by its public API,
from nuget, with a version floor: since 0.19.0-alpha, which removed the machine-wide pools, no longer
Compze.Threading.Interprocess nor MemoryPack. Its specifications also take Compze.Must, Compze.xUnitBDD and
Compze.xUnitMatrix from nuget. Compze takes DbPool and its service from
nuget, through one new package per database, which hold what is Compze.Sql's.

## Where it stands

- **Steps 1 to 3 released together, 2026-12-05** (Create Releases 47490903259): Compze.DbPool 0.12.0, the providers,
  Compze.DbPool.ServiceClient 0.7.0, Compze.DbPool.Service 0.5.0, and Compze.Sql.Testing with its four database packages
  at 0.1.0, all `-alpha`. Both machines' services run 0.5.0, their `RegistryServerPort` renamed `Port`.
- **A patch released, 2026-12-05** (Create Releases 47499206413): a connection per request left a TIME_WAIT each,
  which used up a machine's ports for a service on that machine at some 130 requests a second. The client aborts each
  connection once it has read the answer (ServiceClient 0.7.1), and the service waits for that (Service 0.5.1), which
  also goes on accepting past a connection its client reset in the listening queue. Both machines' services run 0.5.1.
- **The interprocess file identity released, 2026-12-05** (Create Releases 47505209865), with DbPool adapted to it:
  Compze.DbPool 0.13.0, its SQL layers, ServiceClient 0.7.2 and Service 0.5.2, on Compze.Threading.Interprocess 0.17.0.
  Both machines' services run 0.5.2.
- **Step 4 released, 2026-12-05** (Create Releases 47507565181, main ad9b00434): Compze takes DbPool and its service from
  nuget, with Compze.xUnitMatrix 0.12.4-beta, whose current SystemCE minimum ended the harness's NU1608 warning.
- **Step 5 released, 2026-12-05:** this repository, `mlidbom/Compze.DbPool`, holds DbPool's history and builds on its own
  (as built, under the step). The family at 0.14.0-alpha was its first release, and Compze switched to it.
- **Step 6 released, 2026-12-05:** 0.15.0-alpha, rolled back the same day for two bugs, and 0.15.1-alpha with their fix
  (under the step). Both machines' services, and Compze's pin of the service tool, run 0.15.1-alpha.
- **Step 7 released, 2026-12-05:** 0.16.0-alpha (as built, under the step). Compze and the tooling took its client the same
  day, and both machines' services run it.
- **Version 1 of the protocol removed:** 0.17.0-alpha, once Compze and the tooling ran the client of 0.16.0-alpha. It also
  carries the specifications' drop of the pools that killed runs of theirs left.

## The steps

Each step leaves both builds green and ships on its own. The first four happened in Compze's repository; the fifth
moved the files here.

### 1. Compze.Sql's test-database integration moves to Compze's side (1–2 days)

- **The schema fallback goes.** Both DbPool services run 0.4.0, which sets schemas up, so `DbPoolServiceLender.SetUpHere`
  and the set-up each server provider passes for it go, and with them the providers' use of Compze.Sql's schema
  managers.
- **DbPool can be built without a container:** one public factory per database, taking the reservation length. The
  pool's type becomes an interface, as Compze's rules prefer, since nothing outside DbPool creates or derives from it.
- **New, in Compze: one package per database** holding `MsSqlTestDatabases()`, `MySqlTestDatabases()`,
  `PgSqlTestDatabases()`, `SqliteTestDatabases()` and `SqliteMemoryTestDatabases()`: the pool's registration in
  Compze's dependency injection, one pool per root shared by its clones, and the clearing of the driver pools Compze
  derives for operations that commit on their own (`PoolsOfTheirOwn`), before the pool gives its databases back, through
  a callback the server factories take, which runs before each database goes back.
  - **Names, approved by Magnus on 2026-12-05:** `Compze.Sql.MicrosoftSql.Testing`, `Compze.Sql.MySql.Testing`,
    `Compze.Sql.PostgreSql.Testing` and `Compze.Sql.Sqlite.Testing`, and `Compze.Sql.Testing`, which holds
    `TestDatabaseSchemas` and the registration the four share. The extension methods keep their names.
- **Gone from DbPool:** Compze.Sql.Common, Compze.Sql.<database> and Compze.DependencyInjection, and the friend grants
  from Compze.Sql to DbPool.
- **Released:** the DbPool libraries, and the five new packages at `0.1.0-alpha`.

### 2. DbPool drops SystemCE, Logging, Contracts and Underscore (1–2 days)

- **The conveniences are copied** as plain BCL code. The type-name formatter that builds the key of the machine-wide
  state keeps it byte for byte, so an old and a new DbPool on one machine go on sharing their SQLite reservations.
- **`caf()` is copied into DbPool,** with specifications of its own: a completed await continues where it is; an
  incomplete one whose task completes on a dedicated thread resumes on the thread pool. Each copy names the other.
- **A pool never disposed is reported on standard error;** with the AppContext switch
  `Compze.DbPool.FailFastOnAPoolNeverDisposed`, which DbPool's test sprojs turn on, its finalizer ends the process instead,
  saying where the pool was created. An assembly fixture, `FinalizersRunAtTheEndOfTheTestRun`, has the finalizers run
  before a test run ends. Compze's test harness no longer reads DbPool's leaks. As built by `dbpool-drops-systemce`.
- **Logging goes, simply:** the information and debug lines go; the three warnings (a SQLite reset redone, a lost
  connection to the service, a pool never disposed) go to standard error. `DbPool.SetLogLevel` goes.
- **Contracts' assertions become the BCL's checks,** since the decisions name only the two Threading packages.
- **Released:** the DbPool libraries and the service.

### 3. DbPool's client and service speak a protocol of their own (3–5 days)

- **The protocol:** TCP, one request and one reply per connection, JSON through the BCL's System.Text.Json, a version
  in every request. Three operations: open a pool, reserve a database (with its schema, or none), return a pool. The
  client names the pool it opens, so a retry after a lost reply opens nothing twice; reserving and returning already
  bear a retry.
- **Kept, each with a specification:** the first synchronous reservation with every thread-pool thread held (the
  synchronous path uses blocking sockets, no thread-pool work at all); the retry after a lost reply; 5 seconds to find
  a service the first time, 30 to find one again; a full pool, an unreachable service and a refusal told apart.
- **One switch, at port 7531 as now** (Magnus, 2026-12-05: no stage serving both protocols). The client and the
  service switch in one release, and I update both machines' services as it ships. A branch not yet merged with main
  past it fails its PostgreSQL, MySQL and SQL Server tests against the machines' services until it does; SQLite and CI,
  which starts the service from the branch's own source, are unaffected. `compze-owner-rep` tells the aigents.
- **Gone from the client and the service:** Tessaging, Hosting, Serialization.SystemTextJson, the dependency injection
  packages and TypeIdentifiers. The service keeps Microsoft's hosting, for running as a Windows service, and the
  database drivers.
- **Measured again:** lending times, from this machine against threadripper's service, against today's.
- **Not HTTP on Kestrel** (spike of 2026-12-05, topic `f4a4880bf26e42c5a2c3f4f07d7128db`): `HttpClient.Send` never completes a
  request that needs a new connection while every thread-pool thread is held. SocketsHttpHandler opens connections as
  thread-pool work, a `ConnectCallback` included, and reusing a pooled connection that its scavenger has checked waits on the
  pool too. Its timeouts don't fire under starvation either; a socket's own receive timeout does.
- **As built** (branch `dbpool-own-protocol`): each message is its length in 4 bytes, big-endian, then that much JSON
  (`DbPoolServiceWire`). The client connects to the first of the machine's addresses that answers, on threads of its own, and
  reads and writes blocking sockets whose receive and send timeouts, 45 seconds, end a wait for a service that stops
  answering. The service listens dual-stack (IPv6Any with `DualMode`) unless `ListenOn` is a loopback address. The
  configuration file's `RegistryServerPort` is `Port`: the machines' installed services need the rename as they are updated.
- **Measured** on threadripper, alone, with `test/Compze.Tests.DbPoolLendingTimes/measure-against-a-service-of-its-own.ps1`:
  a service of the pool `lending_times` beside the installed one, on threadripper's servers, the measurement on the same
  machine, each run after one that left the pool's databases there. Medians in ms, Tessaging → own protocol: a new pool's
  first reservation (an open and a reservation); a pool's later reservation; one of 16 pools reserving at once; returning 3
  databases; reservations a second with 16 pools; the process's first reservation, once.

  | | new pool's first | later | 16 at once | returning 3 | a second | process's first |
  |---|---|---|---|---|---|---|
  | PostgreSQL | 2.5 → 3.9 | 1.6 → 2.7 | 1.1 → 2.4 | 1.6 → 3.3 | 60.4 → 63.0 | 338 → 183 |
  | MySQL | 1.4 → 2.9 | 1.1 → 1.8 | 0.9 → 2.2 | 2.4 → 3.4 | 85.9 → 85.5 | 170 → 116 |
  | SQL Server | 1.5 → 5.1 | 0.8 → 2.2 | 0.9 → 2.6 | 1.7 → 3.2 | 46.5 → 47.4 | 149 → 106 |

  Each exchange costs about 1 to 2 ms more than over Tessaging's lasting connection: a connection of its own, made on a
  thread of its own. Throughput, which the writes to the databases bound, is unchanged, and the process's first reservation
  is faster, with no registry to search. The machine's own loopback: across the network each exchange adds a TCP handshake,
  which this didn't measure.

### 4. Compze takes DbPool and its service from nuget (2–3 days)

- **DbPool's specifications get a harness of their own,** out of the unpublished Compze.Tests.Infrastructure: each
  database in turn, child processes, and the fixture that holds every thread-pool thread, copied.
- **Compze stops building DbPool:** its sprojs leave `Compze.AllProjects.slnx` and Compze.Tests.CodePolicies, so FlexRef
  restores them as packages; CI installs the service tool from nuget, at the version a tool manifest names, instead of
  building it; the root `nuget.config` gets the shared feed, with `Compze.*` on both feeds, as
  `dev_docs/consumer-nuget-sources.md` says.
- **DbPool's own CI workflow,** which runs its specifications on SQLite and the three servers, runs here only when
  DbPool's files change. The same file moves with them in step 5.
- **As built** (branch `dbpool-service`):
  - **The harness,** `test/Compze.DbPool.Tests.Infrastructure`: `[PCT]` is a one-dimensional Compze.xUnitMatrix matrix of
    `SqlLayer`, run on the layers `TestUsingSqlLayers` lists, which the build makes from its example (SQLite alone) and copies
    into each specification's output. `DbPoolTestBase` creates its pools as a consumer does, with `IDbPool.PgSql()` and the
    like. DbPool's performance tests, which never ran, are deleted. The specifications take Compze.Must, Compze.xUnitBDD,
    Compze.xUnitMatrix and Compze.Threading.Testing.
  - **Compze:** DbPool's sprojs, the harness and `Compze.Tests.DbPoolLendingTimes` are in `Compze.DbPool.slnx` alone.
    Compze.Tests.CodePolicies loads none of them, and its checks that only DbPool met went; it scans the assemblies of the
    solution's projects alone, as Compze's tests load DbPool's from its packages. The root `nuget.config` maps `Compze.*` to
    `nupkgs`, the shared feed and nuget.org: Compze.Threading.Interprocess, which few of Compze's test sprojs reach as a
    project, restores as a package for DbPool's.
  - **CI** runs the service as the tool at the version `.config/dotnet-tools.json` pins, from the tool's package
    (`.github/scripts/start-dbpool-service.sh`): `dotnet tool run` would run it in a child process the stop script can't reach.
  - **DbPool's CI,** `.github/workflows/dbpool-ci.yml`: a job per SQL layer on Linux, each server in a service container with a
    DbPool service built from the commit, and the SQLite layers on Windows.
- **Until the move, Compze releases no DbPool:** its release tooling packs what `Compze.AllProjects.slnx` holds. A DbPool fix
  then waits for step 5.
- **What it costs Compze from then on:** its tests run DbPool's packages against its own Compze.Threading and
  Compze.Threading.Interprocess. A breaking change to either API breaks DbPool there until DbPool releases against it, which it
  can do only once Compze has released the change. So such a change keeps the old API through one release: Compze adds the new
  one, DbPool moves to it, Compze removes the old.

### 5. The move (1 day)

- **As built,** 2026-12-05:
  - **The history:** `extract_the_repository.py`, run by `dbpool-service` on Compze's released step 4, cloned it and kept,
    through git filter-repo, DbPool's sprojs, solution, CI workflow, development commands and documents, with the history of
    every path they had before a rename: 1375 commits back to 2011, and DbPool's 146 release tags.
  - **Its own build:** no FlexRef. The sprojs reference each other as projects, and Compze's packages at the versions they
    build against, as minimums. One `Version` for the family in `Directory.Build.props`; each package depends on the others at
    exactly that version, through a target in `Directory.Build.targets` that `check_the_release.py` backs up.
  - **CI:** `ci.yml` runs `build-and-test.yml`, the former `dbpool-ci.yml`, on pushes to main and pull requests.
  - **Releases:** `publish.yml` on a pushed tag `v<version>`, after `compze-owner-rep`'s go on the commit: the specifications,
    then the shared feed through `mlidbom/nuget-feed`'s reusable workflows and the deploy key `NUGET_FEED_DEPLOY_KEY`,
    nuget.org through the Trusted Publishing policy "Compze.DbPool", and a GitHub release with the version's section of the
    root `CHANGELOG.md`.
  - **DevScripts:** `DevScripts/Compze.DbPool.psm1` loads the four commands. `C-Watch-DbPool` reads v5 states again, under
    Compze.Threading.Interprocess 0.17's mutex over the state's `.signal` file.
  - **Claude config:** the shared catalog as Compze attaches it, and `.claude/rules/02-dbpool` for what is DbPool's own.
  - **Trimmed after the first release,** from `compze-owner-rep` (Magnus: no waiting, trim waste): `publish.yml` checks that a
    CI run of the tagged commit passed, which the go already required, instead of running every specification again;
    and the GitHub release follows the shared feed, not nuget.org.
  - **Compze:** deletes what moved, and references DbPool's packages at the family's version, in place of flex references,
    which FlexRef's sync would have left pointing at the deleted projects.

### 6. First after the move: a returned database's lock-holding sessions

From `compze-owner-rep`, Magnus on topic `54e2094d5a4e4b208d4352eb8eeab117`, the cause on topic
`9d84d6fcd4f0430eb9a7aaf080131406`.

- **The service:** when a database comes back, it ends only the sessions that still hold a lock in it (PostgreSQL's
  `pg_locks`; SQL Server's `sys.dm_tran_locks`, without the shared lock every connection holds on its database;
  MySQL's user-level locks in `performance_schema.metadata_locks`), reports it loudly, naming the reservation that gave
  the database back, then empties it and lends it again. Idle pooled connections hold no locks, so none is touched.
- **Compze, beside it:** the memory image store's message for a missing holder row names the second cause, a holder
  row dropped with the tables. After the move these are two releases, one per repository.
- **As built,** 0.15.0-alpha: before the service checks or resets a database that came back, it ends each session
  holding a lock in it, and logs a warning naming the reservation that returned it. On MySQL, a named lock counts as the
  database's when its session's current database is that one: such lock names are the server's. The specification
  `A_database_returned_while_leaked_connections_use_it` replaces the one of a reset that waited for a lock.
- **Beside it, for gate-performance:** each minute it lent or took back databases, the service logs how, with the distinct
  schemas lent: a test suite's rate of databases lent again with their tables.
- **0.15.0-alpha had two bugs, rolled back the same day and fixed in 0.15.1-alpha** (Compze CI run 47523048602, found by
  `cut-release-drag`). Both machines' services and Compze's pin went back to 0.14.0-alpha for the half hour between.
  - It took SQL Server's own sessions, whose `KILL` fails with error 6107, and that failure failed the check, which retired
    the databases. Now it takes user sessions only, on each server.
  - It ended a session by the id it had selected a moment before, and SQL Server gives a new session an ended one's id at
    once: a test's session, connected to the test's own database, was most likely ended that way. Now the service checks that
    the session holds a lock in the returned database, and ends it, in one statement on SQL Server and on PostgreSQL. MySQL
    never gives two sessions one id.
  - A failure to end the sessions is logged, and the database's check or reset goes on.
  - Specified by `Ending_a_session_by_its_id_in_a_returned_database`. That the selection skips a server's own session
    holding a lock in the database is not: no test can have SQL Server's background work hold one.

### 7. After the move: a pool's databases come back when its process ends

From `compze-owner-rep`, 2026-12-05, topic `951a56cef2db409ba5066e20f77b16b2`: a process that ends keeps its databases
reserved until the reservations lapse. An experiment's ~95 leaked pools blocked every SQL Server database for 30 minutes.

- **The wish:** tie a pool to the process that opened it, and have the service take its databases back when that process
  ends.
- **The design:** a pool holds the connection its `OpenPool` request came over for as long as it is open, and the service
  takes the pool back when that connection ends before the pool was returned. However its process ends, crashed, killed or
  exited, the operating system ends the connection.
  - **Taken back as a `ReturnPool` would take it:** each database checked, emptied or reset, with step 6's ending of the
    sessions still holding locks, then lent again. The service logs a warning naming the pool and its databases.
  - **The client:** the `OpenPool` exchange keeps its connection instead of aborting it. The pool's lender holds it, and
    aborts it once `ReturnPool` is answered, or as it is disposed. Holding it takes no thread: the operating system keeps
    the connection, and the thread pool plays no part.
  - **The service:** once it has answered `OpenPool`, it waits for that connection to end, with no time limit. TCP
    keepalive, about 20 seconds, ends the connection of a machine that vanished. Each pool remembers the connection that
    holds it. An `OpenPool` sent again after a lost answer comes over a new connection, and moves the pool to it, so the
    old connection's end takes nothing back.
  - **Protocol version 2.** For a while the service also serves version 1, whose pools no connection holds: Compze's main
    and its branches take DbPool's client from nuget at 0.14.0-alpha, and would otherwise fail against the machines'
    updated services until they move. A `todo:` marked it for removal once they had moved, which 0.17.0-alpha did.
  - **Not a per-process presence connection with a grace period,** which I first meant: one connection per process,
    identified by a GUID that `OpenPool` carried, which the process would reconnect within a grace period. A connection
    breaks only when its process or machine ends, or when the service restarts, and a restarted service has forgotten
    every pool anyway. So a reconnect would save nothing. A connection per pool needs no new request, no registry of
    processes, no grace period and no reconnect. It costs one open socket per open pool.
  - **Not the lease heartbeat reverted in July 2026** for exhausting NCrunch's pools: the client sends nothing on the
    held connection. Keepalive is the operating system's.
  - **Specified by:** a pool in a child process reserves the service's only database and is killed. This process's next
    reservation is given that database within seconds, long before the reservation would have lapsed. The specifications
    of lost answers cover an `OpenPool` sent again.
  - **Released as** the family's 0.16.0-alpha. Then both machines' services are updated, and Compze raises its DbPool
    packages and its pin of the service tool.
- **As built,** 0.16.0-alpha, on 0.15.1-alpha. `compze-owner-rep`'s go of the design asked for four things, each settled:
  - **No thread per held connection.** The listener hands each request the `ConnectionOfARequest` it came over. An
    `OpenPool` of version 2 has the instance hold it open (`Pool.HoldOpenBy`), and the listener then waits for its end with
    a pending read. The end, unless the service is stopping, has the instance take the pool back
    (`TheConnectionHoldingAPoolOpenEnded`), if that connection still holds it.
  - **Keepalive set explicitly** on the service's side of each held socket: 10 seconds idle, then a probe every 2 seconds,
    and the connection ends after 5 unanswered. Windows' default waits two hours before the first probe.
  - **A pool moved to a new connection by a resent `OpenPool`:** the old connection's end takes nothing back. The proxy of
    `A_pool_whose_answers_from_the_service_are_lost` keeps the connection of a lost answer open until the pool has been
    opened again and has reserved, then ends it; another pool is still refused the only database, which the pool holds.
  - **The peak, measured** on threadripper, alone: Compze's full suite on the 10 combinations, against a service of this
    build beside the installed one, of a pool of its own. In two runs with the new client, at most 12 pools were open at
    once on SQL Server, 10 on PostgreSQL and 8 on MySQL, each held by its connection; none was taken back. With the client
    of 0.14.0-alpha, which no connection holds, at most 14, 10 and 7. The suite took 15 min 43 s with the new client as the
    service created its databases, then 15 min 50 s with the old client and 15 min 39 s with the new one: unchanged.
  - `A_pool_whose_process_ends_without_returning_it`: a pool in a child process reserves the service's only database,
    creates a table, and the process is killed. The next pool is given the database, emptied, within seconds. With the
    take-back left out, each of its six cases fails.
  - The minute's tally logs the most pools open at once, how many their connections held open (until 0.17.0-alpha, since
    which all are), and how many were taken back. The CI jobs' durations are unchanged.

### Owed beside the steps

- **Done, 2026-12-05 07:22Z: the 39 GB of the `compze_dbpool_v4_*` databases** on this machine's PostgreSQL, leftovers of
  the in-process pools from before the service, which nothing used any more: dropped, all 100.

## What changes for whom

- **Compze's tests,** DbPool's only consumer: the new adapter packages and their namespaces in place of
  `Compze.DbPool.<database>`; no `SetLogLevel`. The tooling, which runs a service of its own, takes the new client and service together.
- **No shipped Compze package depends on DbPool,** before or after.
- **The machines:** both services updated at step 3, as it ships, and after, by the standing approval of 2026-12-04.
- **Releases from then on:** a Tessaging or Compze.Sql release needs no DbPool release. A Threading fix that DbPool
  needs ships from Compze first.

## Things decided on the way

- **A callback for Compze's own driver pools,** not a wrapper in the adapter: Compze connects through connection strings
  it derives from the lent one, and keeps pools on them, which must be cleared before each database goes back however a
  container orders its disposal. The plan first said the adapter would clear them as it disposed the pool.
- **The starvation fixture is copied** into DbPool's harness. Whether Compze.Threading.Testing should offer it is a
  question I'll put on a topic of its own if the copy shows it belongs there.
