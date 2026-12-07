# When DbPool keeps, resets and clears driver pools

A process can reuse a physical SQL session when it borrows the same database again. This saves logins and, on
PostgreSQL on Windows, starting a server process. A session can also retain locks or prepared statements from its last
borrower. DbPool resets used sessions before returning the database, and bounds how many databases each process stays
connected to. [DbPool changelog](../../../CHANGELOG.md)

## The borrowing process

| Driver | Databases kept per process, in order of most recent return | What a later borrower needs |
|---|---:|---|
| SqlClient | 16 | Running a statement on the reopened connection delivers the driver's reset. A pooled connection closed after a SQL `BEGIN TRANSACTION` can still hold locks until then. |
| Npgsql | 64 | The client unprepares statements on return. A plan for a table a later borrower recreates with different columns can fail. The client also checks kept sessions on the next reservation because another borrower can have ended them. |
| MySqlConnector | 64 | The driver resets a pooled session when it hands it out again. The borrower can reuse the connection after the database has been emptied. |

`DriverPoolsOfLentDatabases` tracks which physical sessions each driver pool handed out. Before return it reopens
connections and holds them long enough to reach each session used since the last reset. The driver's maximum pool size
bounds that search even if the driver discarded a session. Evicting a database from the list clears its driver pools.
Idle sessions can also be pruned earlier. For borrower connections the PostgreSQL and MySQL defaults here are five
and three minutes respectively, down to zero. [Client implementation](../../Compze.DbPool.ServiceClient/_internal/DriverPoolsOfLentDatabases.cs) · [Driver probes](../../../dev_docs/Misc-Exploration)

The service prefers a matching database the process kept, waiting up to one second if one is being checked, emptied or
reset to the requested schema. An ordinary return from a client that resets its sessions lets the service skip looking
for sessions that still hold locks. It still checks when taking back a disconnected pool, resetting databases from an
earlier ownership, or serving clients that give no such guarantee. [SQL Server lock checks](../../Compze.DbPool.Service/dev_docs/what-the-services-sql-costs-a-sql-server.md)

## The service's own sessions

Since 0.25.0-alpha, SQL Server and MySQL use pooled master connections for work in a lent database. The service
switches into the database and back out before returning the session to the driver. MySqlConnector can otherwise
leave the session idle in the borrowed database until its next use. PostgreSQL sessions are tied to one database,
so the service keeps a driver pool per database, identified by `Compze.DbPool.Service`. It checks a session before
using it, replaces one the borrower ended, and clears its pool before trying to drop a retired database.
[SQL Server and MySQL](../../Compze.DbPool.Service/_private/Engines/ServedSqlInstanceWhoseSessionsSwitchDatabases.cs) · [PostgreSQL](../../Compze.DbPool.Service/_private/Engines/ServedPgSqlInstance.cs)

## Measurements behind the defaults

These comparisons used Compze's suite against threadripper's servers on December 6–7, 2026. Each row describes its
own comparison. Session counts were more repeatable than elapsed time.

| Decision | Measured effect |
|---|---|
| Keep 16 returned SQL Server databases | One run each way took logins from 4,733 to 2,960. In a separate two-round comparison, 16 and 64 both averaged 2,643 logins. |
| Reset before return and skip the ordinary service lock check | One SQL Server run removed 3,123 lock searches that had cost 82 seconds of server processor time. |
| Keep 64 returned PostgreSQL and MySQL databases | Across two interleaved rounds, keeping none, 16 and 64 started 6,559, 5,221 and 4,917 PostgreSQL sessions, and 6,517, 4,947 and 4,820 MySQL connections. Sampled peaks rose from 89 to 347 and 99 to 338 respectively. A separate comparison found less than 1% difference in starts between 64 and 256. |
| Wait up to one second for a database the process keeps | About nine in ten reservations that waited got such a database. Against a client that expressed no preference, PostgreSQL started 3% fewer sessions and used 5% less server processor time. MySQL started 2% fewer connections. |
| Keep the service's idle PostgreSQL sessions for five minutes | Starting a session for each step, keeping it for ten seconds and keeping it for five minutes averaged 2,157, 185 and 65 service sessions per run. Both pooled variants reduced processor time. The two rounds did not distinguish their elapsed times reliably. |

The higher peak matters on shared servers. At the measured 7 MB of private memory per PostgreSQL backend on Windows,
350 connections represent about 2.5 GB. DbPool CI allows 2,000 connections on PostgreSQL and MySQL.
[CI settings](../../../.github/workflows/build-and-test.yml) · [Service comparison](https://github.com/mlidbom/Compze.DbPool/commit/e65084c2062b8dea478a1ef0cb06489d4f4888a6)

A further reduction came from Compze.Sql.Common 0.16.0-alpha. Compze's process locks, type-id interner write lock and
schema-creation lock each use a driver pool with a distinct application name. Those names let a measurement attribute
sessions to each kind of lock. In Compze's suite this reduced PostgreSQL starts from about 2,790 to 570 and SQL Server
logins from about 2,670 to 520. [Compze.Sql.Common changelog](https://github.com/mlidbom/Compze/blob/230cf5f6feb12bd44f5d0897be7976b5e3029c0f/src/Compze.Sql.Common/CHANGELOG.md)

To compare checkouts, `C-Measure-CompzeOnThreadripper` interleaves rounds and reports their means. For SQL Server,
`C-Measure-SqlServerCost` also counts lock searches. [Measurement commands](../../../DevScripts/Functions)
