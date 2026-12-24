# Why DbPool is released separately from Compze

When DbPool lived in Compze, it used internals of Compze.Sql and Compze.Tessaging. Their exact-version dependencies
forced new releases of DbPool, its providers and its service even when nothing had changed for a DbPool consumer.
In the month before the split, 57 of the seven then-shipping packages' 101 versions only followed a dependency.
The separate fproj shipped its first release at 0.14.0-alpha. [Release history](../CHANGELOG.md)

DbPool now owns the reservations, its SQL drivers' integration and the TCP protocol between its client and service.
Compze owns the adapters that register a pool in its containers and supply schema declarations. A consumer can own an
`IDbPool` directly. Its `IReservedDatabase` opens connections and can be shared across the consumer's containers.
[DbPool API](../src/Compze.DbPool/IDbPool.cs) · [Compze.Sql.Testing package](https://www.nuget.org/packages/Compze.Sql.Testing)

The six DbPool packages release together. They use internals across their package boundaries, so each dependency
within the family requires the exact family version. Their only direct runtime dependencies on other Compze families
are the public API of Compze.Threading and Compze.Unit, whose type `Unit` that API returns, both with minimum versions.
Changes to Compze.Sql or Compze.Tessaging can therefore ship independently. [Version](../Directory.Build.props) · [Package dependency ranges](../Directory.Build.targets)
