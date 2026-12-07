Measured 2026-12-07 00:12:59 to 00:15:20 UTC, 141 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 2821 | 0 | 285 (283 + 2) | 0 | 3449 | 666 | 383 MB of WAL |
| MySQL | 0 | not counted | 4 (4 + 0) | 0 | 0 | 2 | 154 fsyncs |
| SQL Server | 0 | not counted | 8 (8 + 0) | 0 | 0 | 7 | 3436 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| client backend: Compze type id interner | 1375 | 159.5 |
| client backend naming no application, taking a process lock | 1106 | 152.2 |
| client backend: Compze.DbPool.Service | 80 | 134.0 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 124 | 113.5 |
| autovacuum worker | 595 | 52.3 |
| client backend naming no application | 177 | 27.0 |
| client backend: Compze schema creation | 89 | 25.4 |
| never in pg_stat_activity | 23 | 1.8 |
| client backend: step-90dc8f2e31044a03bdf1fbfd957466cc | 2 | 0.3 |
| client backend: step-0e720c4999804001a0dcf37e68509c17 | 2 | 0.3 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 13656 times, every 10.4 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 3013 processor-s, the workload's and the servers' included.
Server processes were read 10396 times, every 13.6 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
