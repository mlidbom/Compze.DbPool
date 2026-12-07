# What DbPool's clearing of connection pools is for, and what it costs

## Since 0.25.0-alpha: the DbPool service works in a database on a pooled session

**Each step of the service's work in a database, checking the tables of a returned one, emptying it, setting it up and
resetting it, opened a session of its own on PostgreSQL and MySQL. Now none does.** On SQL Server and MySQL the service
works on a pooled session to the master database, switched into the database and back out
(`ServedSqlInstanceWhoseSessionsSwitchDatabases`), as SQL Server's already did. A PostgreSQL session can't switch
databases, so the service keeps a driver pool of its own for each database it works in, which keeps an idle session there
for `HowLongTheServiceKeepsAnIdleSessionInADatabase`.

- **What needs the database to itself:** on PostgreSQL, the service's drop of a retired database, which closes the
  service's idle sessions in it first (`ServedPgSqlInstance.TryDropUnusedDatabaseAsync`). Nothing else the service does
  there does: emptying deletes rows, and a reset drops schemas, neither waiting for an idle session.
- **A borrower that ends every session in its database** ends the service's idle one too, as Compze's specifications of a
  lost session do (`ServerDatabaseSessions.EndEverySessionOn`). Npgsql hands an ended session out as it is, so the service
  checks the session it gets with a statement, about a round trip, and opens another when it had ended. Without it, the
  check of the returned database's tables failed and the service retired the database.
- **A session whose work fails leaves the pool,** as on SQL Server. On PostgreSQL it changes little: each failure retires
  the database, and the drop closes the service's sessions in it anyway.
- **A borrower counting the sessions in its PostgreSQL database** sees the service's idle one, which goes by the application
  name `Compze.DbPool.Service`.
- **MySqlConnector leaves a session that a statement switched into another database there while it sits idle in the pool,**
  until it resets the session as it hands it out again
  ([which-database-a-pooled-mysql-session-is-in-after-a-use.cs](../../../dev_docs/Misc-Exploration/which-database-a-pooled-mysql-session-is-in-after-a-use.cs)):
  the switch back out is a statement of its own.

**What it saved in Compze's suite: 43% of PostgreSQL's sessions and about 30% of its server's processor time, and 43% of
MySQL's connections.** The service started 65 PostgreSQL sessions a run instead of about 2,160, as predicted (topic
fc52939e4eb94b79b2391f3f05627098). PostgreSQL's run time fell by 5 to 11%; on MySQL, whose server serves a connection on a
thread, neither its processor time nor the run time moved measurably.

| | PostgreSQL 0.24.1 | kept: 10 s | kept: 5 min | MySQL 0.24.1 | kept: 10 s | kept: 5 min |
|---|---:|---:|---:|---:|---:|---:|
| The run's tests, `Elapsed` | 134 s | 119 s, −11% | 127 s, −5% | 144 s | 143 s | 115 s |
| Sessions started | 4,884 | 2,904, −41% | 2,808, −43% | 4,871 | 2,787, −43% | 2,778, −43% |
| Of them, the DbPool service's | 2,157 | 185 | 65 | | | |
| The server's processor time | 847 s | 579 s, −32% | 612 s, −28% | 150 s | 142 s | 149 s |
| Most clients at once | 283 | 303 | 295 | 249 | 272 | 259 |

- **How long the service keeps an idle session in a database:** five minutes, Npgsql's own default. The service started
  120 fewer sessions a run with it than with ten seconds; the server's processor time and the run time told the two apart
  by nothing measurable.
  In the second round, the warm one, both used 33% less processor time than 0.24.1's and ran 10% faster. It holds at most
  one idle session in each database of its pool, 100 by default: about 700 MB of the server's memory on Windows at worst.
- **How rough:** two rounds. The first was each service's first run, creating its databases. In it the five-minute
  variant wrote three times the WAL of the others and used 108 s more processor time than in the second round, for no
  reason found; the ten-second variant's figures moved less. MySQL's first round took 171 s with 0.24.1 and with ten
  seconds, 116 s with five minutes, and every run of its second round 115 s. No other run used the PostgreSQL and MySQL
  servers meanwhile: each measurement shows the other server idle.

**Where PostgreSQL's other sessions come from,** in the second round with five minutes, by the application each session
named, and for one naming none, whether a statement it was seen running took, recorded or released a process lock
(Compze's `C-Measure-DatabaseServerConnections`, changed for this on Compze's branch `dbpool-own-sessions-measurement`):

| Started by | Sessions | Server processor-s |
|---|---:|---:|
| Compze's type id interner, `Compze type id interner`: its pool of its own in each database, and an unpooled session for each write, holding its write lock, which name the same application | 1,356 | 158 |
| Compze's process locks, `DatabaseServerProcessLocks`: an unpooled session for each lock taken, and for each look at a lock's holder | 1,137 | 157 |
| Compze's schema creation lock, `Compze schema creation`, unpooled | 89 | 24 |
| The test processes' connections from their driver pools, and DbPool's client's, naming no application | 167 | 24 |
| The DbPool service | 50 | 58 |
| Others, and sessions too short-lived to be seen | 34 | 3 |

