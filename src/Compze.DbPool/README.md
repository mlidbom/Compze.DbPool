# Compze.DbPool

Empty SQL Server, PostgreSQL and MySQL databases on demand for integration tests. Each provider reserves its databases from the DbPool service.

## What's in this package?

This package provides database lifecycle management for integration tests:

- **Database pooling** — `DbPool` manages a pool of test databases, automatically provisioning and cleaning them between tests


## Related packages

| Package | Description |
|---------|-------------|
| [Compze.Must](https://www.nuget.org/packages/Compze.Must) | Fluent assertions |
| [Compze.xUnitMatrix](https://www.nuget.org/packages/Compze.xUnitMatrix) | xUnit utilities |

## License

Apache-2.0
