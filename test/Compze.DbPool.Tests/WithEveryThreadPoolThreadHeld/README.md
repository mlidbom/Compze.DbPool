# Specifications that hold every thread-pool worker

A synchronous reservation must finish even when every worker in the process is occupied. `EveryThreadPoolThreadHeld`
blocks the workers, runs the call on a dedicated thread, and records where it waited if it times out.
[Fixture](../../Compze.DbPool.Tests.Infrastructure/Threading/EveryThreadPoolThreadHeld.cs)

- `The_DbPool` opens the first connection through `DatabaseFor(reservationName)`, then checks that a later
  `OpenConnection` for the same reservation opens the same database.
- The provider specifications issue 200 synchronous commands on one connection. One connection has only ever run
  commands synchronously. The other has already run an asynchronous command.
- The service specifications exercise a first reservation from a service in another process, a service that stops
  answering and a service accepting connections after clients have reset them.
  [Service specifications](../../Compze.DbPool.Service.InternalSpecifications/WithEveryThreadPoolThreadHeld)

Linux CI runs these specifications in dedicated test processes with `DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS=1`
on PostgreSQL, MySQL and SQL Server. This lets socket I/O complete while the workers are occupied. After asynchronous
setup, `EveryThreadPoolThreadHeld.RunAsync` releases the caller's thread so the socket event thread can receive replies.
A child service uses the runtime default because a driver blocking on its socket event thread can prevent its own read
from completing. Windows CI runs the PostgreSQL specifications with the runtime default. [CI workflow](../../../.github/workflows/build-and-test.yml) · [Compze's Linux socket measurements](https://github.com/mlidbom/Compze/blob/cfc4fd84c61198dd0d91f88e8dae97d27353d44b/dev_docs/synchronous-database-sockets-on-linux.md)