PostgreSQL's autovacuum workers started 551 processes besides, using 48 s. The figures of the 2,794 sessions the server
counted: [own-sessions-measurements-2026-12-07](own-sessions-measurements-2026-12-07).

**Measured, roughly, on 2026-12-07:** Compze's whole suite, `C-Test -All -NoBuild -Combinations 'PgSql:Microsoft:NamedPipes'`
and `'MySql:Microsoft:NamedPipes'`, Compze's main `007caea50` on DbPool 0.24.1-alpha's packages, on threadripper, under
`C-Measure-DatabaseServerConnections -CountServerWork`, through `C-Measure-CompzeOnThreadripper`, threadripper's turn held
alone. Three services ran throughout, each a pool of its own at a port of its own, started by `C-Start-DbPoolService
-PoolName`: one of 0.24.1-alpha's commit, and two of this change, `-KeepAnIdleSessionInADatabase 10` and `300`. Before each
measurement the test processes' `runtimeconfig.json` files were pointed at the measured variant's service. Each passed
its 3,359 or 3,360 tests.

## Since 0.24.0-alpha: the service lends a process the databases it keeps connections to

**A pool's reservation names the databases whose idle connections its process keeps, and the service lends a ready one of
those with the tables asked for first. When none is ready but one is on its way back to ready with them, the reservation
waits for it, up to a second, before it is lent another.** In Compze's suite it saved little: 3% of PostgreSQL's sessions and
5% of its server's processor time, 2% of MySQL's connections. Most of what is left isn't the test processes' pooled
connections (topic 56a1d6d33f0c449fa92a9580d8a4fd27, Magnus: "The only connections a client can reuse are those it has").

- **The preference works:** with the change, 86% to 92% of the reservations went to a process that kept connections to the
  database, by the service's lending tally. How many did before can't be told: an older client names no database.
- **Why it saved so little, as far as I can tell:** under `C-Test`, a few test processes make most of the reservations,
  Compze.Tests.Integration the most by far, and the service's old choice, the ready database reserved last, was mostly the
  process's own already. A run of many small processes, as NCrunch's, may gain more. Unmeasured.
- **What starts the sessions left:** the service itself, about 2,200 of PostgreSQL's ~5,000 a run, an unpooled session to
  check the tables of each returned database and another to empty it (topic fc52939e4eb94b79b2391f3f05627098). The rest
  weren't broken down; Compze's session-scoped locks open an unpooled session each.
- **The wait:** with a second, a quarter of PostgreSQL's reservations waited and an eighth of MySQL's, and 9 in 10 of those
  were lent a database their process kept: a reset of a returned database mostly ends within the second. With 100 ms, about
  a tenth waited, and 4 in 10 of those were lent another.

**Measured, roughly, on 2026-12-06:** Compze's whole suite, `C-Test -All -NoBuild -Combinations 'PgSql:Microsoft:NamedPipes'`
and `'MySql:Microsoft:NamedPipes'`, on threadripper, under `C-Measure-DatabaseServerConnections -CountServerWork`, through
`C-Measure-CompzeOnThreadripper`. Every run reserved from one service built from this change, of a pool of its own
(`C-Start-DbPoolService -PoolName -WaitForADatabaseItsProcessKeeps`), restarted with the wait of each run before it: "before"
is Compze on DbPool 0.23.0-alpha, whose client names no database, which that service lends as 0.23.0-alpha's did. "After" is
the same Compze commit on this change, packed. Two rounds, each in its own order, threadripper's turn held alone, and no
other run against its servers; the figures are their means.

| | PostgreSQL before | wait: none | 100 ms | 1 s | MySQL before | wait: none | 100 ms | 1 s |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| The run's tests, `Elapsed` | 147 s | 167 s | 144 s | 146 s | 114 s | 143 s | 119 s | 118 s |
| Sessions started | 5,120 | 5,104 | 5,049 | 4,954, −3% | 5,065 | 5,043 | 5,007 | 4,945, −2% |
| The server's processor time | 885 s | 882 s | 870 s | 838 s, −5% | 162 s | 167 s | 167 s | 164 s |

- **How rough:** two rounds. On each server one of the two runs of "wait: none" took 45 to 60 s longer than the other, 196 s
  against 137 s and 165 s against 121 s, while its sessions and processor time didn't move, so the run times tell nothing
  at this size. The 1 s wait's 3% and 5% were
  each round's too; the other differences are within what the same checkout varied from round to round.
- **During a MySQL run,** the restarted service was still resetting its PostgreSQL databases: 350 to 560 PostgreSQL processes
  and 55 to 80 s of its processor time in each run, alike in every variant.

**SQL Server keeps 16 databases' connections, as measured in the same way, `'MsSql:Microsoft:NamedPipes'`, with this change
and the 1 s wait, against the same change packed with 64:** both started 2,643 logins a run, the mean of two rounds. 64 used
160 s of the server's processor time against 16's 173 s, and ran in 88 s against 92 s, but it ran last in both rounds, after
the same service restart, so that may be the order: with no fewer logins, there's nothing for 64 to have saved.

