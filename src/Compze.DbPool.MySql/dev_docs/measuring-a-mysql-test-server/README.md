# Measuring a MySQL test server

These Windows tools measure server work directly. Run them with Python 3 and the MySQL command-line client.
`MYSQL_BIN` selects the directory containing `mysql.exe` and `mysqlbinlog.exe`. The default is the MySQL Server
9.7 installation. `MYSQL_MEASUREMENT_USER` and `MYSQL_MEASUREMENT_PASSWORD` select the login. A server argument is
a host or `host:port`.

| Tool | Use |
|---|---|
| `ddl_capacity.py <server> [workers] [seconds] [idle-connections] [--reset <method>]` | Compare complete uses per second, reset latency and server disk syncs using the same 15-table fixture. Creates and drops `dbpool_measurement_capacity_<n>`. |
| `fsyncs_per_operation.py <server>` | Count file operations by file kind and time each step in `dbpool_measurement_operations`, which it creates and drops. The aggregate includes operations besides syncs. |
| `file_operations_per_step.py <server>` | Distinguish syncs from other operations using Performance Schema wait history. Run on a private server because it changes instrumentation, clears wait history and recreates its measurement database. |
| `observe_mysql.py <server> <folder>` | Sample statements, waits, connections and resets while a workload runs. Requires `psutil`. Create `<folder>/stop` to finish and write `summary.txt`. |
| `binlog_resets.py <binlog-file> ...` | Read existing binary logs and group database drops and table creation by test run. |
| `private_server.py start <MySQL-folder> <port> <folder> [my.ini]` | Start a loopback-only server in its own data directory. Connect to `127.0.0.1:<port>`. Stop it with `private_server.py stop <MySQL-folder> <port>`. |

To compare rebuilding a database with keeping its tables, use the same quiet test server and worker count for each
run. The fixture models the size of a Compze test schema in November 2026. Each worker creates any missing tables and
commits five writes per use. These are synthetic workloads.

```powershell
python ddl_capacity.py 127.0.0.1:3399 16 30 --reset drop-database
python ddl_capacity.py 127.0.0.1:3399 16 30 --reset delete
python ddl_capacity.py 127.0.0.1:3399 16 30 --reset delete-and-restart-counters
```

The November suite measurements used `suite_run.py` and `suite_by_engine.py`. The last revision before the
server providers switched to borrowing from a DbPool service still contains both runners, the four-part test
combinations and the per-process connection strings they selected. [Compze before service-based reservations](https://github.com/mlidbom/Compze/commit/460464d593052a68a41d6a3e50902719ddc69ffb)

[Why schema reuse matters on MySQL](../why-resets-take-seconds-on-mysql.md)
