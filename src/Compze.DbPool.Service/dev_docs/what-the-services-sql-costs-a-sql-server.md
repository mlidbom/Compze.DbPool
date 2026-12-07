# Finding expensive DbPool statements in SQL Server's plan cache

When a reservation or return times out on SQL Server, the service log identifies the request. The plan cache can show
which SQL statements used the most processor time and how long their slowest execution took. This query ranks
statements across the **whole instance** by total processor time. Identify the service's statements from the SQL text.

```sql
SET NOCOUNT ON;
SELECT TOP 25 COUNT(*) AS plans, SUM(qs.execution_count) AS runs,
       MAX(qs.max_elapsed_time) / 1000 AS slowest_ms, SUM(qs.total_elapsed_time) / NULLIF(SUM(qs.execution_count), 0) / 1000 AS mean_ms,
       MAX(qs.max_worker_time) / 1000 AS most_processor_ms, SUM(qs.total_worker_time) / 1000 AS processor_ms, MAX(qs.last_execution_time) AS last_run,
       LEFT(MIN(SUBSTRING(st.text, qs.statement_start_offset / 2 + 1, 200)), 200) AS statement
FROM sys.dm_exec_query_stats qs CROSS APPLY sys.dm_exec_sql_text(qs.sql_handle) st
GROUP BY qs.query_hash
ORDER BY SUM(qs.total_worker_time) DESC;
```

Grouping by `query_hash` combines executions of the same query shape from different cached plans. The counters cover
each plan's lifetime. To isolate one test run, compare the counters before and after it and check each plan's
`creation_time`. Use `sys.dm_exec_text_query_plan(plan_handle, statement_start_offset, statement_end_offset)` to
inspect a particular plan. [SQL Server measurement command](../../../DevScripts/Functions/C-Measure-SqlServerCost.ps1)

## Why the service materializes the lock holders

Under two test suites on December 5, 2026, a plan compiled on a quiet instance scanned `sys.dm_tran_locks` once for
each user session. One lookup took up to 45 seconds elapsed and 19 seconds of SQL Server processor time. A pool
waiting 30 seconds for its database's catalog check could time out on this lookup alone.

The service gathers the distinct lock holders into a table variable before matching them to sessions. It rechecks a
session before ending it. Since 0.22.0-alpha a client that resets its sessions before a normal return spares the
service this lookup altogether. Older clients, disconnected pools and databases recovered from a previous ownership
still need it. [SQL implementation](../_private/Engines/ServedMsSqlInstance.cs) · [Regression specification](../../../test/Compze.DbPool.Service.InternalSpecifications/Resets/A_database_with_tables_a_pool_of_an_older_client_returned_while_a_session_stayed_connected_to_it.cs) · [Release history](../../../CHANGELOG.md)
