---
name: sql-server-2025-logins-cost-processor-time
description: "On SQL Server 2025 each SQL-authenticated login costs the server ~144 ms of processor time (PBKDF2), a Windows login 2.4 ms; it was two-thirds of SQL Server's processor time in Compze's MsSql suite (2026-12-08)"
metadata:
  node_type: memory
  type: project
  originSessionId: 19b7f73a-6003-48f9-a984-e8b90355a775
  modified: 2026-12-19T08:05:00.000Z
---

Measured on threadripper on 2026-12-08: SQL Server 2025 checks a SQL login's password with PBKDF2, 100,000 rounds of
SHA-512, at every login. One login with `sa` cost the server 144 ms of processor time on an idle threadripper; a
Windows-authentication login 2.4 ms.

- **In Compze's MsSql suite** (warm, one run each): 102 s, 556 logins, 383 s of SQL Server processor time with `sa`;
  95 s, 582 logins, 129 s with Windows authentication. Without the logins, SQL Server's load is close to MySQL's.
- **Not avoidable on the server:** a login given a version 2 (single-pass) hash cost the same, and SQL Server 2025
  converted it to PBKDF2 at its first login.
- **What DbPool did about it:** the service's `MicrosoftSqlWindowsAuthenticationOnThisMachine` lends a process on its own
  machine a connection with Windows authentication. `C-Set-TestDatabaseServerSettings` turns it on, and both of Magnus's
  machines have it since 2026-12-08. A process on another machine still logs in with the master connection string's
  login.

**How to apply:** when SQL Server looks expensive in a measurement, count its logins (`Logins/sec` in
`sys.dm_os_performance_counters`) before blaming its per-statement cost. `C-Measure-SqlServerCost` counts them.
