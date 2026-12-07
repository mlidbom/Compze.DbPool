Measured 2026-12-07 00:23:28 to 00:25:44 UTC, 137 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 4851 | 0 | 231 (228 + 3) | 0 | 5477 | 828 | 65 MB of WAL |
| MySQL | 0 | not counted | 39 (39 + 0) | 0 | 0 | 2 | 146 fsyncs |
| SQL Server | 0 | not counted | 5 (5 + 0) | 0 | 0 | 8 | 0 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| client backend: Compze.DbPool.Service | 2112 | 320.8 |
| client backend: Compze type id interner | 1368 | 156.2 |
| client backend naming no application, taking a process lock | 1132 | 153.0 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 17 | 97.1 |
| autovacuum worker | 590 | 49.1 |
| client backend: Compze schema creation | 89 | 25.1 |
| client backend naming no application | 154 | 24.0 |
| never in pg_stat_activity | 28 | 1.9 |
| client backend: step-8d978dc5edc94a73a2f074d4bea3f94d | 2 | 0.5 |
| client backend: step-8a04b6ec7cf2426896930eec3f1bdf31 | 2 | 0.3 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 14331 times, every 9.5 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 3178 processor-s, the workload's and the servers' included.
Server processes were read 9911 times, every 13.8 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
