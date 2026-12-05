# What DbPool is, and how this repository is laid out

DbPool gives tests empty databases on demand: SQL Server, PostgreSQL, MySQL and SQLite, on disk and in memory. A test
reserves a database from a pool, uses it, and the pool empties it and lends it again. Its packages are Magnus's, part of
the Compze family, and lived in Compze's repository until 2026-12-05; Compze's tests are its biggest user.

> **Alpha, and greenfield:** no compatibility constraints beyond what a release's changelog says. Optimize for the best
> long-term design. Code must still build and every specification must still pass.

## The packages, released together at one version

- `src/Compze.DbPool`: the pool, `IDbPool`, and what every SQL layer shares, such as the machine-wide state of a
  machine's SQLite pools.
- `src/Compze.DbPool.MicrosoftSql`, `.PostgreSql`, `.MySql`, `.Sqlite`: the SQL layers, each creating its pool, as
  `IDbPool.PgSql()`.
- `src/Compze.DbPool.ServiceClient`: how the server layers reserve their databases from a DbPool service, over DbPool's
  own TCP protocol. Its build file gives a test project the build property `CompzeDbPoolService`, which names the
  service.
- `src/Compze.DbPool.Service`: the DbPool service, a .NET tool (`compze-dbpool-service`). It owns the database servers
  it is configured with and lends their databases to the pools of every machine on a trusted network. Magnus's machines
  each run one installed, and his tests use threadripper's.

They depend on nothing from Compze but the public APIs of Compze.Threading and Compze.Threading.Interprocess, from
nuget: never on a Compze package's internals, nor on an exact version of one. Within the family they depend on each
other at exactly their shared version, as they use each other's internals.

## The specifications

- `test/Compze.DbPool.Tests`: the pools, through their public API, on each SQL layer.
- `test/Compze.DbPool.ServiceClient.Specifications`: a pool whose service is away.
- `test/Compze.DbPool.InternalSpecifications`, `test/Compze.DbPool.Service.InternalSpecifications`: what needs the
  internals, such as several services owning one server.
- `test/Compze.DbPool.Tests.Infrastructure`: their harness. `[PCT]` runs a specification on each SQL layer that
  `TestUsingSqlLayers` names, made from its example by the first build: the SQLite layers unless the file says more.
- `test/Compze.Tests.DbPoolService.ChildProcess.Internals`: the service as the service's specifications start it, in a
  child process.
- `test/Compze.Tests.DbPoolLendingTimes`: a program that measures how long lending takes, run by hand.

Each package's own documents are in its `dev_docs` folder; `src/Compze.DbPool/dev_docs` holds the measurements.
