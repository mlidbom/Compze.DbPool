# What the service's SQL costs a SQL Server, from its plan cache

When the service is slow on SQL Server and its log says nothing, SQL Server's plan cache tells, for each statement it
kept a plan of, how often it ran, how long its slowest run took, and the processor time it used:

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

The service names each database in its SQL, so each database has plans of its own: grouping by `query_hash` adds them up.
Each plan's `creation_time` says when SQL Server planned it, and `sys.dm_exec_text_query_plan(plan_handle,
statement_start_offset, statement_end_offset)` gives the plan itself. The figures cover each plan's life since it was
planned, not a moment: a plan kept for hours mixes quiet runs with busy ones.

## The 2026-12-05 case

Five of Compze's tests failed at their teardown on threadripper, their pools' returns refused after 30 seconds, and two
more timed out in SQL that needed no thread-pool thread. The service's log held nothing but its tallies. The plan cache
showed the service's search for the sessions holding locks in a returned database first, at 12,000 seconds of processor
time: 1,705 runs past its gate, 10 seconds each on average, 45 at worst. Each database's plan, kept from the service's
start, when the instance held few locks, listed every lock of the instance once for each of its user sessions; the plans
SQL Server made later, under load, listed them once. With Compze's gate and the tooling's specifications on the server,
the searches made up most of the 15 to 25 processors SQL Server kept busy (machine-stalls, `at 18:59 --machine
192.168.0.11`). The fix lists the locks into a table first; the specification
`Resets.A_database_with_tables_its_pool_returned_while_a_session_stayed_connected_to_it` reproduces the kept plan on a
quiet server, where its return took 10.4 seconds before the fix.

A join of SQL Server's dynamic management views, such as `sys.dm_tran_locks` with `sys.dm_exec_sessions`, is a hazard of
its own: SQL Server plans it for the rows the views had when it planned, as their estimates in the kept plans showed, so a
plan made while the instance is quiet can repeat a scan of the large one for each row of the other.
