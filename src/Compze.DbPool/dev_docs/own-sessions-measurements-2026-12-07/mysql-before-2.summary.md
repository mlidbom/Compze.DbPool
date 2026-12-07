Measured 2026-12-07 00:30:01 to 00:32:02 UTC, 122 s; the workload exited with 0.

| Server | Physical connections started | On DbPool databases | Most clients at once (idle + active) | Most on DbPool databases at once | Server processes started | Server processor-s | Durable writes |
|---|---:|---:|---:|---:|---:|---:|---:|
| PostgreSQL | 0 | 0 | 55 (54 + 1) | 0 | 550 | 75 | 1 MB of WAL |
| MySQL | 4762 | not counted | 223 (214 + 9) | 0 | 0 | 153 | 59370 fsyncs |
| SQL Server | 0 | not counted | 5 (5 + 0) | 0 | 0 | 2 | 0 log flushes |

| PostgreSQL's processes, by kind | Processes | Processor-s |
|---|---:|---:|
| autovacuum worker | 546 | 40.0 |
| running before the workload: the postmaster, its background processes, the measurement's own connections | 66 | 35.2 |
| never in pg_stat_activity | 4 | 0.2 |
A process's kind is its backend_type in pg_stat_activity, and for a client backend the application it named, or, naming none, whether a statement it was seen running took, recorded or released a process lock: read 16312 times, every 7.5 ms on average. One that never showed there lived too briefly, such as a cancel request's.

The whole machine kept its processors busy for 2303 processor-s, the workload's and the servers' included.
Server processes were read 10846 times, every 11.2 ms on average: each process's time is what it had used when last read, so a process that exited counts without its last few milliseconds.
PostgreSQL's connections are pg_stat_database's sessions, which forget a database dropped during the run; MySQL's are its Connections status, every attempt by any client; SQL Server's are its logins, by any client.
Durable writes are the whole server's, by every client and its own background work: PostgreSQL's WAL written, MySQL's fsyncs of InnoDB's files and the binary log, SQL Server's log flushes.
