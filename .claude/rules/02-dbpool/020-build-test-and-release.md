# Building, testing and releasing DbPool

## Build and test

```powershell
dotnet build Compze.DbPool.slnx       # zero warnings: read the count it ends with
dotnet test Compze.DbPool.slnx --no-build
```

- **The SQL layers a run covers** are the ones `test/Compze.DbPool.Tests.Infrastructure/TestUsingSqlLayers` names, which
  git ignores: edit it, build, then test. A change to code that a server layer runs isn't verified on SQLite alone.
- **The server layers reserve from a DbPool service:** on Magnus's machines threadripper's, as `Directory.Build.targets`
  sets `CompzeDbPoolService` to `threadripper:7531` for test projects; in CI, one the job starts from its own build.
- **The service's specifications** start services of their own on the servers, and take about 10 minutes on all five
  layers.

## The development commands

`Import-Module ./DevScripts/Compze.DbPool.psm1 -DisableNameChecking`, then:

- `C-Start-DbPoolService`, `C-Stop-DbPoolService`: a service from this checkout's build, beside the installed one.
- `C-Remove-DbPoolDatabases -PoolName <pool>`, or `C-Stop-DbPoolService -DropItsDatabases`: drops the databases a service
  of a pool of its own, as for a measurement, leaves on the SQL instances.
- `C-Update-InstalledDbPoolService -Version <version>`: upgrades the installed service of a machine to a released version.
  Magnus's standing approval covers keeping the services of his machines, this one and threadripper, at the latest
  release, without asking.
- `C-Watch-DbPool`: how full a pool gets during a test run, who holds its databases, and for how long.

## CI

`.github/workflows/ci.yml` runs `build-and-test.yml` on pushes to main and on pull requests: each SQL layer in a job of
its own, the five on Linux with the server in a service container, and the SQLite layers on Windows. A push to another
branch starts none: `gh workflow run ci.yml --ref <branch>` does.

## Releasing

A merge to main that changes a package is released, as in Compze:

1. **Prepare on the work branch** after its last merge of main: raise `Version` in `Directory.Build.props`, minor by
   default, and give it a section in `CHANGELOG.md`, `## [<version>] - <date>`, saying what changed for a consumer of
   each package. All seven packages are released at that version, whatever changed.
2. **Verify:** zero warnings; the specifications on all five layers; a CI run of the commit.
3. **The go:** send `compze-owner-rep` the SHA and the evidence. On its go, fast-forward main to the SHA, push main, then
   push the tag `v<version>` on it. That tag starts `.github/workflows/publish.yml`, which checks that a CI run of the commit
   passed, publishes to the shared feed and nuget.org, and makes the GitHub release once the shared feed serves the version.
4. **Follow it:** tell `compze-owner-rep` when the shared feed serves the version and when nuget.org has it. The release
   is done then; `prune` is for nobody to wait for. Then upgrade the services of Magnus's machines if the service
   changed, and tell `compze-owner-rep`: Compze's CI runs the service at the version `.config/dotnet-tools.json` pins in
   Compze, which a Compze commit raises.