## Since 0.23.0-alpha: PostgreSQL and MySQL keep their connections too

**A process keeps its idle connections to the 64 PostgreSQL and MySQL databases it returned last, as it keeps SQL Server's 16,
reset before each return.** Their servers' limits of connections are raised to 2,000, on Magnus's servers and in DbPool's and
Compze's CI (topic e652076f08d64d188fd6c5162b238b05: "raise the limits rather than design around the defaults").

- **The reset at return now reaches every session the pool used.** It stopped at the first session it had never seen, taking
  it for "the driver has no idle session left". That isn't so when the server ended an idle session: SqlClient and
  MySqlConnector replace it with a new session as they come to it, before handing out the idle sessions after it, and Npgsql
  hands it out as it is, failing its first statement and clearing its pool
  ([what-a-driver-does-with-a-pooled-session-the-server-ended.cs](../../../dev_docs/Misc-Exploration/what-a-driver-does-with-a-pooled-session-the-server-ended.cs),
  [what-sqlclient-does-with-a-pooled-session-the-server-ended.cs](../../../dev_docs/Misc-Exploration/what-sqlclient-does-with-a-pooled-session-the-server-ended.cs)).
  So it goes on until it has had back each session used since the last reset, or has opened one more connection than the
  sessions the pool may keep. A statement that fails as its session had ended counts as that session gone.
  `Sessions_left_holding_locks_in_the_drivers_pool_one_of_which_the_server_ended` failed on all three servers before.
- **Npgsql's kept sessions are checked as their database is lent to the process again.** In Compze's suite, a borrower that
  ends every session in its database (`ServerDatabaseSessions.EndEverySessionOn`) also ended other processes' kept sessions,
  and Npgsql handed the dead ones to their next borrower: two specifications failed with "An existing connection was
  forcibly closed by the remote host". `Driver.SessionsLeftOnceThoseKeptAreChecked` runs a statement on each kept session
  for Npgsql, about a round trip each; SqlClient checks a pooled connection as it hands it out, and MySqlConnector resets it.
- **A borrower's connections prune as the drivers do by default:** Npgsql after 5 minutes idle, MySqlConnector after 3, down to
  none, instead of what the service lends, one connection kept for good and the rest closed after 10 seconds (on MySQL, any
  connection older than 10 seconds, as it was closed). A consumer can't turn off the driver's reset of a pooled session
  (`No Reset On Close`, `Connection Reset`), which the reset at return relies on.

