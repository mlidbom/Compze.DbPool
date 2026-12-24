# Building, testing and releasing DbPool

## Build and test

```powershell
dotnet build Compze.DbPool.slnx       # zero warnings: read the count it ends with
dotnet test Compze.DbPool.slnx --no-build
```

- **The SQL layers a run covers** are the ones `test/Compze.DbPool.Tests.Infrastructure/TestUsingSqlLayers` names, which
  git ignores. Edit it, build, then test. The first build selects MySQL from the example.
- **The server layers reserve from a DbPool service:** on Magnus's machines threadripper's, as `Directory.Build.targets`
  sets `CompzeDbPoolService` to threadripper's address, `192.168.0.11:7531`, for test projects; in CI, one the job starts from its
  own build with the action `start-dbpool-service`.
- **The service's specifications** start services of their own on the selected database servers, and say which, with where
  each master connection string comes from, in the run's output: on Magnus's machines threadripper's. On MySQL, those of commit
  durability also need a second MySQL server, set up otherwise than the first, at port 3307 of the first's machine unless
  `COMPZE_MYSQL_SECOND_DATABASE_POOL_MASTER_CONNECTIONSTRING` names another: `C-Install-DelayedMySqlServer` installs it.

## The development commands

Import `./DevScripts/Compze.DbPool.psm1` with `Import-Module -DisableNameChecking`. On threadripper, prepare a DbPool
checkout with the `running-on-threadripper` skill and run the command in it through ordinary `ssh threadripper`.
The command's help gives an SSH example. Threadripper's SSH server refuses the PowerShell remoting subsystem.

- `C-Start-DbPoolService`, `C-Stop-DbPoolService`: a service from this checkout's build, beside the installed one.
  `-WebPagePort` gives it a web page. It says in one line which servers it owns: those the environment names, threadripper's
  on Magnus's machines.
- `C-Remove-DbPoolDatabases -PoolName <pool>`, or `C-Stop-DbPoolService -DropItsDatabases`: drops the databases a service
  of a pool of its own, as for a measurement, leaves on the SQL instances.
- `C-Measure-SqlServerCost { <command> } [-Session <session>]`: what a command, such as a test run, costs a SQL Server
  instance: its run time, the instance's logins, `sqlservr`'s processor time on the session's machine, and the service's
  looks for sessions holding locks.
- `C-Set-TestDatabaseServerSettings [-Session <session>]`: gives a machine's SQL Server, PostgreSQL and MySQL the
  settings of a test database server, which the service's README explains: room for 2,000 connections, and PostgreSQL's
  `lc_messages = 'C'`, with commits that wait for the disk, as each server is installed, and shows each as the server
  reports it after: for a new or rebuilt machine. From 2026-12-08 to 2026-12-14 it had every commit not wait; it sets that
  back. It also makes you a sysadmin Windows login of the machine's SQL Server, and turns on the installed
  service's `MicrosoftSqlWindowsAuthenticationOnThisMachine`, restarting it once no pool is connected: the tests on the
  machine then log in as you, which costs SQL Server a sixtieth of what a password login does. Both of Magnus's machines
  have them since 2026-12-08.
- `C-Set-InstalledDbPoolServiceConfiguration -MaximumNumberOfDatabases <n> -WebPagePort <port>`: sets how many databases the
  installed service of a machine may have on each instance, the port of its web page, or both, and restarts it at a moment no
  pool is connected. `-Session` as below. Magnus's two machines have 300 databases since 2026-12-08; CI keeps the default,
  100.
- `C-Install-DelayedMySqlServer`: installs a second MySQL server on this machine, the Windows service `MySQL97Delayed` at
  port 3307, whose commits don't wait for the disk, unlike the MySQL server as installed, for the pools that ask for
  `CommitDurability.Delayed`: Compze.DbPool.Service's README explains it. It replaces the `MySQL97Durable` it installed until
  2026-12-14. Both of Magnus's machines have it, first in their DbPool service's configuration. Its service and firewall
  rule take an elevated prompt; without one, it does the rest and says what is left. A second run changes nothing.
- `C-Update-InstalledDbPoolService -Version <version>`: upgrades the installed service of a machine to a released version.
  `-Session` upgrades the service through an existing PowerShell remoting session on a host that supports it.
  Magnus's standing approval covers keeping the services of his machines, this one and threadripper, at the latest
  release, without asking.
- `C-Test-DbPoolServiceLending -Service <host:port> -EarlierReleases <version>`: a new client and an older one reserving
  from a service on each engine, as after its upgrade.

`compze-dbpool-service status [--service threadripper:7531]` shows what a service lends now, and to whom: this machine's,
or the one `--service` names. It is the installed tool, and needs no module.

## CI

`.github/workflows/ci.yml` runs `build-and-test.yml` on pushes to main and on pull requests: one Linux job per SQL layer,
on the runner's installed PostgreSQL and MySQL, with SQL Server and the second MySQL server in service containers; a Windows
job using the runner's installed PostgreSQL; and one that runs only the specifications of Windows logins and of the SQL Server
databases the service creates, on the SQL Server LocalDB the Windows runner has. A push to another branch starts none:
`gh workflow run ci.yml --ref <branch>` does.

**Each of its jobs starts the DbPool service with `.github/actions/start-dbpool-service`,** the action consumers' CI uses, so every
run tests it: that it starts each server the runners have, and leaves a SQL Server that the job provides as it is. Used from a
checkout of DbPool, the action packs and installs the service that the job built. CI doesn't test these, so test them with a
temporary workflow on your branch after changing what the action does there:

- **Used from another repository, at a tag,** it installs that release's service from the shared feed. Name the action at your
  pushed commit, `mlidbom/Compze.DbPool/.github/actions/start-dbpool-service@<sha>`, while `Version` is still one the shared feed
  serves.
- **On Linux, with a PostgreSQL or MySQL that the job provides,** it leaves the server as it is.

## Releasing

A merge to main that changes a package or the action `start-dbpool-service` is released, as in Compze:

1. **Prepare on the work branch** after its last merge of main: raise `Version` in `Directory.Build.props`, minor by
   default, and give it a section in `CHANGELOG.md`, `## [<version>] - <date>`, saying what changed for a consumer of
   each package and of the action. All six packages are released at that version, whatever changed, and the action by its tag.
   Raise the version in the examples of the action in `src/Compze.DbPool.Service/README.md` too.
2. **Verify:** ask `dbpool-head` for the release freeze, one release at a time; under it, push, then run
   `C-Verify-ReleaseCommit`: full CI on the pushed commit, ending with one verdict, that it passed with no build
   warnings. It runs nothing on this machine or threadripper.
3. **The go:** send `dbpool-head` the SHA and the evidence. On its go, fast-forward main to the SHA, push main, then
   push the tag `v<version>` on it. That tag starts `.github/workflows/publish.yml`, which checks that a CI run of the commit
   passed, publishes to the shared feed, and makes the GitHub release once the shared feed serves the version.
4. **Follow it** with `C-Wait-ForDbPoolReleaseToFinishPublishing -RunId <publish-run-id>`. When the shared feed serves
   the version and the GitHub release exists, the command returns. The `nuget-org` job is paused, `if: false`, while
   nuget.org keeps the account locked, since 2026-12-10 (Magnus, 2026-12-19: "Please actually pause it"). Tell `dbpool-head` then, and whether the service or its protocol changed: it tells
   the consumers, and Compze pins the service's version for its CI. Upgrade the services of Magnus's machines if the
   service changed.
