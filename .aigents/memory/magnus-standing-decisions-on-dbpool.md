---
name: magnus-standing-decisions-on-dbpool
description: "Where Magnus decided what DbPool is (closed topics, 2026-12-03 to 2026-12-23), with the decisions the repository's documents don't already state: only our own clients, no automatic service start, no SQLite, test servers keep safe defaults, Query Store stays on"
metadata:
  node_type: memory
  type: reference
  originSessionId: 19b7f73a-6003-48f9-a984-e8b90355a775
  modified: 2026-12-19T08:10:00.000Z
---

Read the topic before reopening any of these decisions.

- [DbPool service: speed against today's pool](cloyt:topic?id=b0b85d390b3b44efa7696f850df98e8d), 2026-12-03:
  reservations live only in the service's memory, one service per SQL server. The pool is an optimization, unsecured and
  honest about it. Two decisions the documents don't state:
  - "We do not design for or support any clients but our own": the service's protocol serves Compze.DbPool.ServiceClient
    alone.
  - "No automagical service starting": a pool never starts a service.
- [DbPool becomes its own fproj: the decisions](cloyt:topic?id=5b3e4b0e1b0141da9a334a585cad5dc8), 2026-12-05: only
  the public API of Compze.Threading, at minimum versions; Compze keeps its test-database adapters; one version and tag
  for all the packages; a release is verified in CI alone.
- [On SQLite support](cloyt:topic?id=951281e7ff5a40c38209d6e6dc842746), 2026-12-05: SQLite left Compze and DbPool, and
  its packages were deprecated on nuget.org. No work on SQLite-only problems.
- [The default sql engine installs on a machine should be safe](cloyt:topic?id=3bd2f16049c1471cb2857fc7a7e9b4ac),
  2026-12-14: every test database server keeps its safe, flushing defaults; only the second MySQL server,
  `MySQL97Delayed` at port 3307, is set up for speed.
- [DbPool's default commit durability: as fast as the service can](cloyt:topic?id=87f99d3857b84582883c4f24b2694fd0):
  `CommitDurability.Fastest` is the default; `Full` and `Delayed` are honoured exactly or refused.
- [Split out more fprojs](cloyt:topic?id=5fcc183f7e254f758985e508e6e7a36a), reaffirmed 2026-12-18: Compze requires
  DbPool by minimum version, outside Compze's one version.
- [SQL Server now holds 22 GB, and memory nearly ran out at 11:53](cloyt:topic?id=b1cbb1394a864b41bd23dbace8593fc9),
  2026-12-23: no memory cap on SQL Server, and "NO" to turning Query Store off in DbPool's databases to save memory. He
  gave no reason for the second.

Related: [[never-change-a-developers-mysql-server-from-code]].
