---
name: sql-server-keeps-plans-compiled-on-empty-tables
description: "SQL Server compiles a statement's plan while a lent database's tables are nearly empty and keeps it as they grow; a scan per row can result, and only in some runs, depending on which database DbPool lent"
metadata:
  node_type: memory
  type: project
  originSessionId: 19b7f73a-6003-48f9-a984-e8b90355a775
  modified: 2026-12-19T08:05:00.000Z
---

A test's database starts with empty tables, and SQL Server compiles each statement the first time it runs there and keeps
that plan. On 2026-12-16 Compze's outbox numbering, `UPDATE … FROM OPENJSON(…)`, had been compiled as a clustered scan for
each row of the JSON: on threadripper a round of 500 took 1.4 s. Whether a run got that plan depended on which database
DbPool lent it, so the same fact measured 384 and 489 tevents a second in two runs. Compze fixed it with `FORCESEEK` and
index hints (Compze.Tessaging.MicrosoftSql 0.11.0-alpha).

**Why:** a plan that is cheapest on an empty table can cost a scan per row later, and DbPool's lending makes it vary
between runs, which looks like DbPool or the server being slow.

**How to apply:** when a consumer's SQL Server statement is slow, or slow only in some runs, look at the cached plan
(`sys.dm_exec_query_stats` with `sys.dm_exec_text_query_plan`) before suspecting DbPool.
