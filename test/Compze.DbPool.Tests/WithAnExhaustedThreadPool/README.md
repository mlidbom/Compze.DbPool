# Specifications that exhaust the thread pool

A synchronous reservation must finish even when every worker thread of the process's thread pool is occupied.
[`ExhaustedThreadPool`](https://github.com/mlidbom/Compze.Threading/blob/main/src/Compze.Threading.Testing/README.md#exhaustedthreadpool)
of Compze.Threading.Testing occupies them all, runs the call on a thread of its own, and throws if the call is late. The
specifications run their calls through its extension `ExhaustedThreadPoolBX.RunDumpingTheProcessOnTimeout`, which adds:

- **Where a late call's thread waited:** it dumps the process while the thread pool is still exhausted, and the exception's
  message shows the thread's stack from that dump.
- **On Linux, a check that the test process has inline socket completions,** without which it refuses to run: see below.

[ExhaustedThreadPoolBX](../../Compze.DbPool.Tests.Infrastructure/Threading/ExhaustedThreadPoolBX.cs)

- `The_DbPool` opens the first connection through `IDbPool.GetDatabase(reservationName)`, then checks that a later
  `OpenConnection` for the same reservation opens the same database.
- The provider specifications issue 200 synchronous commands on one connection. One connection has only ever run
  commands synchronously. The other has already run an asynchronous command.
- The service specifications exercise a first reservation from a service in another process, a service that stops
  answering and a service accepting connections after clients have reset them.
  [Service specifications](../../Compze.DbPool.Service.InternalSpecifications/WithAnExhaustedThreadPool)

Linux CI runs these specifications in dedicated test processes with `DOTNET_SYSTEM_NET_SOCKETS_INLINE_COMPLETIONS=1`
on PostgreSQL, MySQL and SQL Server. This lets socket I/O complete while the worker threads are occupied. After asynchronous
setup, a specification starts its run in `Task.Run`, which frees the test's thread: it may be the socket event thread, which
must receive the replies. A child service uses the runtime default because a driver blocking on its socket event thread can
prevent its own read from completing. Windows CI runs the PostgreSQL specifications with the runtime default. [CI workflow](../../../.github/workflows/build-and-test.yml) · [Compze's Linux socket measurements](https://github.com/mlidbom/Compze/commit/3e5ca9988)
