Measured 2026-12-07 00:08:20 to 00:10:45 UTC, 145 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 4916 | 0 | 335 (334 + 1) | 0 | 5438 | 866 | 106 MB of WAL |
| MySQL | 0 | not counted | 8 (8 + 0) | 0 | 0 | 2 | 157 fsyncs |
| SQL Server | 1 | not counted | 10 (10 + 0) | 0 | 0 | 4 | 5 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| client backend: Compze.DbPool.Service | 2202 | 334.4 |
| client backend: Compze type id interner | 1340 | 150.4 |
| client backend naming no application, taking a process lock | 1099 | 148.3 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 123 | 130.8 |
| autovacuum worker | 487 | 45.1 |
| client backend naming no application | 186 | 29.6 |
| client backend: Compze schema creation | 89 | 24.5 |
| never in pg_stat_activity | 31 | 2.2 |
| client backend: step-7c4a87be99694808bbb103db5d0e3969 | 2 | 0.3 |
| client backend: step-72b6856cd20d47bead2c6b17631504c6 | 2 | 0.3 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 12070 times, every 12.1 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 3294 processor-s, the workload's and the servers' included.
Server processes were read 9704 times, every 15.0 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
