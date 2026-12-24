# Why rebuilding a MySQL test database can take seconds

With a declared schema the DbPool service keeps the tables and deletes their rows. A full reset on MySQL drops and
recreates the database. That path still matters for databases lent without a schema, a borrower that changed the
declared tables, or a ready database being repurposed for another schema. [MySQL implementation](../../Compze.DbPool.Service/_private/Engines/ServedMySqlInstance.cs)

## Where the time goes

InnoDB makes table creation and removal durable in several steps. In a November 2026 measurement of a 15-table Compze
fixture, creating the tables issued 269 disk syncs and dropping and recreating the database issued 168. Five ordinary
commits added about 15 file operations. Under several concurrent borrowers this cost dominated the work of the test.

On a quiet workstation, eight workers rebuilding those databases completed 4.1 uses per second with a median reset of
0.73 seconds. At 32 workers throughput was still 4.1 uses per second and the median reset reached 3.27 seconds.
Adding 250 idle connections barely changed throughput. In a separate suite run on threadripper only three of about
11,700 samples of a drop showed a metadata-lock wait. These measurements explain the cost of rebuilding schemas on
those drives and InnoDB settings.

## Why the service keeps the tables

A trial limited the number of simultaneous preparations while two MySQL suites rebuilt every schema. At four
preparations, the 456 broken-connection failures seen with unlimited preparations disappeared, but 50 cases timed out
waiting for a ready database. The service keeps preparations concurrent, and since 0.45.0-alpha a reservation
[takes over one that nobody waits for](../../Compze.DbPool/dev_docs/lending-databases-with-their-schemas.md#why-a-reservation-takes-over-a-preparation)
rather than start another. The service limits drops of retired databases to two at once.
[Service scheduling](../../Compze.DbPool.Service/_private/Instances/OwnedSqlInstance.cs)

Changing the work per reservation had the larger effect. Two MySQL suites sharing threadripper took 950–970 seconds
when rebuilding schemas and 273–318 seconds when lending them ready. Disk syncs fell from 508 thousand in the
measured rebuilding run to 115–135 thousand. One of the two schema-lending runs still had two timing failures. The
tests kept normal database durability and disk flush settings. [Schema lending and row counters](../../Compze.DbPool/dev_docs/lending-databases-with-their-schemas.md) · [Measurement tools](measuring-a-mysql-test-server/README.md)
