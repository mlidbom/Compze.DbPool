# Compze.DbPool

DbPool lends empty SQL Server, PostgreSQL and MySQL databases to integration tests. A test reserves a database from a
pool. When the test returns it, the service empties it for the next borrower.

| Package | What it is |
|---|---|
| [Compze.DbPool](https://www.nuget.org/packages/Compze.DbPool) | The pool, `IDbPool` |
| [Compze.DbPool.MicrosoftSql](https://www.nuget.org/packages/Compze.DbPool.MicrosoftSql) | SQL Server databases: `IDbPool.NewMsSql()` |
| [Compze.DbPool.PostgreSql](https://www.nuget.org/packages/Compze.DbPool.PostgreSql) | PostgreSQL databases: `IDbPool.NewPgSql()` |
| [Compze.DbPool.MySql](https://www.nuget.org/packages/Compze.DbPool.MySql) | MySQL databases: `IDbPool.NewMySql()` |
| [Compze.DbPool.ServiceClient](https://www.nuget.org/packages/Compze.DbPool.ServiceClient) | How the server layers reserve their databases from a DbPool service. Not for direct use |
| [Compze.DbPool.Service](src/Compze.DbPool.Service/README.md) | The DbPool service, a .NET tool from the feed `https://nuget.compze.net/index.json`: owns the database servers and lends their databases to the pools of every machine on a trusted network |

**In GitHub Actions,** the action
[start-dbpool-service](src/Compze.DbPool.Service/README.md#in-a-github-actions-job) starts the service for a job's tests:
`uses: mlidbom/Compze.DbPool/.github/actions/start-dbpool-service@v<version>`.

DbPool depends on [Compze.Threading](https://www.nuget.org/packages/Compze.Threading) and
[Compze.Unit](https://www.nuget.org/packages/Compze.Unit), two of the libraries that grew out of
[Compze](https://github.com/mlidbom/Compze), whose own tests use DbPool.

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
commit whose CI run passed: `.github/workflows/publish.yml` publishes them to the shared feed, nuget.compze.net, and all but
Compze.DbPool.Service to nuget.org, with that version's section of `CHANGELOG.md` as the GitHub release's notes.
The tag also releases the GitHub action, which jobs use at it.

## License

Apache-2.0
