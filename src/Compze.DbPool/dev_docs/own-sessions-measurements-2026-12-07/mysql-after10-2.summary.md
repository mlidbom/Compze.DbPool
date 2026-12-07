Measured 2026-12-07 00:32:06 to 00:34:06 UTC, 120 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 0 | 0 | 53 (53 + 0) | 0 | 542 | 66 | 0 MB of WAL |
| MySQL | 2735 | not counted | 230 (222 + 8) | 0 | 0 | 143 | 59578 fsyncs |
| SQL Server | 0 | not counted | 5 (5 + 0) | 0 | 0 | 3 | 0 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| autovacuum worker | 540 | 37.4 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 64 | 28.2 |
| never in pg_stat_activity | 2 | 0.1 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 17132 times, every 7.0 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 2178 processor-s, the workload's and the servers' included.
Server processes were read 11020 times, every 10.9 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
