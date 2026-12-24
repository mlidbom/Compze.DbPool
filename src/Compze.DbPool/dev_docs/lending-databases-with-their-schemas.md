# How DbPool lends a database with its schema

Since Compze.DbPool.Service 0.4.0-alpha, a reservation can ask for its tables already set up. Tests using the same
schema can then share the cost of creating it. Each borrower starts with empty tables. [Service changelog](../../Compze.DbPool.Service/CHANGELOG.md)

## What the borrower declares

Call `IDbPool.DeclareSchema(reservationName, statements)` before opening the first connection through
`IDbPool.GetDatabase(reservationName)` or sharing the reservation with another process. Several components can contribute.
The pool keeps each distinct statement once, in declaration order. Repeating a declaration after reservation works if
every statement was already declared. Adding a statement then throws. [IDbPool](../IDbPool.cs)

Compze's SQL testing packages use `TestDatabaseSchemas.CreatedByPool` by default. They collect the statements before
reserving and number an endpoint's tables within its test database so different endpoint names can use the same schema.
Tests that exercise production schema creation use `TestDatabaseSchemas.CreatedByUsers`. They reserve a database
without declaring a schema and create their own tables.

## How the service lends and takes it back

1. The service hashes the ordered statements with SHA-256. It lends a ready database with that hash, preferring one
   the borrowing process keeps connections to. It can wait up to a second for such a database to become ready.
