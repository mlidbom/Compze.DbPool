# Hacks and fragile ways in DbPool

Where DbPool's code depends on something that may change without notice, such as a race in .NET that it works around.
Each entry's code carries a `hack:` comment naming it, so that one search finds every place: `grep -rn "hack:" src`.

### `windows-cancelled-name-lookup-is-a-socket-exception`: a connection open cancelled as it looks up the server's name

- **Does:** turns a `SocketException` whose `SocketErrorCode` is WSA_E_CANCELLED (10111), which `SocketError` has no
  member for, into an `OperationCanceledException` for the caller's token, while that token is cancelled.
  `DbConnectionCE.OpenReportingCancellationAsSuchAsync`, in `src/Compze.DbPool/_internal/Connections/DbConnectionCE.cs`,
  through which every asynchronous open of DbPool's goes: a pool's opens for its users, its checks of the sessions its
  process kept to a database, and the DbPool service's own.
- **Works around:** a race in .NET's name lookup on Windows (`NameResolutionPal.Windows.cs`, .NET 11). When the token is
  cancelled between `GetAddrInfoExW` starting the lookup and .NET registering for the token's cancellation, the
  completion sees no cancelled token, and reports WSA_E_CANCELLED as a `SocketException` instead of an
  `OperationCanceledException`. Npgsql 9.0.4 lets it through as it is. Compze's CI caught it on 2026-12-09, and Compze
  works around it in its own connection opens: the entry of the same name in Compze's `dev_docs/hacks-and-fragile-ways.md`
  has the analysis.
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
