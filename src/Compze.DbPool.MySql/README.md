# Compze.DbPool.MySql

Empty MySQL databases on demand for integration testing etc.

MySQL support for [Compze.DbPool](https://www.nuget.org/packages/Compze.DbPool).

## A pool

`IDbPool.NewMySql()` creates a pool whose databases come from the DbPool service the test project's build property `CompzeDbPoolService`
names, else the one on this machine. Each reservation name gets an empty database of its own; disposing the pool returns them.

```csharp
using Compze.DbPool;
using Compze.DbPool.MySql;

using var pool = IDbPool.NewMySql();
var orders = pool.GetDatabase("orders");
await using var connection = await orders.OpenConnectionAsync(); // the first opening reserves the database
```

The pool never tells a connection string: a database it holds opens the connections to it. Settings of the driver's
connection strings go through `WithConnectionSettings`, as `Pooling = false` for connections of their own:

```csharp
var sessionsOfTheirOwn = orders.WithConnectionSettings(it => { it.Pooling = false; it.ApplicationName = "Orders lock"; });
```

Disposing the pool closes any connection it opened that is still open, and then throws, naming it. Before it returns a
database, it has the server reset each session the driver keeps of it, as closing a pooled connection leaves its session
with what it held, such as a transaction begun in SQL.

To share the reservation with another process, pass it the result of `orders.ShareReservation().ToString()`.
That process calls `pool.GetDatabase(SharedReservation.Parse(text))` on its own pool and joins the reservation
when it opens its first connection. Dispose that pool before the one that shared the reservation. A process that ends
without disposing its pool, as when a test kills it, is fine too: wait until it has exited before you dispose the pool
that shared the reservation.

A process keeps its idle connections to the 64 databases it returned last, for its next borrower of one, and its pools'
reservations name them, so that the DbPool service lends it one of those first: the server's limit of connections must
leave room for those of every process of a test run. Raise MySQL's `max_connections` from its default of 151, as
Compze.DbPool.Service's README says.

## Commit durability

A pool asks whether a commit to its databases returns before or after the server has it on disk, as a performance test that
measures what production would see does: `IDbPool.NewMySql(durability: CommitDurability.Full)`, or `Delayed` for fast tests.
A MySQL server sets it for every database on it, so the DbPool service lends a pool that asks for the other durability from
a second MySQL server set up the other way, which its configuration names beside the first: Compze.DbPool.Service's README
tells how. Unless asked, a pool gets `Fastest`, the default: from a MySQL server of the service whose commits don't wait,
`Delayed`, and with none, as the first configured is set up. A
pool asking for what its DbPool service can't give throws as it first reserves, naming the service and the server it lacks:
never the other durability. So does one asking a service older than 0.35.0-alpha for `Full` or `Delayed`. A pool that joins
a shared reservation asks for the durability of the pool that shares it.

For Compze's named domain databases, use [Compze.Sql.MySql.Testing](https://www.nuget.org/packages/Compze.Sql.MySql.Testing).
