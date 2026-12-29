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
- **What it spares DbPool's users:** a caller that cancels an open would take the `SocketException` for a failure. The DbPool
  service wouldn't: as it stops, it cancels what it asks its servers, and whatever that then ends with, its loop of work,
  `OwnedSqlInstance.DoTheWorkUntilStoppedAsync`, no longer takes it in.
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

### `windows-cancelled-socket-call-is-a-socket-exception`: a PostgreSQL connection open cancelled as its TLS handshake reads

- **Does:** takes a `SocketException` whose `SocketErrorCode` is `SocketError.OperationAborted` (WSA_OPERATION_ABORTED, 995), among
  the inner exceptions of a failed open, for a cancellation, while the caller's token is cancelled: the caller gets an
  `OperationCanceledException` with its token, and the driver's exception as the inner exception.
  `DbConnectionBX.OpenReportingCancellationAsSuchAsync`, in `src/Compze.DbPool/_internal/Connections/DbConnectionBX.cs`,
  through which every asynchronous open of DbPool's goes, the pools' and the DbPool service's.
- **Works around:** a race in .NET's sockets on Windows. When the token is cancelled just as a socket's read starts, .NET
  reports the read as an `IOException` around that `SocketException` instead of an `OperationCanceledException`. In the TLS
  handshake, Npgsql 9.0.4 wraps it in an `Npgsql.NpgsqlException`, as `npgsql-wraps-a-cancelled-tls-handshake` above tells.
- **How it was found:** Compze.Tessaging met the race in CI on its own connections, and Compze.Infrastructure then measured it
  in Npgsql on 2026-12-24: 1 of 13,971 opens, each cancelled within 60 microseconds of a fake server's receiving the
  handshake's first message. It hasn't been seen in DbPool, whose code let the `NpgsqlException` through.
- **What it spares DbPool's users:** a caller that cancels an open would take the `NpgsqlException` for a failure. The DbPool service
  wouldn't, as with `windows-cancelled-name-lookup-is-a-socket-exception` above.
- **The other drivers:** as Compze.Infrastructure found the same day, MySqlConnector turns any failure to connect while its
  caller's token is cancelled into an `OperationCanceledException` itself, and SqlClient on Windows doesn't use .NET's
  sockets: for them it never fires. Nor does it for Npgsql after the handshake, whose reads ignore the token until the
  connection is open.
- **Depends on:** .NET reporting the race as a `SocketException` with that code, and the driver keeping it among the inner
  exceptions.
- **Fails:** if .NET or Npgsql reports the race another way, a cancelled open fails with that exception again, as before the
  workaround. If something other than the cancellation aborts the read just as the caller cancels, that counts as the
  caller's cancellation too.
- **Could replace it:** nothing on our side; a .NET that reports the race as a cancellation makes the workaround never fire.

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

### `windows-port-tracker-fails-a-random-port`: a connect or a listener whose port Windows picks

- **Does:** tries once more, on a new socket, when a socket whose port Windows picks fails with
  `SocketError.NoBufferSpaceAvailable` (WSAENOBUFS, 10055), as when no port is free:
  - **Connects of the pools to the DbPool service:** `BlockingConnect.AddressConnector.Connect`, in
    `src/Compze.DbPool.ServiceClient/_private/Connecting/BlockingConnect.AddressConnector.cs`, at once, once for each
    address of the service's machine. It writes a line to standard error.
  - **Listeners at port 0:** `TcpListenerBX.StartNew`, in `src/Compze.DbPool.Service/_private/Listening/TcpListenerBX.cs`. The
    DbPool service listens through it, and so do the listeners of the service's specifications.
- **Works around:** a defect in Windows' flow steering engine (`fse.sys`), whose port tracker is on where
  `PortTrackerEnabledMode` is 2, as with Hyper-V. When Windows picks a port at random and the pick is 65535, the number wraps to 0,
  the tracker rejects that, and the bind or connect fails as if no port were free. Windows then logs event 4231, at most once a
  day. The analysis is on the topic [Why Windows says the ports ran out](cloyt:topic?id=234f21448098458793ffdcbd0790bdeb).
  Compze.Tessaging works around it for its listeners, in an entry of the same name.
- **What was measured,** on 2026-12-29 on Magnus's machine (Windows 11, build 26300), on 127.0.0.1, with 200 to 260 of the 16,384
  dynamic ports in use:

  | How Windows picked the ports | Sockets | Failed with 10055 | Second tries that succeeded |
  |---|---|---|---|
  | At random (`SO_RANDOMIZE_PORT`), for connects | 300,000 | 22 | 22 |
  | At random (`SO_RANDOMIZE_PORT`), for binds to port 0 | 300,000 | 25 | 25 |
  | As it does by itself, for connects | 475,000 | 0 | |
  | As it does by itself, for binds to port 0 | 300,000 | 0 | |
  | As it does by itself, for connects and binds to port 0 beside each other | 600,000 | 0 | |

  By itself, Windows hands out one port after the other, and passes 65535 over unharmed. Now and then it jumps to another port,
  and goes on from there. That such a jump is a random pick, which can fail, is a guess that fits: it would make the failure as
  rare as it is.
- **How it was found:** in Cloyt's gate on 2026-12-29, a process's first connect to its DbPool service failed so, with 873 dynamic
  ports in use, and Windows logged event 4231 at that time. The process gave up with `DbPoolServiceNotFoundException`, though
  the service ran.
- **What a connect throws when no port is free,** measured on 2026-12-29 on GitHub's Windows runner (Windows Server 2025, build
  26100), whose range of dynamic ports was narrowed to 255 and then used up:

  | What used up the ports | The error | For which connects |
  |---|---|---|
  | Open connections, or listeners at port 0 | `SocketError.NoBufferSpaceAvailable` (10055), as for the defect | All |
  | Connections to one address that wait out their close (TIME_WAIT) | `SocketError.AddressAlreadyInUse` (10048) | Those to that address and port |

  So 10055 doesn't show which of the two it was: the defect or a shortage. Windows documents it for a lack of buffer space too.
- **What it doesn't cover:**
  - `Status.StatusCommand`, whose user can run it again
  - the service's web pages at port 0, which Kestrel binds
  - the connections to the SQL servers, which the drivers make
- **Depends on:** Windows failing only the one pick, so that the second gets another port.
- **Fails:** when no port is free, the second try fails too.
  - **A connect** is then made again every 200 milliseconds, as after any failure, for the 5 or 30 seconds that a request may
    take. After that, `DbPoolServiceClient` throws a `DbPoolServiceUnreachableException`, whose message has the error, and says
    that it can happen when no port is free.
  - **A listener** throws what Windows returned.
- **What the specifications cover:** none can make Windows pick port 65535. The client's second connect is specified in
  `FailingConnects.A_blocking_connect`, over a network that fails the first one. No specification covers the listener's second try.
- **Could replace it:** nothing on our side. If Windows fixes the defect, a connect that fails so can wait 200 milliseconds before the next,
  as after any other failure.
