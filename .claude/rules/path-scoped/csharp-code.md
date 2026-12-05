---
paths:
  - "**/*.cs"
---

# C# code conventions for DbPool

The design principles — OO, everything-in-its-place, naming, comments — live in the universal rules
(`01-universal-shared`). Formatting and idiom-level style is enforced by the ReSharper/Rider profile in
`Compze.DbPool.slnx.DotSettings`, and surfaces through the code-intelligence MCPs as inspections. This file holds what the
tooling can't know: the conventions DbPool shares with Compze, where it grew up.

## Null handling and failures

- **Nullable reference types enabled** in all projects.
- DbPool has no contracts library: it throws the BCL's exceptions, `ArgumentOutOfRangeException`, `ObjectDisposedException`,
  `InvalidOperationException` and the like, with a message that says what was wrong.

## Extension methods

- Logic that operates on a type it doesn't own becomes an extension method on that type, for discoverability. Extension
  classes carry the `{TypeName}CE` suffix.
- **Use extension blocks, not the old `this T @this` syntax,** and name the receiver `@this`. The exception is `caf()`'s
  two `ValueTask` overloads, which Magnus approved on 2026-12-05: the analyzer that checks every `ValueTask` is consumed
  misreads the new syntax.

## Async

- **`.caf()`** instead of `.ConfigureAwait(false)` on every `await` in library code: DbPool's copy of Compze.Threading's, in
  `Compze.DbPool._internal.Tasks`. Besides not capturing the synchronization context, it resumes on the thread pool.

## No records

- **Do not use `record` or `record struct`.** If value equality is genuinely needed, implement `IEquatable<T>` explicitly.

## Primary constructors

- Create explicit fields for the arguments; do **NOT** use primary-constructor argument capturing.

## Collections

- Expose immutable types for outward-facing data: `IReadOnlyList<T>`, `IReadOnlyDictionary<K,V>`, `IReadOnlySet<T>`.

## Tagged comments never in a doc comment

Doc comments are published, in a package's documentation file, and tagged comments are for us alone. Magnus, 2026-11-25:
"We do NOT want our todo comments in published docs EVER." When what a tagged comment concerns is the whole member or
type, it goes first in that member's or type's body; an expression-bodied member gets a block body for it.
