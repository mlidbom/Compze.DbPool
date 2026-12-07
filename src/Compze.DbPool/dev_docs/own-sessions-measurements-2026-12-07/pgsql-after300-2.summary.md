Measured 2026-12-07 00:27:54 to 00:29:57 UTC, 124 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 2794 | 0 | 305 (300 + 5) | 0 | 3384 | 558 | 65 MB of WAL |
| MySQL | 0 | not counted | 4 (4 + 0) | 0 | 0 | 1 | 134 fsyncs |
| SQL Server | 1 | not counted | 5 (5 + 0) | 0 | 0 | 5 | 0 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| client backend: Compze type id interner | 1356 | 157.5 |
| client backend naming no application, taking a process lock | 1137 | 156.8 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 18 | 87.2 |
| client backend: Compze.DbPool.Service | 50 | 58.0 |
| autovacuum worker | 551 | 47.9 |
| client backend: Compze schema creation | 89 | 24.4 |
| client backend naming no application | 167 | 23.5 |
| never in pg_stat_activity | 30 | 2.3 |
| client backend: step-3019932aaf8d4bac98e735d11b784bf6 | 2 | 0.5 |
| client backend: step-d3fa961d81344f03ad81c0a7a8bd91d8 | 2 | 0.3 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 12168 times, every 10.2 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 2771 processor-s, the workload's and the servers' included.
Server processes were read 9195 times, every 13.4 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
