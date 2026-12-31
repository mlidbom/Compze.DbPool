# Compze.DbPool.Service

The DbPool service: one process on a trusted network that owns a PostgreSQL, a MySQL and a SQL Server instance, and lends
their empty databases to the tests of every machine there, through [Compze.DbPool](https://www.nuget.org/packages/Compze.DbPool)'s
providers. It may own a second MySQL instance, for the pools that ask for commits that wait for the disk otherwise than the
first's do (below).

- **One service per instance:** the service holds a lock on each instance, on a connection of its own, so a second service
  refuses to start, on whatever address it reaches the instance, and names the machine and process of the one that owns it.
  A service killed a moment ago holds its lock until its server notices, so a service that starts waits up to 10 seconds
  for the lock before it refuses.
- **A server that is away keeps nobody waiting for the others:** a service that starts lends the databases of the servers it
  owns, without one that refuses it or hasn't let it in within 5 seconds, and goes on trying to own that one. A pool that
  asks for a database there waits for it as for any database, and is then refused with the reason, which `status` shows
  too. A service that had to start without a server whose lock another service holds logs that, and goes on trying.
- **Reservations in memory:** a restarted service knows nothing of the reservations made before. It empties each database
  of its pool that it finds and lends it again, even one a test still holds: restart it when no tests run.
- **Ready databases:** a returned database is emptied in the background, so the next test is lent one already empty.
  When keeping a declared schema on PostgreSQL, the service truncates tables it finds larger than 1 MiB, including
  indexes and TOAST, together with tables referencing them. It deletes rows from the other tables. This keeps a
  test that inserts many rows from leaving large files for later tests to scan. The size check uses index estimates,
  so it can miss growth confined to indexes until PostgreSQL refreshes them.
- **A process's own databases first:** a reservation names the databases whose idle connections its process keeps, and
  the service lends a ready one of those first, waiting up to a second for one being emptied, so that the process
  reuses its connections rather than starting new sessions.
- **Reservations end:** a database whose reservation ends before its pool returns it is never lent again, and is dropped
  once nothing is connected to it.

## Running it

```powershell
dotnet tool install --global Compze.DbPool.Service --prerelease --add-source https://nuget.compze.net/index.json
compze-dbpool-service run
```

New versions of the service are only on the feed `https://nuget.compze.net/index.json`. nuget.org has old ones, up to
0.30.0-alpha. Where a `nuget.config` maps packages to sources, add the feed there instead of with `--add-source`.

The service runs on the ASP.NET Core runtime, which serves its web pages. The .NET SDK includes it; a machine with only the
.NET runtime needs the ASP.NET Core runtime of the same version too.

The first run writes a configuration file to fill in, `%ProgramData%\Compze.DbPool.Service\configuration.json`: the address
of the machine the tests connect to, the port the service listens at, and the master connection string of each SQL instance.
A change takes a restart. `run --configuration <file>` reads another file. A property the file doesn't know is refused,
rather than ignored: `PoolName`, which version 0.1.0 read, and `RegistryServerPort`, which versions before 0.5.0 read for
the port, too. Unless `ListenOn` is a loopback address, the service listens on every address of the machine, IPv6 and IPv4.

Two more properties are optional. `MaximumNumberOfDatabases` is how many databases of its pool the service may have on each
instance: 100 unless set. Each database the service creates stays, to be lent again, so a higher limit takes more of the
servers' disk for good. `HowLongAPoolWaits` is how long a reservation waits for a ready database before the service
refuses it: `"00:00:30"` unless set, and at most 35 seconds.

`WebPagePort` is the port of the service's web pages (below). The service serves none unless it is set; the file the
first run writes sets 7532. Like the port the service lends at, it listens on `ListenOn` alone when that is a loopback
address, and on every address of the machine otherwise.

**As a Windows service that starts with Windows:** `compze-dbpool-service install-windows-service [--configuration <file>]`,
in an elevated prompt, with the configuration filled in. It registers the service, which reads that file each time it
starts, and starts it; its log goes to `service.log` beside the configuration file. `uninstall-windows-service` stops it and
removes the registration.

**As a scheduled task that starts when you log on:** `compze-dbpool-service install-logon-task [--configuration <file>]`,
in a prompt that needn't be elevated, with the configuration filled in. It registers a scheduled task named
`Compze.DbPool.Service` that starts the service when you log on, as you, so a master connection string may use your Windows
login (`Integrated Security=True`), and starts it. The service runs with no window, reading that file each time it starts,
and its log goes to `service.log` beside the configuration file. Ending the task stops the service:
`Stop-ScheduledTask Compze.DbPool.Service`, and `Start-ScheduledTask Compze.DbPool.Service` starts it again.
`uninstall-logon-task` ends the task and removes it.

The task runs the service in a console host with no window of its own, `conhost.exe --headless`: a console program that a
scheduled task runs directly gets a window, which a hidden window style only minimizes where Windows Terminal is the default
terminal. Ending the task ends that console host, and the service, finding its console gone, stops.

The task runs the service at normal priority for the processor, memory and the disk, as a process started from a console:
Task Scheduler's default runs a task's process lower for each, which starves the service on a busy machine until it answers
nothing for minutes. A task registered by a version before 0.32.0-alpha has that default: raise it, as
`$task = Get-ScheduledTask Compze.DbPool.Service; $task.Settings.Priority = 4; Set-ScheduledTask -InputObject $task` does,
and restart the task.

`MySql` may name several MySQL instances, as a list of connection strings, `"MySql": ["Server=localhost;…", "Server=localhost;Port=3307;…"]`:
see the commit durability a pool asks for, below. PostgreSQL and SQL Server take one each.

Each master connection string's login must be allowed to create and drop databases. The tests connect with it too, so its
host must be a name they can reach.

**On SQL Server, the tests on the service's own machine can log in as themselves:** with
`"MicrosoftSqlWindowsAuthenticationOnThisMachine": true`, a pool whose process runs on Windows on the service's machine
connects with Windows authentication, as the process's Windows account, and a pool on another machine with the master
connection string's login, as before. It is off unless set. SQL Server 2025 checks a password with PBKDF2 at each login: on
one machine a password login cost the server 144 ms of processor time, a Windows login 2.4 ms, and logins were two-thirds
of its processor time in a run of Compze's suite.

- **For a SQL Server on the service's machine,** where each account the tests there run as has a login with rights in the
  pool's databases, such as a sysadmin's. A login the server refuses fails the connection, naming the account, the server
  and the setting: it never falls back to the password.
- **How the service knows a pool's process runs there:** the connection that opened the pool came from the machine, and
  the pool's client, of 0.28.0-alpha or later, says its process runs on Windows on a machine of the service's name. Other
  machines keep the password login: Windows authentication between two machines with no domain fails.
- **The service's own connections** keep the master connection string's login: they are few, and their driver keeps them.

**On SQL Server, the service can create its databases' files in a folder of your choosing:** with
`"MicrosoftSqlDatabaseFolder": "D:\\SqlData"`, a folder on the SQL Server's machine, which must exist and which the server
may write in, each database the service creates has its data file and its log there. Unless set, they go to the instance's
default folder. SQL Server LocalDB's default is the profile folder of the Windows account that runs it, on the system drive,
whatever its default folder is set to: on a GitHub Windows runner, that is C:, the operating-system disk, whose writes took 4
to 23 ms on average in Compze's CI against under 1 ms on its D:, and eight databases created at once there took up to 21
seconds as the tests started. A database the service created before keeps its files where they are.

**On SQL Server, the service creates one database at a time:** CREATE DATABASE copies the model database under a lock on it,
and one that can't take that lock in time fails, with error 1807. On a GitHub Windows runner's LocalDB, whose model is on the
slow system drive, one creation took 38 seconds, and one begun beside it failed so after 27 (2026-12-10). A creation waits in
the service for the one before it instead.

**For a SQL Server on the service's own Windows machine with TCP off, as SQL Server Developer and Express install it, use
`lpc:localhost` and a longer `Connect Timeout`:** `"MicrosoftSql": "Data Source=lpc:localhost;Connect Timeout=60;…"`. The
service lends the tests both with the rest of the connection string.

- **Why:** otherwise connections fail while the machine's processors are full. Each connection over shared memory begins on a
  pipe of which SQL Server keeps one free instance. With `localhost`, SqlClient waits for it for at most 5 seconds, whatever
  the timeout, and then tries TCP, which is off. With `lpc:localhost` it keeps to shared memory and tries until the timeout.
  With 200 threads logging in at once and 130 more filling the processors of one machine, 2 of 1,436 logins still failed
  with the default timeout, 15 seconds, and none of 1,612 with 60 seconds: the longest took 22.4 (2026-12-26).
- **What it costs:** while no SQL Server answers, as when it is stopped, each attempt to connect takes the whole timeout to
  fail. A test that opens a connection then learns of it only after a minute. The service goes on lending the other
  servers' databases meanwhile.
- **When not to:** `lpc:` reaches only a SQL Server that runs on that Windows machine itself, with shared memory on. It
  doesn't reach one in a container, in WSL or on another machine, and no pool that runs in one of those can connect with it.
  Nor does it reach SQL Server LocalDB, which is connected to over a named pipe: leave its `(localdb)\…` as it is.

**A PostgreSQL server on Windows wants `lc_messages = 'C'`:** otherwise each new connection's backend walks every Windows
locale to resolve the locale's name, which took about a third of PostgreSQL's processor time in Compze's specifications. It
changes only the language of the server's messages, and needs no restart:

```sql
ALTER SYSTEM SET lc_messages = 'C';
SELECT pg_reload_conf();
```

**PostgreSQL and MySQL want their limit of connections raised:** each process of a test run keeps its idle connections to
the 64 databases it returned last, which the defaults, 100 connections and 151, leave no room for. DbPool's and Compze's CI
allow 2,000, which Compze's suite, eight test processes at once, keeps a sixth of. PostgreSQL takes it at its next restart,
MySQL at once:

```sql
ALTER SYSTEM SET max_connections = 2000;   -- PostgreSQL, then restart it
SET PERSIST max_connections = 2000;        -- MySQL
```

**Keep each server's commits waiting for the disk, as it is installed:** a server may hold more than test databases, and
the service sets how the databases it lends commit, as each pool asks (below), on PostgreSQL per session and on SQL Server
per database. Only MySQL sets it for the whole server: a second MySQL server, set up for speed, lends the pools that ask
for commits that don't wait.

**A pool may ask how its commits wait for the disk,** `IDbPool.NewMsSql(durability: CommitDurability.Full)`, or `Delayed`, as a
performance test that measures what production would see does; one that asks for neither gets `Fastest`, the default:
`Delayed` wherever a pool may choose. The service reads how each server commits as it takes the server's lock, and each
second after, and lends each pool from an instance that commits as it asks, or refuses it, naming the service and the server
it lacks: never the other durability. While it hasn't owned each of an engine's servers since it started, it doesn't know
how all of them commit: a pool that none of the others can serve waits for them, as it would for a database.

- **SQL Server:** the service sets each database it lends the pool, its `DELAYED_DURABILITY`, `DISABLED` or `FORCED`, as it
  sets it up, and sets it back as the database comes back. A database it creates or resets is `FORCED`, as `Fastest` asks,
  so lending it to most pools sets nothing. Setting it waits for no other session in the database. A database a test set
  itself is set back too.
- **PostgreSQL:** the service lends the pool a connection string whose `Options` start each session with
  `synchronous_commit` on or off. `ALTER DATABASE … SET` would reach only the sessions started after it, and a process keeps
  pooled sessions to the databases it is lent again. A returned database loses whatever settings a test gave it with
  `ALTER DATABASE … SET`. A server with `fsync` off never waits for the disk: it refuses `Full`.
- **MySQL:** a server sets it for every database on it, and refuses either setting for a session, so the service owns a
  second MySQL server, set up the other way, and lends each pool from one that commits as it asks. The first whose commits
  don't wait lends the pools that ask for `Fastest`, and the first configured when none is. Without the second, a pool
  asking for the first's other durability is refused.

**`Full` is what the server does when set up as production's are, on the machine's own drive:** a drive with a volatile
cache and no power-loss protection may answer before what it holds is safe. On Windows, PostgreSQL's default
`wal_sync_method`, `open_datasync`, and SQL Server's log writes are write-through, which a consumer NVMe drive answers from
its cache: on one, a commit of one row took 0.15 ms on PostgreSQL and 0.18 ms on SQL Server, against 3.6 ms on MySQL, whose
two flushes the drive does complete (2026-12-14). A drive with power-loss protection keeps what its cache holds, as
production servers' drives do. On Linux, PostgreSQL's default, `fdatasync`, flushes. So on such a machine `Full` costs
PostgreSQL and SQL Server about what production's would, but survives a power loss only on MySQL.

A MySQL server whose commits don't wait for the disk returns a commit once it is in the server's memory, and writes it to
the disk within a second or so: a crash of the machine loses the last commits, of databases the service empties anyway.
Nothing else changes: isolation, locks, deadlocks, what other sessions see and in what order, and errors stay the same. On
a machine whose one drive also held the checkouts, it took Compze's suite from 236 s to 147 s, and cut the drive's transfer
times to a third.

`C-Install-DelayedMySqlServer`, of this repository's development commands (`DevScripts`), installs that second MySQL
server on a Windows machine, from the MySQL already installed there: a Windows service, `MySQL97Delayed`, with its own
folder under `%ProgramData%\MySQL`, port 3307, and no X Protocol listener; commits that don't wait for the disk,
`innodb_flush_log_at_trx_commit = 2` and `sync_binlog = 0`, persisted, with binary logs kept a day; room for 2,000
connections; and the root logins of the MySQL beside it, with the development password. Registering the service takes an
elevated prompt; a second run changes nothing. Then name it in the service's configuration beside the first,
`"MySql": ["Server=localhost;Port=3306;…", "Server=localhost;Port=3307;…"]`, and restart the service. It costs about half a gigabyte of memory, and nothing of the processors while idle.

`status` shows how each instance commits, and each pool and database lent what its pool asked for: `Fastest: Delayed`, or
`Fastest: Full`, for one that asked for the fastest. A pool of 0.35.0-alpha or later asking a service of 0.34.0-alpha or
earlier for `Full` or `Delayed` throws, as such a service ignores the request, and lends as the server commits. Pools and
services of 0.35.0-alpha and later work together either way round: a pool of 0.35.0-alpha asking for its default,
`AsTheServerIs`, gets `Fastest` from a later service, and a later pool asking for `Fastest` gets from a service of
0.35.0-alpha what that service's default gives, as the server commits, from the first MySQL server configured on MySQL.

A test project names the service's machine and port, such as `192.168.0.11:7531`, in its build property
`CompzeDbPoolService`: see Compze.DbPool.ServiceClient's README. A test on the service's own machine finds it at port 7531
without it. The pools talk to the service over a TCP protocol of their own. Each request carries its protocol version.
The service accepts clients using the same protocol version across package releases. For example, 0.25.0-alpha and
0.26.0-alpha both use protocol version 2 and can be upgraded in either order.

When a reservation times out, the service reports how many databases are reserved and which processes hold the most.
It gives each process's id, machine, database count and pool count. Pools opened by clients through 0.25.0-alpha have
a separate total because those clients omit the process from the request.

**The service authenticates nobody and encrypts nothing,** and its answers carry the SQL connection strings, credentials
included. It also runs the statements that create a pool's tables, which each client sends, with the master connection
string's login. So whoever reaches its port has that login on every instance it owns, and can run any SQL there. Run it
only on a network where that is acceptable.

## Seeing what it does

`compze-dbpool-service status` asks the service on this machine what it is doing, and prints it: its configuration; for
each SQL instance, the databases there, those lent, those free and those on their way to ready; each database lent, its
reservation, the process holding it, with its id and machine, and since when; the pools open; and how the service lent
its databases in the last whole minute. `--service <host:port>` asks the one on another machine, such as
`--service threadripper:7531`. It reaches the service as the pools do, at the port the service lends at. A service of
0.26.1-alpha or earlier can't answer it.

`--json`, alone or with `--service`, prints the same as JSON, for a program to read: the service's snapshot, each property
under the name it has in the service's code. Times are in UTC, in ISO 8601; durations are `[d.]hh:mm:ss[.fffffff]`;
engines and states are by name. It holds no credentials: an instance is named by its server and port alone.

- **The service:** `TakenAt`, `Version`, `MachineName`, `RunningSince`, `Address`, where the pools reach it, `WebPage`,
  null without one, `Configuration` and `Instances`.
- **`Configuration`:** `PoolName`, `MaximumNumberOfDatabases`, `HowLongAPoolWaits`,
  `HowLongAReservationWaitsForADatabaseItsProcessKeeps`, `HowLongTheServiceKeepsAnIdleSessionInADatabase` and
  `MicrosoftSqlWindowsAuthenticationOnThisMachine`.
- **Each of `Instances`:** `Engine`, `PostgreSql`, `MySql` or `MicrosoftSql`; `Server`, as the text names it, such as
  `PostgreSQL at localhost:5432`; `Address`, where the service reaches it, `host:port` for PostgreSQL and MySQL and SQL
  Server's data source, null from a service of 0.28.1-alpha or earlier; `ServerCommitDurability`, how its commits wait for
  the disk, as the service last read its server: `AsTheServerIs`, as the server is set up, `Full` or `Delayed`,
  `APoolMayChoose`, and `Settings`,
  the server's settings that decide it, null before the service owned it and from a service of 0.34.0-alpha or earlier;
  `WhyNotOwned`, null when the service owns it;
  `Databases`; `Pools`; `RequestsWaiting`; and `LastMinute`, null before a whole minute has passed.
- **Each of `Databases`:** `Name`; `State`, `Ready`, `Reserved` while lent, `Retired`, or one of those on the way to
  ready, `Preparing`, `BeingChecked`, `NeedsEmptying`, `BeingEmptied`, `NeedsReset` or `BeingReset`; `Schema`, the start
  of the hash of the tables it is set up with, null for none; and `Reservation`, null unless it is lent: `Name`, `PoolId`,
  `Holder`, `Since` and `Until`.
- **A process,** a reservation's `Holder` and a pool's `OpenedBy`: `Id`, `Name`, `MachineName` and `RunsOnWindows`. Null
  for a pool whose client, of 0.25.0-alpha or earlier, didn't say.
- **Each of `Pools`:** `Id`, `OpenedBy`, `OpenedAt`, `ReservationLength`, `Durability`, the commit durability it asked for,
  null from a service of 0.34.0-alpha or earlier, and `DatabasesHeld`.
- **`LastMinute`:** `From` and `To`, and a count of each thing the service did with the instance's databases between
  them, such as `Lent`, `Created`, `EmptiedKeepingTheirTables` and `MostPoolsOpen`.

```powershell
(compze-dbpool-service status --service threadripper:7531 --json | ConvertFrom-Json).Instances |
   Select-Object Engine, Address, @{ Name = 'Lent'; Expression = { @($_.Databases | Where-Object State -eq Reserved).Count } }
```

The web pages show the same, from `http://<ListenOn>:<WebPagePort>/`, such as `http://192.168.0.11:7532/`: an overview
of the configuration, each SQL instance's counts and the lending of the last minute, a page of the databases lent, and a
page of the pools open, joined by a link bar on top of each. The overview's counts of the databases lent and the pools
open link to their pages. Each page loads itself again every two seconds. The service renders them as plain HTML, with no
script. The command and the pages are read-only, and show no credentials, but they name the machines and processes that
use the service and the reservations they make: the network must be trusted with those too. Another machine reaches the
pages only through a firewall that lets it in, as it does the port the service lends at.

## In a GitHub Actions job

A job whose tests need databases starts its own DbPool service with DbPool's GitHub action, `start-dbpool-service`:

```yaml
- uses: actions/setup-dotnet@v5
  with:
    dotnet-version: '11.0.x'

- uses: mlidbom/Compze.DbPool/.github/actions/start-dbpool-service@v0.47.1-alpha
  id: dbpool-service
  with:
    servers: MsSql MySql PgSql
```

- **The tag is the service's version:** the action at `v0.47.1-alpha` starts Compze.DbPool.Service 0.47.1-alpha, and needs no tool
  manifest. Raise the tag when you upgrade DbPool's packages. 0.43.0-alpha is the first release with the action, and
  0.44.0-alpha the first that starts servers on Linux.
- **The tests find the service without a setting:** it runs until the job ends, at port 7531 of the runner, where a pool looks when
  the build names no `CompzeDbPoolService`.
- **`servers`** names the database servers the service owns, any of `MsSql`, `MySql` and `PgSql`, separated by spaces.
- **It starts the database servers that GitHub's image has installed:** MySQL and PostgreSQL on Linux, each unless the job provides
  its own, and SQL Server LocalDB and PostgreSQL on Windows. It gives MySQL and PostgreSQL the settings above.
- **It fails when a test would find no database:** when it doesn't know a server or can't offer it on the runner's operating
  system, when a server doesn't start, and when the service doesn't own each of its servers within a minute. It then prints the log
  of the server or of the service.

**On Linux, the job provides SQL Server, and may provide the others,** such as in service containers, and has them running before the
action. GitHub's Linux image has no SQL Server. The job provides a server when something answers at its port of localhost, or when
the job sets the environment variable of its master connection string. The action then leaves that server as it is, and starts none.
It reaches each server with one of these, the job's own as well as those it starts, unless the environment variable names another:

| Server | Port | Environment variable | Unless set |
|---|---|---|---|
| `MsSql` | 1433 | `COMPZE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING` | `Data Source=localhost;Initial Catalog=master;User Id=sa;Password=Development!1;TrustServerCertificate=True;` |
| `MySql` | 3306 | `COMPZE_MYSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING` | `Server=localhost;Database=mysql;Uid=root;Pwd=Development!1;` |
| `PgSql` | 5432 | `COMPZE_PGSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING` | `Host=localhost;Database=postgres;Username=postgres;Password=Development!1;` |

- **The action's log says which it did for each server,** used the job's or started the image's, and the version of each it started.
- **The versions are those of the image:** PostgreSQL 18 and MySQL 8.4 on `ubuntu-latest` in December 2026. A job that needs another
  version provides the server itself.
- **Raise the limits of connections of a PostgreSQL or MySQL that the job provides,** as above.

**On Windows, the action starts each server,** as GitHub's service containers can't run there. It offers no MySQL there. On SQL
Server, the service creates its databases on the runner's faster drive, and lends the tests Windows logins.

**The action sets environment variables for the job's later steps,** for the servers it starts:

- **`PGPASSWORD`** is the password of PostgreSQL's superuser `postgres`. With it, and with `PGUSER` and `PGHOST` on Linux,
  PostgreSQL's programs reach the server without arguments, such as `psql -c "SHOW max_connections"`. On Windows, they are in the
  folder that `PGBIN` names.
- **`POSTGRESQL_SERVICE`** is the name of PostgreSQL's service, such as for a script that restarts it: with
  `sudo systemctl restart "$POSTGRESQL_SERVICE"` on Linux, and with `Restart-Service $env:POSTGRESQL_SERVICE` on Windows.
- **`COMPZE_MSSQL_DATABASE_POOL_MASTER_CONNECTIONSTRING`** names LocalDB, with a password login.

**A later step can stop the service, start it again and read its log,** with the bash script that the action's output
`service-script` is the path of. A test run repeated in a loop can so have a fresh service each time, where a script can't call an
action:

```yaml
- name: Run the tests ten times, each from a fresh service
  shell: bash
  env:
    DBPOOL_SERVICE: ${{ steps.dbpool-service.outputs.service-script }}
  run: |
    for run in $(seq 1 10); do
      bash "$DBPOOL_SERVICE" stop
      bash "$DBPOOL_SERVICE" start
      dotnet test --no-build
    done

- name: The DbPool service's log
  if: always() && steps.dbpool-service.outputs.service-script != ''
  shell: bash
  run: bash "${{ steps.dbpool-service.outputs.service-script }}" log | tail -n 200
```

`stop` returns once the service has ended, and does nothing when none runs. `start` returns once the service owns each of its
servers again, and fails when it already runs. The log is of every start in the job.

## Running it as a child process of your own

A test run that starts its own SQL server can start its own DbPool service over it the same way, with nothing installed on
the machine and no fixed port:

1. **Get the tool without installing it for the machine:** a local tool manifest in your repository
   (`dotnet new tool-manifest`, then `dotnet tool install Compze.DbPool.Service --prerelease`, and `dotnet tool restore`
   where it runs), or `dotnet tool install Compze.DbPool.Service --prerelease --tool-path <folder>`. Either takes the feed
   `https://nuget.compze.net/index.json` in your `nuget.config`.
2. **Write its configuration to a file of your own:**

   ```json
   {
     "ListenOn": "127.0.0.1",
     "Port": 0,
     "PostgreSql": "Host=localhost;Port=5433;Database=postgres;Username=postgres;Password=...;"
   }
   ```

   Port 0 has the operating system pick a free port, so two runs side by side don't collide. A loopback `ListenOn` keeps the
   service to this machine: it then listens on that address alone. Name only the engines you have, and only
   servers no other DbPool service owns: a second service on a server refuses to start.
3. **Start it with its standard input redirected,** and keep that open for as long as the service should run:

   ```text
   dotnet tool run compze-dbpool-service run --configuration <file> --address-file <file> --stop-when-stdin-closes
   ```

   (`<folder>/compze-dbpool-service run …` for a tool path install.) Name an address file that doesn't exist yet.

   Start it with the runtime's default socket completions. A parent that sets `DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS`
   removes it from the child's environment, as `startInfo.Environment.Remove("DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS")`
   does: with it, MySqlConnector deadlocks the service as it stops while a MySQL statement is under way.
4. **Wait for the address file.** Once the service runs, it writes the address there whole, such as `127.0.0.1:52817`, and
   deletes the file as it stops. If the process exits first, what it wrote to its standard output and error tells why.
5. **Build the test projects with that address as their `CompzeDbPoolService`,** as `dotnet test -p:CompzeDbPoolService=127.0.0.1:52817`
   does: the build puts it in each test project's runtimeconfig.json. A run with `--no-build` keeps the address of the build
   before it. Nothing else on the client side changes.
6. **Close its standard input to stop it.** It stops and exits with 0. Your process ending closes the input too, so a
   service never outlives the run that started it. Killing it, its process tree under `dotnet tool run`, loses nothing
   either: the reservations were in its memory alone, the SQL server ends its lock with its connection, and the next service
   resets the databases it finds. It leaves its address file then.

Read its standard output and error as it runs, or send them to a file: it logs there, and a pipe nobody reads stalls it once
full.

## License

Apache-2.0