2. On a miss, the service prepares a database for the reservation: it sets up a ready empty database, creates one if the
   pool has room, or resets a ready database with another schema. If none is available, the request waits. Before it
   starts a preparation, it looks for one already under way that the reservation can
   [take over](#why-a-reservation-takes-over-a-preparation).
3. After setup the service reads that database's catalog. Even databases built from identical statements can have
   different catalog entries, such as SQL Server's generated constraint names. On return the service compares each
   database with its own catalog. A difference fails the pool's disposal with the reservation and the changes. The
   service resets that database to no tables.
4. A successful return waits for the catalog check. The service empties the tables in the background before lending
   the database again. A database lent without a schema gets a full reset. The service keeps reservations, schema
   hashes and catalogs in memory. When it takes ownership again, it resets the pool databases it finds.

[Reservation selection](../../Compze.DbPool.Service/_private/Instances/OwnedSqlInstance.Work.cs) · [Setup and return](../../Compze.DbPool.Service/_private/Instances/OwnedSqlInstance.cs) · [Ownership](../../Compze.DbPool.Service/_private/Instances/Ownership.cs)

## Why a reservation takes over a preparation

While the service prepares a database for a reservation, another pool often returns one with the same schema, and the
reservation is lent that one. The preparation goes on. Through 0.44.0-alpha nobody waited for it any longer, and the next
reservation that found none ready started one more.

On December 24, 2026, that slowed a workstation's MySQL to a crawl. In one minute the service started 75 preparations and
lent 106 databases, all of them ready already. When it refused a reservation after 30 seconds, 54 preparations were under
way, with at most 19 pools open. Single `CREATE TABLE` statements took up to 6.5 seconds, also those of the tests.

Now a reservation that finds none ready takes over a preparation that no reservation waits for, when it gives the same
schema and commit durability: the one started first. It is lent that database once it is prepared, unless a ready one comes
first. If the preparation fails, the reservation gets another. So the service never prepares more databases of a schema at
once than reservations have waited for at once. There is no fixed limit on preparations: a trial with four at once
[made 50 cases time out](../../Compze.DbPool.MySql/dev_docs/why-resets-take-seconds-on-mysql.md#why-the-service-keeps-the-tables).

The service's log tells each minute how many databases it lent once they were prepared, how many preparations it started,
and how many were taken over. [OwnedSqlInstance.TryTakeOverAPreparation](../../Compze.DbPool.Service/_private/Instances/OwnedSqlInstance.cs)

### Measuring it

On December 24, 2026, we ran the service of 0.43.0-alpha and the changed one in turn against MySQL 9.7 on threadripper,
whose commits don't wait for the disk. Two processes with ten pools each reserved databases for 35 seconds, held each for
0.3 seconds on average, and returned it. Nine in ten declared one of three schemas, each of which one database had at the
start. The rest created three tables of their own. Other sessions created and dropped tables all the time, to keep the
server busy. Each load ran as five pairs, with the order alternating. The table gives the median of the five runs, and
the range:

| | 20 tables a schema, 120 other sessions | | 60 tables a schema, 20 other sessions | |
|---|---|---|---|---|
| | **0.43.0-alpha** | **Taking over** | **0.43.0-alpha** | **Taking over** |
| Preparations started for the schemas | 62 (41–69) | 39 (38–41) | 90 (56–109) | 31 (30–40) |
| Most under way at once | 34 (19–43) | 13 (13–16) | 70 (38–90) | 13 (10–18) |
| Median wait for a database, s | 2.4 (0.1–4.7) | 0.7 (0.5–1.0) | 1.1 (0.7–3.6) | 0.5 (0.1–1.0) |
| 95th percentile of the waits, s | 10.7 (2.5–12.0) | 3.9 (3.1–4.5) | 7.8 (7.3–21.9) | 11.5 (3.5–17.8) |
| Longest wait, s | 11.2 (4.6–29.3) | 6.8 (5.4–9.2) | 13.3 (7.4–22.5) | 11.7 (7.4–18.3) |
| Reservations lent a database with a schema | 116 (49–193) | 132 (115–178) | 166 (90–191) | 174 (143–407) |
| A test's own `CREATE TABLE`, 95th percentile, s | 1.9 (1.6–3.0) | 2.4 (1.1–2.7) | 1.4 (1.1–1.7) | 0.6 (0.3–0.7) |

- **Taking over started fewer preparations in all ten pairs,** and the server had fewer to work on at once.
- **It helps most when the preparations are most of the server's load,** as in the second load and on the workstation. There
  the median wait was shorter in all five pairs, and the tests' own `CREATE TABLE` statements took less than half as long at
  the 95th percentile. In the first load, where the other sessions kept the server busy either way, those took no less.
- **In the second load, the 95th percentile of the waits rose:** its median over the five runs went from 7.8 to 11.5
  seconds. Within the pairs it fell in four, and rose in one, from 7.3 to 17.4 seconds, where the longest wait rose from 7.4
  to 18.2. We don't know why: the measurement kept no single waits to look into.
- **In two pairs of the first load, the median and the longest wait were longer than without it.** The surplus preparations
  of 0.43.0-alpha end as ready databases, which later reservations are lent at once, when the server can keep up with them.
  That is our likely explanation, which we didn't test.
- **Runs of the same service differed a lot,** as the ranges show, so compare the rows, not single figures.
- **No reservation was refused in any run,** so these runs don't show whether taking over prevents refusals.

## Why emptying differs by engine

| Engine | Emptying a database lent with a schema | Measurement behind the choice |
|---|---|---|
| PostgreSQL | Truncate tables found to exceed 1 MiB together with tables referencing them. Delete the remaining rows and reset sequences with `setval`. | Checking ten small tables added 3.8 ms. An index on a tiny heap can escape the check until its size estimate catches up. [How the service chooses](#which-postgresql-tables-to-truncate) |
| SQL Server | Delete rows and reseed used identity columns with `DBCC CHECKIDENT`. | In a 15-table fixture, deleting and reseeding sustained about 1,500 database uses/s. Dropping and recreating objects sustained 68–73. |
| MySQL | Delete rows with foreign-key checks temporarily disabled so self-references can be emptied. The `AUTO_INCREMENT` counters continue. | Restarting four counters with `ALTER TABLE` added 17 disk syncs per reuse. Deleting alone sustained 38–55 uses/s, against 15–16 with the counters restarted. |

On December 5, 2026, two alternating runs per service on threadripper used the same Compze checkout and 8,854 tests
across PostgreSQL, MySQL and SQL Server. Rebuilding the schemas took 800 and 814 seconds. Lending them ready took
390 and 426 seconds. SQL Server processor time fell from 1,071–1,098 to 176–219 seconds, and MySQL disk syncs from
302–307 thousand to about 79 thousand. PostgreSQL wrote less than half the WAL and used similar processor time.
One rebuilding run had three test failures. Both schema-lending runs passed. These runs measured on-demand setup;
they gave no separate estimate of the time that preparing spare schemas ahead of demand could save. [Measured runs](https://github.com/mlidbom/Compze.DbPool/commit/26926708b590f88b2f5732f2a47aa6122772a3f0)

## Which PostgreSQL tables to truncate

In the original ten-table fixture, `DELETE` and `setval` took 2.5–4.5 ms against 99–189 ms for
`TRUNCATE … RESTART IDENTITY`. But deleting rows can leave even an empty table with megabytes of heap or index
files. The next borrower pays for scanning those pages. Truncating replaces the files while keeping the table.

[ServedPgSqlInstance.SelectTheTables](../../Compze.DbPool.Service/_private/Engines/ServedPgSqlInstance.cs) checks
sizes in the query that already lists the tables. When the heap, the TOAST heap or the estimate for an index reaches
64 KiB, it checks the [total size](https://www.postgresql.org/docs/18/functions-admin.html#FUNCTIONS-ADMIN-DBOBJECT)
with `pg_total_relation_size`, including indexes and TOAST. For a total above 1 MiB the service issues one
[`TRUNCATE`](https://www.postgresql.org/docs/18/sql-truncate.html) covering all such tables and all tables referencing
them, directly or indirectly. It runs `DELETE` only on the rest, in foreign-key order. The catalog check ignores file
identifiers, so replacing files leaves the declared schema intact.

The heap sizes come from the files. Index sizes in [`pg_class.relpages`](https://www.postgresql.org/docs/18/catalog-pg-class.html)
are estimates. With two tiny heaps, an oversized index can go unnoticed until `VACUUM` or `ANALYZE` updates its estimate.
A table with many small indexes can also exceed 1 MiB without any one file reaching 64 KiB.

### Measuring the trade-off

On 2026-12-20 we timed statements in `psql` from the workstation to PostgreSQL 18.7 on threadripper (Windows,
`synchronous_commit = on`, `wal_sync_method = open_datasync`). Times include the round trip.

- **Ordinary return.** Listing ten one-row tables with integer primary keys and a text column took 0.73 ms before
  and 4.49 ms with the check, medians of 51 calls. Checking every total took 16.52 ms. In a separate run on ten
  empty tables, `pg_database_size` alone took 25.7 ms. Reading insert and update counters in `pg_stat_user_tables`
  took 1.42 ms, but [the counters can lag](https://www.postgresql.org/docs/18/monitoring-stats.html#MONITORING-STATS-VIEWS)
  and row counts say little about bytes in TOAST or indexes.
- **One grown table.** With 6,100 rows of 100 characters each and an integer primary key, the files took 1,056,768
  bytes. Truncating took 6.97 ms (median of 21 runs). Deleting those rows took 5.52 ms in one run.
- **The next borrower.** After deleting the old rows, insert 100 rows and run `SELECT count(*)` 100 times in a
  server-side loop. Autovacuum was off for the measured tables. After a warm-up, the median of 11 loops took 2.52 ms
  on a fresh table, 4.45 ms after 3,000 old rows, 6.01 ms after 6,100 and 9.30 ms after 12,200.
  At about 1 MiB, the extra 3.5 ms for those scans already exceeded the 1.45 ms difference between truncating and
  deleting. A borrower doing only indexed lookups may save less.
