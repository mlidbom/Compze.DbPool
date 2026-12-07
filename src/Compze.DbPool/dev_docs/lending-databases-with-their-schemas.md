# How DbPool lends a database with its schema

Since Compze.DbPool.Service 0.4.0-alpha, a reservation can ask for its tables already set up. Tests using the same
schema can then share the cost of creating it. Each borrower starts with empty tables. [Service changelog](../../Compze.DbPool.Service/CHANGELOG.md)

## What the borrower declares

Call `IDbPool.DeclareSchema(reservationName, statements)` before opening the first connection through
`DatabaseFor(reservationName)` or sharing the reservation with another process. Several components can contribute.
The pool keeps each distinct statement once, in declaration order. Repeating a declaration after reservation works if
every statement was already declared. Adding a statement then throws. [IDbPool](../IDbPool.cs)

Compze's SQL testing packages use `TestDatabaseSchemas.SetUpByThePool` by default. They collect the statements before
reserving and number an endpoint's tables within its test database so different endpoint names can use the same schema.
Tests that exercise production schema creation use `TestDatabaseSchemas.CreatedByTheirUsers`. They reserve a database
without declaring a schema and create their own tables. [Compze's production schema specifications](https://github.com/mlidbom/Compze/tree/main/test/Compze.Tests.Integration/ProductionSchemaCreation)

## How the service lends and takes it back

1. The service hashes the ordered statements with SHA-256. It lends a ready database with that hash, preferring one
   the borrowing process keeps connections to. It can wait up to a second for such a database to become ready.
2. On a miss, the service sets up a ready empty database, creates one if the pool has room, or resets a ready database
   with another schema. If none is available, the request waits. Setup happens for a reservation that needs it.
3. After setup the service reads that database's catalog. Even databases built from identical statements can have
   different catalog entries, such as SQL Server's generated constraint names. On return the service compares each
   database with its own catalog. A difference fails the pool's disposal with the reservation and the changes. The
   service resets that database to no tables.
4. A successful return waits for the catalog check. The service deletes the rows in the background before lending
   the database again. A database lent without a schema gets a full reset. The service keeps reservations, schema
   hashes and catalogs in memory. When it takes ownership again, it resets the pool databases it finds.

[Reservation selection](../../Compze.DbPool.Service/_private/Instances/OwnedSqlInstance.Work.cs) · [Setup and return](../../Compze.DbPool.Service/_private/Instances/OwnedSqlInstance.cs) · [Ownership](../../Compze.DbPool.Service/_private/Instances/Ownership.cs)

## Why emptying differs by engine

| Engine | Emptying a database lent with a schema | Measurement behind the choice |
|---|---|---|
| PostgreSQL | Delete rows and reset sequences with `setval`. | In two runs of a ten-table fixture, this took 2.5–4.5 ms, against 99–189 ms for `TRUNCATE … RESTART IDENTITY`, which replaces table and index files. |
| SQL Server | Delete rows and reseed used identity columns with `DBCC CHECKIDENT`. | In a 15-table fixture, deleting and reseeding sustained about 1,500 database uses/s. Dropping and recreating objects sustained 68–73. |
| MySQL | Delete rows with foreign-key checks temporarily disabled so self-references can be emptied. The `AUTO_INCREMENT` counters continue. | Restarting four counters with `ALTER TABLE` added 17 disk syncs per reuse. Deleting alone sustained 38–55 uses/s, against 15–16 with the counters restarted. |

On December 5, 2026, two alternating runs per service on threadripper used the same Compze checkout and 8,854 tests
across PostgreSQL, MySQL and SQL Server. Rebuilding the schemas took 800 and 814 seconds. Lending them ready took
390 and 426 seconds. SQL Server processor time fell from 1,071–1,098 to 176–219 seconds, and MySQL disk syncs from
302–307 thousand to about 79 thousand. PostgreSQL wrote less than half the WAL and used similar processor time.
One rebuilding run had three test failures. Both schema-lending runs passed. These runs measured on-demand setup;
they gave no separate estimate of the time that preparing spare schemas ahead of demand could save. [Measured runs](https://github.com/mlidbom/Compze.DbPool/commit/26926708b590f88b2f5732f2a47aa6122772a3f0)