**Measured, roughly, on 2026-12-06:** Compze's whole suite on one combination each, `C-Test -All -NoBuild -Combinations
'PgSql:Microsoft:NamedPipes'` and `'MySql:Microsoft:NamedPipes'`, run on threadripper with
`C-Measure-DatabaseServerConnections -CountServerWork`, against its DbPool service 0.22.1-alpha and its PostgreSQL 18.7 and
MySQL 9.7 at 2,000 connections. Before: Compze's main, `8f0a954be`, on DbPool 0.22.1-alpha. After: the same, on this change
packed with each bound. The checkouts ran one after another, interleaved, each round in a different order, threadripper's
turn held alone, and no other run against its servers meanwhile. Two rounds each; the figures are their means.

Run 1, before and two bounds, 2026-12-06 18:07–18:32:

| | PostgreSQL before | kept: 16 | kept: 64 | MySQL before | kept: 16 | kept: 64 |
|---|---:|---:|---:|---:|---:|---:|
| The run's tests, `Elapsed` | 148 s | 133 s, −10% | 126 s, −15% | 107 s | 106 s, −1% | 98 s, −8% |
| Sessions started: PostgreSQL's in `pg_stat_database`, MySQL's `Connections` | 6,559 | 5,221, −20% | 4,917, −25% | 6,517 | 4,947, −24% | 4,820, −26% |
| The server's processor time | 963 s | 824 s, −14% | 832 s, −14% | 154 s | 145 s, −6% | 141 s, −8% |
| Of it, PostgreSQL's client backends | 843 s | 706 s, −16% | 700 s, −17% | | | |
| Most clients at once | 89 | 251 | 347 | 99 | 223 | 338 |

Run 2, the next step, 2026-12-06 18:36–19:02. The bound of 256 starts no fewer sessions than 64, as few processes return more
than 64 databases in a run, and its PostgreSQL runs were slower, so the steps stop at 64:

| | PostgreSQL, kept: 64 | kept: 256 | MySQL, kept: 64 | kept: 256 |
|---|---:|---:|---:|---:|
| The run's tests, `Elapsed` | 125 s | 130 s | 106 s | 103 s |
| Sessions started | 4,906 | 4,888 | 4,841 | 4,804 |
| The server's processor time | 837 s | 814 s | 138 s | 147 s |
| Most clients at once | 349 | 330 | 336 | 306 |

- **What a kept PostgreSQL session costs on Windows:** about 7 MB of the server's memory, by the private bytes of 202
  `postgres` processes on threadripper during a run: the 350 a run keeps at most are about 2.5 GB.

- **How rough:** two rounds of each. The same checkout's run time varied by up to 25% between rounds an hour apart (148 s and
  201 s for the same PostgreSQL run), so only differences within one interleaved round count, and the run times of the
  bounds tell apart by a few percent at best. Sessions started and processor time varied by 1 to 5%.
- **What keeping saved is limited by which database the service lends a process,** not by the bound: from 16 to 64 the
  sessions started fell by 6% more, and from 64 to 256 by none. The service lends the ready database reserved last, whichever process kept connections to
  it, and a process reuses its kept connections only when it is lent one of the databases it returned. What the sessions
  left were started for wasn't measured. Compze's process locks open unpooled connections, each a session of its own.

## Since 0.22.0-alpha: the client resets the sessions it keeps, and the service no longer looks for sessions holding locks

**A pool hands out connections, never a connection string, so every session in a database it returns is its own: before it
returns the database, it closes each connection still open, and has the server reset each SQL Server session it keeps.**
The DbPool service then needn't look for sessions holding locks in the database, which cost SQL Server about 26 ms of
processor time a look once kept sessions were in it: 82 s a Compze SQL Server run, in the measurement below.

- **Why the reset is needed:** closing a pooled SqlClient connection leaves its session to the driver as it was. A transaction
  begun in SQL stays open with its locks, and so does an application lock the session owns, until the driver hands the
  session out again and sends `sp_reset_connection` with its first command. A `SqlTransaction` is rolled back at the close.
  Measured in [what-closing-a-pooled-sql-server-connection-releases.cs](../../../dev_docs/Misc-Exploration/what-closing-a-pooled-sql-server-connection-releases.cs).
- **How the client reaches each session:** SqlClient's `ClientConnectionId` names a session for its life in the pool, and is
  there as a connection opens, without a round trip
  ([how-to-tell-a-kept-sql-server-session-from-a-new-one.cs](../../../dev_docs/Misc-Exploration/how-to-tell-a-kept-sql-server-session-from-a-new-one.cs)).
  `DriverPoolsOfLentDatabases` notes the sessions each driver pool hands out. Before a return, it opens connections from the
  pool, holding each, until it has had back each session used since the last reset, and runs `SELECT 1` on those. It stopped
  early at a session it never saw, taking it for "the driver has no idle one left", until 0.23.0-alpha, which goes on past it:
  see above. A session left clean costs no round trip.
- **What a reset costs:** about one round trip, 120 µs here against 118 µs for a statement with no reset, 471 µs against
  443 µs against threadripper
  ([what-resetting-a-kept-sql-server-session-costs.cs](../../../dev_docs/Misc-Exploration/what-resetting-a-kept-sql-server-session-costs.cs)).
- **PostgreSQL and MySQL** clear their pools at a return, as before, which ends the sessions: the same reset is there for
  them once they keep connections, as their servers' limits are raised.
- **When the service still looks:** for a pool of an older client, which handed out connection strings and so says nothing
  of its sessions (`OpenPool.ReturnsNoSessionHoldingLocks` false); for a pool taken back as the connection holding it open
  ended, as its process may still use the database; and for a database an earlier ownership left.

**Measured, roughly, on 2026-12-06:** one Compze run on SQL Server each way, `C-Test -All -NoBuild -Combinations
'MsSql:Microsoft:NamedPipes'` on Magnus's workstation, against threadripper's SQL Server 2025, with
`C-Measure-SqlServerCost`. Before: Compze's main, `43754ba8b`, on DbPool 0.21.0-alpha, against threadripper's service
0.21.0-alpha. After: Compze's branch `dbpool-hands-out-connections`, `7bb929ac8`, on this change packed as
0.22.0-alpha.dev1, against a service of this checkout on the workstation, `C-Start-DbPoolService -Port 7541`, which owns the
same SQL Server. Each passed its 3,344 tests.

| | Before | After |
|---|---:|---:|
| The run | 128 s | 121 s |
| SQL Server's logins, by its `Logins/sec` counter | 2,989 | 2,914 |
| SQL Server's processor time, `sqlservr`'s on threadripper | 1,111 s | 1,041 s, 70 s less |
| The service's looks for sessions holding locks, by `sys.dm_exec_query_stats` | 3,123, costing 82 s | none |

- **How rough:** one run each way. The counters are the whole server's: in a minute just before the second run, with no test
  running, `sqlservr` took 5 s of processor time on its own.
- **The processor time fell by about what the looks cost,** 70 s against 82 s; the resets cost too little to tell apart.
- **The logins stayed as they were:** a reset reuses a kept session, and logs in to none.

## Since 0.21.0-alpha: a process keeps its connections to the 16 SQL Server databases it returned last

**A process keeps its idle connections to the 16 SQL Server databases it returned last, and to no PostgreSQL or MySQL
database.** Its next borrower of one of those 16 reuses them instead of logging in anew. A password login to SQL Server 2025
costs the server about 200 ms of processor time (PBKDF2), and the sa login is what the DbPool service lends. A Windows
login from another machine to threadripper fails, as there is no domain, so the fix is to log in less, not more cheaply.
`DriverPoolsOfLentDatabases` in Compze.DbPool.ServiceClient keeps the databases, each provider's subclass says how many,
and a pool's return pushes the oldest out: their driver pools are cleared, after the pool creator's
`closeIdleConnectionsToEachDatabase`.

**The bound.** Per process, at most 16 returned SQL Server databases still have idle connections, each with what its last
borrower left idle; SqlClient also closes a connection idle for 4 to 8 minutes. Across the processes of a run, that times
the number of processes: NCrunch's 30 or so, with a few connections in each database, keep about 2,000, against SQL
Server's default limit of 32,767. PostgreSQL's default limit of 100 and MySQL's 151 leave no room for any fixed number: a
database one test returns may hold dozens of idle connections, and the next test may be lent another and open as many
again. Compze's 2bc7702a0 kept them on all three for 10 seconds of idleness, and CI's PostgreSQL and MySQL refused
connections (CI run 47356540473, reverted in f67b0d6b6). `After_a_process_returns_nineteen_server_databases_one_after_another`
specified the bound on each server, CI's at their default limits included: of the 19 databases a process returned, its
borrowers' connections stayed open to the last 16 on SQL Server, and to none on PostgreSQL and MySQL. Since 0.23.0-alpha,
`After_a_process_returns_three_more_server_databases_than_it_keeps_connections_to` specifies 16 and 64.

**What each clearing below became:**

| Clearing | Now | Why |
|---|---|---|
| Before a reset | Gone | The service resets the databases, on connections of its own, since the DbPool service. |
| After a failed reset | Kept, in the service: `ServedMsSqlInstance.InTheDatabaseAsync` clears its pooled master connections when one fails | The service's own pool. A borrower's SQL Server connection string now says `Pool Blocking Period=Never Block`, so a pool the process kept never fails its next borrower with an earlier failed login. |
| On return | When a database leaves the process's last 16 on SQL Server; as the pool returns it, before the service gets it back, on PostgreSQL and MySQL | What the clearing on return was for, bounding the connections a process keeps, `MinPoolSize = 1` having kept one to every database it borrowed, is now the bound of 16. |
| On a container's disposal | Compze's: kept for an application's own databases, and left to the pool for a database a test database pool lent | So it was in variant (d) below. Compze's `ServerDatabaseOrigin` tells which. |

**A previous borrower's idle connections don't hold up the service's reset of a returned database, nor its lending to
another process.** Each step of a reset, on SQL Server, where the process keeps them:

- **Ending the sessions that still hold locks in it** (`EndTheSessionsHoldingLocksInAsync`): an idle pooled connection holds
  no lock but the shared lock on the database that every session in it holds, which the look leaves out, so it stays.
- **Emptying a database lent with tables** (`EmptyAsync`): `DELETE` of each table's rows and `DBCC CHECKIDENT` take locks
  on the tables, which an idle connection holds none of.
- **Resetting one lent without tables** (`ResetDatabaseAsync`): dropping each object takes locks on the object alone. Turning
  read-committed snapshot isolation on is the one step that needs the database to itself, and only when the setting
  changes: the service creates every database with it on, so it changes only after a borrower turned it off. Then the
  reset ends the other sessions in the database (`WITH ROLLBACK IMMEDIATE`), the kept connection among them, and the
  driver gives the next borrower a new one. Before, the statement ran whether or not the setting was on, and with it off
  it waited for the idle connection: the next pool was refused after 30 seconds.
- **Dropping a database the service no longer needs** (`TryDropUnusedDatabaseAsync`) waits until no session is in it, and
  tries again later.

`A_database_whose_borrower_left_its_connection_in_the_drivers_pool` shows it on each server: the next pool is lent the
returned database, emptied, and on SQL Server its borrower gets the first borrower's connection. Its
`that_turned_read_committed_snapshot_isolation_off` shows the step that needs the database to itself, which failed with the
statement as it was. `A_database_returned_while_leaked_connections_use_it` shows an idle connection of another process,
one no driver pool keeps, left open through the reset and the next lending, on each server.

**Measured, roughly, on 2026-12-06:** one Compze run on SQL Server each way, `C-Test -All -NoBuild -Combinations
'MsSql:Microsoft:NamedPipes'` on Magnus's workstation, against threadripper's DbPool service 0.20.0-alpha and its SQL
Server 2025. Before: Compze's main, `577bf7237`, on DbPool 0.20.0-alpha. After: Compze's branch
`dbpool-keeps-connections-compze`, `b04edd431`, whose containers leave a lent database's pools to the DbPool, on this
change packed as 0.21.0-alpha.keep1. Each passed its 3,271 tests.

| | Before | After |
|---|---:|---:|
| The run | 171 s | 128 s |
| SQL Server's logins, by its `Logins/sec` counter | 4,733 | 2,960, 37% fewer |
| SQL Server's processor time, `sqlservr` in the machine stall recorder's samples | 1,600 s | 1,060 s, 34% less |
| The service's looks for sessions holding locks in a returned database, by `sys.dm_exec_query_stats` | 1,103, 1.9 ms each | 3,137, 26.5 ms each: 83 s |

- **How rough:** one run each way. The counters are the whole server's, and anything else threadripper's SQL Server did
  meanwhile counts too. The processor time is the mean of samples five seconds apart. The 43 s the run took less may be partly noise.
- **The logins fell by a third, not more.** Which logins remain wasn't measured. A process reuses a kept database's
  connections only when the service lends that process the same database again. And some connections are never pooled,
  such as those Compze's session-scoped locks open, each a login.
- **The looks cost 83 s of the server's processor time, about a sixth of what the logins saved.** A returned database
  now has its borrower's idle sessions in it, so the service lists every lock of the instance, `sys.dm_tran_locks`, to
  tell whether one of them holds a lock, at each check of a returned database and each reset. Before, the database was
  empty of sessions and the look stopped there. A return of a database lent with tables waits for its look, about 27 ms
  under this run.

## The investigation of 2026-12-03

Measured 2026-12-03 on threadripper, on the in-process DbPool of main `01a7b4784`, before the DbPool service. Branch
`dbpool-without-clearing-pools`; topic b3e212d79d1f48058cd44c9623f85b58.

**Of the four clearings, one is needed as it is, one is needed only for an application's own databases, and two can go.**
Without the two, and with idle connections pruned after 10 s instead of one kept in every pool for good, a full Compze run
on the three servers started 28% fewer PostgreSQL sessions, 38% fewer MySQL connections and 61% fewer SQL Server logins,
broke nothing but the specification that pins the clearing on return, and had more connections open at its peak: 99
instead of 55 on PostgreSQL, 101 instead of 61 on MySQL, 216 instead of 51 on SQL Server.

| Clearing | Verdict | Why |
|---|---|---|
| Before a reset (`ResetDatabase` begins by clearing the reserving process's pools) | Remove | Its reason went when the resets stopped dropping databases a server won't drop with sessions in them. Today it changes nothing: the clearing on return has already emptied the pools. |
| After a failed reset (the `catch` in `ResetDatabase`) | Keep, on SQL Server | SqlClient replays a failed login for 5 s to a minute: without the clearing, every SQL Server test failed in CI on 2026-02-28. |
| On return (`IDbPoolSqlLayer.Dispose`; on main, `DbPoolServiceLender.TakeBackEverythingLent`) | Remove, with idle connections pruned instead | It is the clearing that throws away the connections a process would reuse. Its leak is better bounded by pruning: `MinPoolSize = 1` was the leak. |
| On a container's disposal (`DatabaseServerConnectionPool.Dispose`) | Keep for an application's own databases, not for lent ones | It lets an application drop its own database once it has disposed what used it: removing it breaks `When_an_endpoint_releases_its_server_database` on all three servers. For a database the DbPool lent, the pool decides. |

### Why each clearing is there

From git history, commit messages and the code. Nothing written gives a reason that still holds for the clearing before a
reset.

- **Before a reset.** In 2016–2020 the pools reset a database by dropping and recreating it, and SQL Server and
  PostgreSQL refuse to drop a database with sessions in it, so the pool was cleared first (`f187a88d7`, `574a42548`,
  `47c1d5eba`). PostgreSQL's reset stopped dropping its database on 2020-07-08, dropping its schemas instead
  (`b63ceeda5`); SQL Server's had dropped objects since 2017 (`8db61fcc0`); MySQL still drops the database, which MySQL
  allows with idle sessions in it. The clearing stayed. On 2026-02-28, chasing SQL Server failures in CI, Magnus took it
  out of SQL Server's reset and put it back "as a test" ("Does this makes things more or less stable. Added as a test.",
  `e9b7ac9f3`), kept it as "Clear stale connections before DDL" (`f5c999a5f`), and copied it to PostgreSQL
  (`4936d7087`). No failure or measurement is recorded for it.
- **After a failed reset.** The same morning's verified cause (`af4d06837`: without it, "all MsSql CI build tests on
  github fail"): "The connection pool has cached the belief that this database does not exist." That is SqlClient's pool
  blocking period, documented by Microsoft: after a failed login, a pool fails every open for 5 s, then up to a minute,
  with the same exception. On a fresh server the reset fails because the database doesn't exist yet,
  `EnsureDatabaseExistsAndIsEmpty` creates it, and the test's first open then fails with the cached error unless the pool
  is cleared. PostgreSQL got the same code by analogy; Npgsql has no such blocking period, as far as I know.
- **On return.** 2026-12-02 (`406cf1ad7`, topic 899cd7d73aa24d15b137d04a10a60528): with `MinPoolSize = 1` each process kept
  a connection to every database it had borrowed, and two overlapping Cloyd runs reached PostgreSQL's 400.
- **On a container's disposal.** 2026-12-02 (`e5ebe14dd`), with its specification `When_an_endpoint_releases_its_server_database`
  (`2423f2e77`): an application that disposes an endpoint can drop and recreate its database. Its commit message says
  what, not why; experiment (b) below shows why.
- **The settings behind the leak.** `MinPoolSize = 1` (PostgreSQL) and `MinimumPoolSize = 1` (MySQL) date from
  2024-11-19 12:05 (`acba2802e`, "Improve connection string typing a bit"). Forty minutes earlier `e0ec4a9ec` ("Hopefully
  improve the situation with the number of connections in the pools") had set a minimum of 0; the typed rewrite made it 1
  with no word why, perhaps from Oracle's pool, then still in the code. MySQL's `ConnectionLifeTime = 10` is from the same
  two commits: it is a connection's whole age, not its idle time, so MySqlConnector closes any connection older than
  10 s as it is returned, however busy.
- **The DbPool lends the most recently used free database** (`DbPoolState.UnReserved`, `abab0bea6`, 2020-07-19) "by using
  data in the servers cache, the disk cache etc and by minimizing the number of connection pools". The clearings take
  the connection pool out of that.

### What a reset does to a warm connection

Probed directly against threadripper's three servers, each on a database of its own,
[what-a-dbpool-reset-does-to-a-warm-connection.cs](../../../dev_docs/Misc-Exploration/what-a-dbpool-reset-does-to-a-warm-connection.cs):

- **SQL Server:** the reset's `ALTER DATABASE … SET READ_COMMITTED_SNAPSHOT ON` doesn't wait for an idle session in the
  database when the option is already on, as it is for every pool database (created so). Setting it to the other value
  would wait until the session is gone. The warm session works after the reset.
- **PostgreSQL:** the reset drops every schema on a warm connection, and the warm connection works after it. A statement
  Npgsql prepared before the reset survives it; if the table it reads is recreated with other columns, its first
  execution fails with `0A000: cached plan must not change result type`, and Npgsql prepares it again for the next.
  Nothing in Compze's suite hit that.
- **MySQL:** the reset's `DROP DATABASE` and `CREATE DATABASE` on the master connection don't wait for an idle session in
  the database, and the session works in the new database afterwards.
- **The drivers reset a pooled session's state** as they hand it out again: Npgsql, MySqlConnector's
  `COM_RESET_CONNECTION`, SqlClient's `sp_reset_connection`.

### The experiments

Each a commit of its own, cumulative:

- **(a)** `cb95d607a`: no clearing before a reset. The clearing after a failed reset stays.
- **(b)** `01f2479c5`, `3cc154942`: (a), and no clearing on return, by DbPool or by a container's disposal.
- **(c)** `dbba49e64`: (b), with idle connections pruned instead of one kept for good: PostgreSQL `MinPoolSize = 0`,
  keeping its `ConnectionIdleLifetime = 10`; MySQL `MinimumPoolSize = 0` and `ConnectionIdleTimeout = 10` in place of
  `ConnectionLifeTime = 10`. SqlClient 6.1 prunes idle connections after 4 to 8 minutes and offers no setting for it.
- **(d)** `74d09dfcb`: (c), with the clearing on a container's disposal back for an application's own database, and not
  for a database a test database pool lends: `ServerDatabaseOrigin`.

Each ran `C-Test -All` on `PgSql`, `MySql` and `MsSql` with `Microsoft:SystemTextJson:AspNetCore`, built beforehand, on
threadripper with the machine to itself, under `C-Measure-DatabaseServerConnections -CountServerWork`. The baseline ran
twice, as a control. Its servers were local, and SQL Server's logins were Windows logins, threadripper setting no
connection string. Summaries: [pool-clearing-measurements-2026-12-03](pool-clearing-measurements-2026-12-03).

| Run | Breaks | PostgreSQL sessions | MySQL connections | SQL Server logins | Peak PostgreSQL / MySQL / SQL Server | PostgreSQL processor-s | MySQL processor-s | SQL Server processor-s |
|---|---|---:|---:|---:|---|---:|---:|---:|
| Baseline | nothing | 2,832 | 2,930 | 2,879 | 44 / 56 / 55 | 556, with 3,175 processes of the server's own | 310 | 297 |
| Baseline, again | the two unsteady ones below | 2,803 | 2,960 | 2,883 | 55 / 61 / 51 | 316 in client backends | 312 | 294 |
| (a) | an unsteady one below | 2,805 | 2,974 | 2,883 | 39 / 53 / 41 | 545, with 2,039 processes of the server's own | 296 | 278 |
| (b) | the pinning spec; the drop of an application's database, all three servers | 1,474 | 2,139 | 1,072 | 123 / 195 / 203 | 283, all processes | 310 | 288 |
| (c) | as (b) | 1,929 | 1,793 | 1,077 | 78 / 82 / 209 | 318, all processes | 297 | 281 |
| (d) | the pinning spec | 2,010 | 1,826 | 1,112 | 99 / 101 / 216 | 272 in client backends | 296 | 287 |

- **What breaks:**
  - **The pinning spec,** `After_a_pool_returns_a_server_database`, on all three servers in (b), (c) and (d): it
    specifies the clearing on return, and would be replaced by a specification of pruning.
  - **The drop of an application's own database,** `When_an_endpoint_releases_its_server_database`, on all three in (b)
    and (c): "database … is being accessed by other users" on PostgreSQL, "Cannot drop database … because it is currently
    in use" on SQL Server, and MySQL still listing the connections after 5 s. (d) fixes it.
  - **Unsteady on threadripper whatever the code,** and not counted against a variant: the same specification on
    PostgreSQL timed out in baseline-again, (a) and (d), as in both runs of 2026-12-02: its `DROP DATABASE` waits for a
    checkpoint of the whole cluster, and PostgreSQL's log shows checkpoints syncing 52,000 to 156,000 files and taking up
    to 9.5 minutes, past its 180 s. And `When_a_best_effort_handler_is_waiting_for_its_token` failed once on PostgreSQL
    in baseline-again: "Endpoint 'Receiver' is still retracting its address, 00:00:05 after forced stop".
- **Connections:** the counts are the servers' own counters, `pg_stat_database.sessions`, MySQL's `Connections` and SQL
  Server's logins, which miss none however short. The two baselines differ by 1%: a single run of a variant tells.
- **Peaks** are sampled every second; their medians in the samples tell more than their maxima: PostgreSQL 9 → 20, MySQL
  26 → 44, SQL Server 9 → 126 from the baseline to (d).
- **PostgreSQL's processor time:** on Windows every session is a process, and in (d) its client backends used 43 s less
  than the second baseline's, 14%, for 794 fewer sessions: about 55 ms each, near the 42 to 52 ms tooling measured a
  bare backend's own process to cost on threadripper with `lc_messages = 'C'`. The first two runs also counted 3,175 and 2,039 processes of the server's own
  that ended by 10:25 UTC and didn't recur in any later run, the baseline's second included: probably autovacuum workers
  going through the server's 407 databases, but not classified then. Only the later runs split PostgreSQL's
  time by kind of process, so the comparison is between the second baseline and (d).
- **MySQL and SQL Server's processor time doesn't move:** they serve a connection on a thread, and 1,100 to 1,800
  fewer connections cost them nothing measurable. On SQL Server that holds for Windows logins; on SQL Server 2025, which
  threadripper runs, a SQL password login hashes the password with PBKDF2, 100,000 iterations of SHA-512, and Microsoft
  documents its processor cost as most noticeable without connection pooling. Not measured here.
- **The whole machine's processor time** varied from 3,724 to 4,579 processor-s between runs, with no order by variant:
  the test processes' work drowns the servers' differences in a Compze run.

### What DbPool should do, and what it costs

- **Remove the clearing before a reset,** on all three servers. Costs nothing.
- **Keep the clearing after a failed reset on SQL Server.** On PostgreSQL and MySQL it runs only on that path and costs
  nothing either; removing it there is tidiness, not a saving.
- **Stop clearing on return, and on a container's disposal for a database a test database pool lent; prune idle
  connections instead:** (d). On main that means `DbPoolServiceLender.TakeBackEverythingLent`, the
  `DatabaseServerConnectionPool` of a lent database, and the connection strings the DbPool service lends, which still
  carry `MinPoolSize = 1`, and MySQL's `ConnectionLifeTime = 10`.
  - **Saves:** about a third of PostgreSQL's sessions, more where processes reuse a database more often: in the tooling's hub suite, tooling's
    stand-in of the same, which also took process locks' sessions from a pool, cut the sessions by 71%; MySQL's and SQL Server's connections; and on SQL
    Server 2025, a SQL password login for each.
  - **Costs:** nearly twice the connections open at a run's peak on PostgreSQL and MySQL, and four times on SQL Server,
    whose driver keeps idle connections for minutes. One Compze run stays far under 400, but two Cloyd runs at once,
    238 each with tooling's stand-in, would not fit PostgreSQL's 400; the tooling's full runs now take turns. A test may
    get a session an earlier test of the same process used on the same database, after the driver reset its state.
    `After_a_pool_returns_a_server_database` gives way to a specification that idle connections close within the pruning
    time.
  - **Work:** about ten files in Compze.Sql.Common, the three Compze.Sql packages and the DbPool server packages or the
    service, with their documentation, which says the DbPool clears pools before a reset (`CompzePgSqlConnectionString`,
    `CompzeMySqlConnectionString`).
- **Not done here:** keeping a process on the database it last used, which would raise the reuse further; taking process
  locks' sessions from a pool, which tooling's stand-in did and which is the largest share of PostgreSQL's sessions in the
  tooling's suites; and the DbPool service's own resets, which open an unpooled connection each
  (`ServedSqlInstance.NewUnpooledConnection`), so a login each. All three are done since: a process is lent the databases
  it keeps connections to first from 0.24.0-alpha, the service works on pooled sessions on every server by 0.25.0-alpha, and Compze's
  process locks take their sessions from a pool from its Sql packages of 2026-12-07 (Compze.Sql.Common 0.16.0-alpha).

### Repeating it

`C-Measure-DatabaseServerConnections -CountServerWork -Command "C-Test -All -NoBuild -Combinations 'PgSql:…','MySql:…','MsSql:…'"`
on threadripper, through `~/.claude/src/run-on-threadripper.ps1 -Alone`, with each variant checked out and built first.
`-CountServerWork` adds what the summaries above hold: the servers' counters of connections started, the peaks, the
processor time of the servers' processes read every few milliseconds from Windows' list of session 0's processes, and,
for PostgreSQL, each process's kind from `pg_stat_activity`.
