# Building, testing and releasing DbPool

## Build and test

```powershell
dotnet build Compze.DbPool.slnx       # zero warnings: read the count it ends with
dotnet test Compze.DbPool.slnx --no-build
```

- **The SQL layers a run covers** are the ones `test/Compze.DbPool.Tests.Infrastructure/TestUsingSqlLayers` names, which
  git ignores. Edit it, build, then test. The first build selects MySQL from the example.
- **The server layers reserve from a DbPool service:** on Magnus's machines threadripper's, as `Directory.Build.targets`
  sets `CompzeDbPoolService` to `threadripper:7531` for test projects; in CI, one the job starts from its own build.
- **The service's specifications** start services of their own on the selected database servers.

## The development commands

`Import-Module ./DevScripts/Compze.DbPool.psm1 -DisableNameChecking`, then:

- `C-Start-DbPoolService`, `C-Stop-DbPoolService`: a service from this checkout's build, beside the installed one.
  `-WebPagePort` gives it a web page.
- `C-Remove-DbPoolDatabases -PoolName <pool>`, or `C-Stop-DbPoolService -DropItsDatabases`: drops the databases a service
  of a pool of its own, as for a measurement, leaves on the SQL instances.
- `C-Measure-SqlServerCost { <command> } -Session <session>`: what a command, such as a test run, costs a SQL Server
  instance: its run time, the instance's logins, `sqlservr`'s processor time on the session's machine, and the service's
  looks for sessions holding locks.
- `C-Measure-CompzeOnThreadripper -Checkouts <Compze worktrees>`: Compze's suite on PostgreSQL and MySQL in each checkout,
  interleaved, on threadripper alone: each run's time, its server's sessions and processor time, as for a DbPool change.
- `C-Set-TestDatabaseServerSettings [-Session <session>]`: gives a machine's SQL Server, PostgreSQL and MySQL the
  settings of a test database server, which the service's README explains: commits that don't wait for the disk, room for
  2,000 connections, and PostgreSQL's `lc_messages = 'C'`, and shows each as the server reports it after: for a new or
  rebuilt machine. It also makes you a sysadmin Windows login of the machine's SQL Server, and turns on the installed
  service's `MicrosoftSqlWindowsAuthenticationOnThisMachine`, restarting it once no pool is connected: the tests on the
  machine then log in as you, which costs SQL Server a sixtieth of what a password login does. Both of Magnus's machines
  have them since 2026-12-08; CI's servers keep production's.
- `C-Set-InstalledDbPoolServiceConfiguration -MaximumNumberOfDatabases <n> -WebPagePort <port>`: sets how many databases the
  installed service of a machine may have on each instance, the port of its web page, or both, and restarts it at a moment no
  pool is connected. `-Session` as below. Magnus's two machines have 300 databases since 2026-12-08; CI keeps the default,
  100.
- `C-Update-InstalledDbPoolService -Version <version>`: upgrades the installed service of a machine to a released version.
  `-Session` upgrades another machine's, through a remoting session the caller opens: threadripper's as
  `-Session (New-SessionOnThreadripper)`, from `C:\Dev\MachineStalls\src\Threadripper.psm1`.
  Magnus's standing approval covers keeping the services of his machines, this one and threadripper, at the latest
  release, without asking.
- `C-Test-DbPoolServiceLending -Service <host:port> -EarlierReleases <version>`: a new client and an older one reserving
  from a service on each engine, as after its upgrade.

`compze-dbpool-service status [--service threadripper:7531]` shows what a service lends now, and to whom: this machine's,
or the one `--service` names. It is the installed tool, and needs no module.

## CI

`.github/workflows/ci.yml` runs `build-and-test.yml` on pushes to main and on pull requests: one Linux job per SQL layer,
each with its database in a service container; a Windows job using the runner's installed PostgreSQL; and one that runs only
the specifications of Windows logins and of the SQL Server databases the service creates, on the SQL Server LocalDB the
Windows runner has. A push to another branch starts none:
`gh workflow run ci.yml --ref <branch>` does.

## Releasing

A merge to main that changes a package is released, as in Compze:

1. **Prepare on the work branch** after its last merge of main: raise `Version` in `Directory.Build.props`, minor by
   default, and give it a section in `CHANGELOG.md`, `## [<version>] - <date>`, saying what changed for a consumer of
   each package. All six packages are released at that version, whatever changed.
2. **Verify:** push, then run `C-Verify-ReleaseCommit`: full CI on the pushed commit, ending with one verdict, that it
   passed with no build warnings. It runs nothing on this machine or threadripper.
3. **The go:** send `compze-owner-rep` the SHA and the evidence. On its go, fast-forward main to the SHA, push main, then
   push the tag `v<version>` on it. That tag starts `.github/workflows/publish.yml`, which checks that a CI run of the commit
   passed, publishes to the shared feed and nuget.org, and makes the GitHub release once the shared feed serves the version.
4. **Follow it** with `C-Wait-ForDbPoolReleaseToFinishPublishing -RunId <publish-run-id>`. When the shared feed serves
   the version and the GitHub release exists, the command returns. Tell `compze-owner-rep` then. Upgrade the services
   of Magnus's machines if the service changed, and tell `compze-owner-rep`: Compze's CI runs the service at the version `.config/dotnet-tools.json` pins in
   Compze, which a Compze commit raises.
