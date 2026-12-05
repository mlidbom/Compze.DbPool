# DbPool's packages are public libraries: design them for every consumer

DbPool follows the design rules of Compze's libraries, which it grew up among:

- **Only what a consumer needs is public.** Everything else is internal, in a namespace with an `_internal` section when
  another DbPool package uses it, `_private` when none does. No public type lives under either; no internal type lives
  outside them. ReSharper's "can be made internal" is answered by making it internal, or by a black-box specification
  that shows a consumer needs it.
- **Interfaces over classes,** created through static factory methods on the interface, as `IDbPool.PgSql()`. Value
  objects and exceptions may be classes.
- **Designed for every consumer, not for Compze:** what Compze's tests need shows a need, not what DbPool's API should
  be. A public type keeps the semantics its name leads a consumer to expect.
- **An API spends nothing on what its callers can do as well themselves.**
- **Specifications go through the public API.** A specification that must reach internals lives in an
  `*.InternalSpecifications` project, the only kind that gets `InternalsVisibleTo`. Between DbPool's own packages,
  `InternalsVisibleTo` is how a package keeps what another needs out of the public API.
- **Synchronization through Compze.Threading and Compze.Threading.Interprocess,** never a raw `lock`, `Monitor` or
  `Mutex`. When they don't have what is needed, say so: the fix belongs in Compze.
- **`caf()` is a copy of Compze.Threading's,** in `Compze.DbPool`, as Compze.Threading's isn't public API yet. Each copy
  names the other: a fix to one is ported to the other.

A wish for Compze, such as an API DbPool had to work around, goes to `compze-owner-rep`, with a `todo:compze:` comment at
the workaround.
