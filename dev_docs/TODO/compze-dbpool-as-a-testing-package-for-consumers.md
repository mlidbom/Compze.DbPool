# Compze.DbPool as a testing package for consumers

A test can own a pool outside its containers. Create it with `IDbPool.MsSql()`, `IDbPool.PgSql()` or `IDbPool.MySql()`
and pass the reserved connection string to each container. The DbPool service lends and resets the databases.
See the [current packages](../../README.md).

## Original request, 2026-11-26

Magnus asked tessaging-and-taggregates to have the tooling's specifications get their hubs' SQLite databases from
Compze.DbPool. It doesn't fit a consumer:

- **Only Compze's own tests can use its automatic hook.** It goes through `TestingComponentRegistrar`
  (`src/Compze.Hosting.Testing/Wiring/`), whose SQL layer and serializers come from `TestEnv`. That throws unless
  `TestEnv.XunitDiscoverer` is set, and only Compze's unpublished Compze.Tests.Infrastructure sets it.
- **Compze.Hosting.Testing brings in every DI container,** the database drivers and Newtonsoft.
- **A scenario can't own a pool outside its containers.** `DbPool` is a singleton of the container that registers it, so
  disposing a hub's container disposes the pool in it, which deletes the database the next hub has to read. Nothing
  public makes a pool outside a container.
- **Every pool on the machine shares a SQL layer's databases,** 100 on a database server
  (`IDbPoolSqlLayer.MaximumNumberOfDatabases`), a consumer's runs with Compze's own.

What the tooling does instead, for SQLite: no pool. Each scenario makes its database file in a temporary folder of its
own and hands it to the container through `SqliteDomainDatabase`'s overload that takes the file. A pool exists to reuse
costly server databases, and a SQLite database is only a file.

## The change

For when a consumer needs a server database in its specifications:

- A pool a test owns, made outside any container, whose reservations the test hands to each container it builds.
- A testing registrar that is told its SQL layer and serializer, rather than reading them from `TestEnv`, and brings in
  only what it is told to.
- No machine-wide reservation for SQLite, whose databases are files that nothing else on the machine competes for.
