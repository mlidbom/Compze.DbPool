# Compze.DbPool.MicrosoftSql

Empty SQL Server databases on demand for integration testing etc.

SQL Server support for [Compze.DbPool](https://www.nuget.org/packages/Compze.DbPool).

## A pool

`IDbPool.MsSql()` creates a pool whose databases come from the DbPool service the test project's build property `CompzeDbPoolService`
names, else the one on this machine. Each reservation name gets an empty database of its own; disposing the pool returns them.

```csharp
using Compze.DbPool;
using Compze.DbPool.MicrosoftSql;

using var pool = IDbPool.MsSql();
var orders = pool.DatabaseFor("orders");
await using var connection = await orders.OpenConnectionAsync(); // the first opening reserves the database
```

The pool never tells a connection string: a database it holds opens the connections to it. Settings of the driver's
connection strings go through `WithConnectionSettings`, as `Pooling = false` for connections of their own:

```csharp
var sessionsOfTheirOwn = orders.WithConnectionSettings(it => { it.Pooling = false; it.ApplicationName = "Orders lock"; });
```

Disposing the pool closes any connection it opened that is still open, and then throws, naming it. Before it returns a
database, it has the server reset each session the driver keeps of it, as closing a pooled connection leaves its session
with what it held, such as a transaction begun in SQL. For a process the test starts, `orders.SharedWithAnotherProcess()`
shares the reservation, as text, which that process's own pool joins with `DatabaseFor(SharedReservation.Parse(text))`.

## Commit durability

A pool asks whether a commit to its databases returns before or after the server has it on disk, as a performance test that
measures what production would see does: `IDbPool.MsSql(durability: CommitDurability.Full)`, or `Delayed` for fast tests.
Unless asked, they commit as the server is set up, which a test server set up for speed may make `Delayed`. The DbPool
service sets each database the pool borrows, its `DELAYED_DURABILITY`, and sets it back as the database comes back, whatever
its borrower set it to. A pool asking for what its DbPool service can't give throws as it first reserves, naming the service
and the server it lacks: never the other durability. So does one asking a service older than 0.35.0-alpha for `Full` or
`Delayed`. A pool that joins a shared reservation asks for the durability of the pool that shares it.

For Compze's named domain databases, use [Compze.Sql.MicrosoftSql.Testing](https://www.nuget.org/packages/Compze.Sql.MicrosoftSql.Testing).
