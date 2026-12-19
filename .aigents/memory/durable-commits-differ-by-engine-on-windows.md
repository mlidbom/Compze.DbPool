---
name: durable-commits-differ-by-engine-on-windows
description: "On Windows with a consumer NVMe drive, PostgreSQL's and SQL Server's \"durable\" commits don't wait for the drive (write-through answered from its cache, 0.02 ms) while MySQL's flush it twice (3.6 ms); compare engines' durable numbers only with PostgreSQL on wal_sync_method fdatasync"
metadata:
  node_type: memory
  type: project
  originSessionId: 19b7f73a-6003-48f9-a984-e8b90355a775
  modified: 2026-12-19T08:05:00.000Z
---

Measured on 2026-12-14 on Magnus's workstation (Samsung 990 PRO, no power-loss protection). The research record is in
Compze's repository, `src/Compze.Tessaging/dev_docs/exactly-once-throughput-by-engine.md`.

- `pg_test_fsync`: open_datasync (write-through, PostgreSQL's Windows default, and how SQL Server writes its log) 21 µs;
  fdatasync/fsync (a real flush) ~1.5 ms.
- One-row commit: PostgreSQL `synchronous_commit` on 0.15 ms, SQL Server delayed durability disabled 0.18 ms, MySQL
  1/1 with binlog 3.6 ms (redo flush + binlog flush), MySQL without binlog 1.4 ms, PostgreSQL fdatasync 1.3 ms.
- Exactly-once throughput, one pair, everything flushing: PostgreSQL 184, MySQL 69, MySQL without binlog 129.
- `sync_binlog = 0` with the binlog on is not durable either: recovery rolls back prepared transactions the binlog lost.

**Why:** "durable" settings on Windows don't make PostgreSQL and SQL Server wait for this drive, so their numbers
flatter them next to MySQL's. It is what `CommitDurability` and the second MySQL server with delayed commits answer.

**How to apply:** for any durable-commit comparison here, run PostgreSQL with `wal_sync_method = fdatasync` (on a
server of your own; it's server-wide) and say SQL Server has no such setting on Windows. On Linux (CI) PostgreSQL
flushes by default. Related: [[never-change-a-developers-mysql-server-from-code]].
