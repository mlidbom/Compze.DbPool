---
name: never-change-a-developers-mysql-server-from-code
description: "Test and library code never changes a developer's MySQL server (SET GLOBAL and the like); MySQL's 'disk thrash' in Task Manager in 2026-06 was a misread, not a disk problem"
metadata:
  node_type: memory
  type: project
  originSessionId: 19b7f73a-6003-48f9-a984-e8b90355a775
  modified: 2026-12-19T08:05:00.000Z
---

Investigated 2026-06-23, while DbPool was in Compze's repository. Task Manager showed MySQL at ~90% "Disk Time" and an
"Average response time" of 600 ms+ during test runs. The drive answered in 0.33 ms (`\PhysicalDisk(*)\Avg. Disk
sec/Transfer`): MySQL was bound by serialized InnoDB disk syncs, not by the disk. Where the syncs come from is in
[why-resets-take-seconds-on-mysql.md](../../src/Compze.DbPool.MySql/dev_docs/why-resets-take-seconds-on-mysql.md).

- **Task Manager's "Average response time" is not the device's service time.** Trust `Avg. Disk sec/Transfer`.
- **Relaxing durability** (`innodb_flush_log_at_trx_commit=2`, `sync_binlog=0`) cut the suite from 31 s to 18 s, but
  those settings are global only: from code they change the developer's whole server, for all their other databases. It
  was reverted.

**Why:** a test library must never weaken the durability of a server the developer uses for other things.

**How to apply:** never `SET GLOBAL`, or otherwise change a server's settings, from DbPool's code or its tests. A faster
server is a separate server set up for tests: since 2026-12-14 `C-Install-DelayedMySqlServer` installs one, for pools that
ask for `CommitDurability.Delayed`. Measure whether a symptom is real, starting with the device's latency, before designing
a fix. Related: [[durable-commits-differ-by-engine-on-windows]].
