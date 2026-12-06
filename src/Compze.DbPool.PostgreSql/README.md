# Compze.DbPool.PostgreSql

Empty PostgreSQL databases on demand for integration testing etc.

PostgreSQL support for [Compze.DbPool](https://www.nuget.org/packages/Compze.DbPool).

## A pool

`IDbPool.PgSql()` creates a pool whose databases come from the DbPool service the test project's build property `CompzeDbPoolService`
names, else the one on this machine. Each reservation name gets an empty database of its own; disposing the pool returns them.

```csharp
using Compze.DbPool;
using Compze.DbPool.PostgreSql;

using var pool = IDbPool.PgSql();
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
with what it held, such as a transaction begun in SQL, and the statements prepared on it, which Npgsql keeps through its
own reset. For a process the test starts, `orders.SharedWithAnotherProcess()` shares the reservation, as text, which
that process's own pool joins with `DatabaseFor(SharedReservation.Parse(text))`.

A process keeps its idle connections to the 64 databases it returned last, for its next borrower of one, and its pools'
reservations name them, so that the DbPool service lends it one of those first: the server's limit of connections must
leave room for those of every process of a test run. Raise PostgreSQL's `max_connections` from its default of 100, as
Compze.DbPool.Service's README says.

For Compze's named domain databases, use [Compze.Sql.PostgreSql.Testing](https://www.nuget.org/packages/Compze.Sql.PostgreSql.Testing).
