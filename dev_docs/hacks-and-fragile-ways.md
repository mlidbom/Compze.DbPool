# Hacks and fragile ways in DbPool

Where DbPool's code depends on something that may change without notice, such as a race in .NET that it works around.
Each entry's code carries a `hack:` comment naming it, so that one search finds every place: `grep -rn "hack:" src`.

### `windows-cancelled-name-lookup-is-a-socket-exception`: a connection open cancelled as it looks up the server's name

- **Does:** turns a `SocketException` whose `SocketErrorCode` is WSA_E_CANCELLED (10111), which `SocketError` has no
  member for, into an `OperationCanceledException` for the caller's token, while that token is cancelled.
  `DbConnectionBX.OpenReportingCancellationAsSuchAsync`, in `src/Compze.DbPool/_internal/Connections/DbConnectionBX.cs`,
  through which every asynchronous open of DbPool's goes: a pool's opens for its users, its checks of the sessions its
  process kept to a database, and the DbPool service's own.
- **Works around:** a race in .NET's name lookup on Windows (`NameResolutionPal.Windows.cs`, .NET 11). When the token is
  cancelled between `GetAddrInfoExW` starting the lookup and .NET registering for the token's cancellation, the
  completion sees no cancelled token, and reports WSA_E_CANCELLED as a `SocketException` instead of an
  `OperationCanceledException`. Npgsql 9.0.4 lets it through as it is. Compze's CI caught it on 2026-12-09, and Compze
  works around it in its own connection opens.
- **What it spares DbPool:** the DbPool service stops by cancelling its work, and its loop of work takes an
  `OperationCanceledException` for the stop. The `SocketException` of a lookup cancelled by the stop, as the service
  takes its lock on a PostgreSQL instance, ended the loop with a failure instead, which the service's stop then
  threw.
- **The other drivers:** MySqlConnector 2.6.1 turns any failure to connect while its caller's token is cancelled into an
  `OperationCanceledException` itself, and SqlClient 6.1.3 doesn't look the name up this way: for them it never fires.
- **Depends on:** .NET reporting the race as a `SocketException` with that code, raw, and the driver letting it through.
- **Fails:** if .NET or a driver reports the race another way, such as wrapped, a cancelled open fails with that
  exception again, as before the workaround.
- **Could replace it:** nothing on our side; a .NET whose completion knows the cancelled token in this race makes the
  workaround never fire.

### `npgsql-wraps-a-cancelled-tls-handshake` during a PostgreSQL connection open

- In **Npgsql 9.0.4**, `NpgsqlConnector.NegotiateEncryption` wraps the
  `System.OperationCanceledException` from `SslStream.ReceiveHandshakeFrameAsync` in an `Npgsql.NpgsqlException`
  with the message “Exception while performing SSL handshake”. In [Compze's PostgreSQL CI job](https://github.com/mlidbom/Compze/actions/runs/50650093280/job/156289597569)
  an endpoint cancelled an open while stopping and treated the resulting exception as a fatal failure.
- For **both pools and the service**, `DbConnectionBX.OpenReportingCancellationAsSuchAsync`
  checks the chain of inner exceptions when the caller's token is cancelled. If it finds a
  `System.OperationCanceledException`, it reports cancellation with the caller's token and preserves the driver's
  exception as the inner exception. A failed handshake or refused login without a cancellation in the chain
  still reaches the caller unchanged.
- **The driver must retain the cancellation** in the chain. The driver may use its own
  token, so a driver timeout that wraps a cancellation just as the caller cancels also counts as cancellation.
  If Npgsql lets the cancellation through directly, the workaround is unnecessary for that open.

### `sqlclient-loses-the-callers-token` during a SQL Server connection open

- **Microsoft.Data.SqlClient 6.1.3** can report a cancelled open with `CancellationToken.None`. A caller that
  checks `OperationCanceledException.CancellationToken` can mistake its own cancellation for someone else's.
  When_SqlClient_starts_opening_a_connection.cs reproduces this through `IReservedDatabase.OpenConnectionAsync`
  by cancelling at SqlClient's `Diagnostics.SqlClientConnectionOpenBefore` event.
- **Pools and the service** use `DbConnectionBX.OpenReportingCancellationAsSuchAsync`. When the caller's token
  is cancelled and the driver reports cancellation with a different token, DbPool preserves the driver's
  message and exception inside a new `System.OperationCanceledException` carrying the caller's token.
  A driver that supplies the caller's token already needs no correction, even if it wraps another cancellation.
- **The caller's token takes precedence** if the driver and the caller cancel at the same time. When the caller
  hasn't cancelled, the driver's exception passes through unchanged.
