---
name: sql-server-memory-multiplies-by-the-pools-databases
description: SQL Server caches plans and Query Store per database, so whatever one test database costs in memory is paid up to 300 times; read the clerks before proposing a cap
metadata:
  type: project
---

SQL Server compiles and caches each statement separately in every pool database, and keeps a Query Store in each, on by
default through `model`. So a cost per database is paid up to 300 times. Measured on this workstation on 2026-12-23, of
21.5 GB: about 3 GB was one Compze statement's plans (6 to 25 MB each, a batch of up to 226 inserts), 3 GB was Query
Store, and 3 GB was mostly cached pages of deleted test data. 3.5 GB of `SOS_Node` was unexplained; threadripper had 0.4 GB.

It had shrunk to 5–7 GB when Windows paged about half of it out, as its error log says ("A significant part of SQL Server
process memory has been paged out").

**Why:** Magnus refused a memory cap on 2026-12-23: find what we do wrong instead of hobbling SQL Server.
He also said no to turning Query Store off in DbPool's databases: don't propose either again.
His conclusion the same day: nothing is wrong, the server does what it should under heavy load.

**How to apply:** 20 GB or so under heavy load is normal, no reason to raise it. To find what a larger growth is, group `sys.dm_os_memory_clerks` by type, then the plan cache by
`query_hash` with sizes, and the buffer pool by table over all pool databases. Kymo's samples hold `sqlservr`'s memory
over time. Findings and proposals: topic
[SQL Server now holds 22 GB, and memory nearly ran out at 11:53](cloyt:topic?id=b1cbb1394a864b41bd23dbace8593fc9).
See also [[sql-server-keeps-plans-compiled-on-empty-tables]].
