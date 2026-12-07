Measured 2026-12-07 00:25:48 to 00:27:50 UTC, 123 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 2887 | 0 | 253 (247 + 6) | 0 | 3465 | 556 | 72 MB of WAL |
| MySQL | 0 | not counted | 17 (17 + 0) | 0 | 0 | 1 | 125 fsyncs |
| SQL Server | 0 | not counted | 5 (5 + 0) | 0 | 0 | 4 | 0 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| client backend: Compze type id interner | 1368 | 154.6 |
| client backend naming no application, taking a process lock | 1104 | 146.5 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 16 | 81.6 |
| client backend: Compze.DbPool.Service | 179 | 77.5 |
| autovacuum worker | 545 | 46.7 |
| client backend: Compze schema creation | 89 | 24.0 |
| client backend naming no application | 153 | 22.9 |
| never in pg_stat_activity | 23 | 1.8 |
| client backend: step-1c004c84cf3349f5b06238cecfccd6f9 | 2 | 0.4 |
| client backend: step-45b742f407b74809af6b44619c89ed43 | 2 | 0.3 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 13313 times, every 9.2 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 2710 processor-s, the workload's and the servers' included.
Server processes were read 9697 times, every 12.7 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
