Measured 2026-12-07 00:18:24 to 00:21:20 UTC, 176 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 0 | 0 | 41 (41 + 0) | 0 | 787 | 69 | 0 MB of WAL |
| MySQL | 2839 | not counted | 314 (303 + 11) | 0 | 0 | 140 | 67159 fsyncs |
| SQL Server | 1 | not counted | 5 (5 + 0) | 0 | 0 | 4 | 0 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| autovacuum worker | 781 | 43.2 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 53 | 25.9 |
| never in pg_stat_activity | 6 | 0.2 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 27536 times, every 6.4 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 1989 processor-s, the workload's and the servers' included.
Server processes were read 17451 times, every 10.1 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
