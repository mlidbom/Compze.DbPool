# Compze.DbPool

DbPool lends empty SQL Server, PostgreSQL and MySQL databases to integration tests. A test reserves a database from a
pool. When the test returns it, the service empties it for the next borrower.

| Package | What it is |
|---|---|
| [Compze.DbPool](https://github.com/mlidbom/Compze.DbPool/blob/main/src/Compze.DbPool/README.md) | The pool, `IDbPool` |
| [Compze.DbPool.MicrosoftSql](https://github.com/mlidbom/Compze.DbPool/blob/main/src/Compze.DbPool.MicrosoftSql/README.md) | SQL Server databases: `IDbPool.MsSql()` |
| [Compze.DbPool.PostgreSql](https://github.com/mlidbom/Compze.DbPool/blob/main/src/Compze.DbPool.PostgreSql/README.md) | PostgreSQL databases: `IDbPool.PgSql()` |
| [Compze.DbPool.MySql](https://github.com/mlidbom/Compze.DbPool/blob/main/src/Compze.DbPool.MySql/README.md) | MySQL databases: `IDbPool.MySql()` |
| [Compze.DbPool.ServiceClient](https://github.com/mlidbom/Compze.DbPool/blob/main/src/Compze.DbPool.ServiceClient/README.md) | How the server layers reserve their databases from a DbPool service. Not for direct use |
| [Compze.DbPool.Service](https://github.com/mlidbom/Compze.DbPool/blob/main/src/Compze.DbPool.Service/README.md) | The DbPool service, a .NET tool: owns the database servers and lends their databases to the pools of every machine on a trusted network |

DbPool depends on [Compze.Threading](https://github.com/mlidbom/Compze.Utilities/blob/main/src/Compze.Threading/README.md), from
[Compze.Utilities](https://github.com/mlidbom/Compze.Utilities). Compze's tests use DbPool.

## Building and testing

```powershell
dotnet build Compze.DbPool.slnx
dotnet test Compze.DbPool.slnx
```

The specifications run on the SQL layers that `test/Compze.DbPool.Tests.Infrastructure/TestUsingSqlLayers` names, which
the first build makes from its example. MySQL is selected by default. To run all three, list `MySql`, `PgSql` and `MsSql`
on separate lines. Each layer reserves its databases from a DbPool service.

## Releasing

All six packages are released together, at the version in `Directory.Build.props`, by pushing the tag `v<version>` on a
commit whose CI run passed: `.github/workflows/publish.yml` publishes them to the shared feed, nuget.deskmancer.com, with
that version's section of `CHANGELOG.md` as the GitHub release's notes. Nothing goes to nuget.org since 2026-12-12.

## License

Apache-2.0
