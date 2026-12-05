# Compze.DbPool

Empty databases on demand, for integration tests: SQL Server, PostgreSQL, MySQL and SQLite, on disk and in memory. A
test reserves a database from a pool, uses it, and the pool empties it and lends it again.

| Package | What it is |
|---|---|
| [Compze.DbPool](https://www.nuget.org/packages/Compze.DbPool) | The pool, `IDbPool` |
| [Compze.DbPool.MicrosoftSql](https://www.nuget.org/packages/Compze.DbPool.MicrosoftSql) | SQL Server databases: `IDbPool.MsSql()` |
| [Compze.DbPool.PostgreSql](https://www.nuget.org/packages/Compze.DbPool.PostgreSql) | PostgreSQL databases: `IDbPool.PgSql()` |
| [Compze.DbPool.MySql](https://www.nuget.org/packages/Compze.DbPool.MySql) | MySQL databases: `IDbPool.MySql()` |
| [Compze.DbPool.Sqlite](https://www.nuget.org/packages/Compze.DbPool.Sqlite) | SQLite databases, on disk or in memory: `IDbPool.Sqlite()`, `IDbPool.SqliteMemory()` |
| [Compze.DbPool.ServiceClient](https://www.nuget.org/packages/Compze.DbPool.ServiceClient) | How the server layers reserve their databases from a DbPool service. Not for direct use |
| [Compze.DbPool.Service](https://www.nuget.org/packages/Compze.DbPool.Service) | The DbPool service, a .NET tool: owns the database servers and lends their databases to the pools of every machine on a trusted network |

DbPool depends on [Compze.Threading](https://www.nuget.org/packages/Compze.Threading) and
[Compze.Threading.Interprocess](https://www.nuget.org/packages/Compze.Threading.Interprocess), from
[Compze](https://github.com/mlidbom/Compze), whose tests use it.

## Building and testing

```powershell
dotnet build Compze.DbPool.slnx
dotnet test Compze.DbPool.slnx
```

The specifications run on the SQL layers that `test/Compze.DbPool.Tests.Infrastructure/TestUsingSqlLayers` names, which
the first build makes from its example: the SQLite layers by default. The server layers reserve their databases from a
DbPool service.

## Releasing

All seven packages are released together, at the version in `Directory.Build.props`, by pushing the tag `v<version>`:
`.github/workflows/publish.yml` runs the specifications on every SQL layer, then publishes to the shared feed,
nuget.deskmancer.com, and to nuget.org, with that version's section of `CHANGELOG.md` as the GitHub release's notes.

## License

Apache-2.0
