# Compze.DbPool.ServiceClient

How the PostgreSQL, MySQL and SQL Server providers of [Compze.DbPool](https://www.nuget.org/packages/Compze.DbPool) reserve
their databases from a [DbPool service](https://github.com/mlidbom/Compze.DbPool/blob/main/src/Compze.DbPool.Service/README.md). Take a dependency on the
provider of your engine, such as [Compze.DbPool.PostgreSql](https://www.nuget.org/packages/Compze.DbPool.PostgreSql), rather
than on this package: its one public type is the exception below.

## Where the service is

A test project names the machine its service runs on, and the port the service listens at, in the build property
`CompzeDbPoolService`: in its project file, or in a `Directory.Build.props` for every project of a repository.

```xml
<PropertyGroup>
  <CompzeDbPoolService>192.168.0.11:7531</CompzeDbPoolService>
</PropertyGroup>
```

This package's build file puts the setting in the project's `runtimeconfig.json`, so it goes wherever the test assembly goes,
and a test project that references the package through a provider gets it too. Without it, the tests look for a service on
their own machine, at port 7531. A setting that isn't `host:port` fails the pool's creation, naming where it came from.

A setting committed to a repository applies on every machine that builds it, CI's too. Where CI runs a service of its own, set
it only outside CI, such as with `Condition="'$(GITHUB_ACTIONS)' != 'true'"` on the property, or in a file each developer keeps
out of git, imported from `Directory.Build.props`.

When no service is found on the test's own machine and one is installed there, as the Windows service or the scheduled task
`Compze.DbPool.Service`, the message says how to start it.

## When there is no service

The first time a process looks for the service, a reservation fails at once with `DbPoolServiceNotFoundException` when it finds
none:

- every address of the service's machine refused the connection
- the machine's name doesn't resolve
- what answered is no DbPool service of this version

Windows reports a refused connection after about 2 seconds. The message says which it was, and how to start a service if none runs. Catch the exception to tell your own users how to start the
service you use.

**Any other failure doesn't show whether the service runs.** Nothing may answer, as when the service's machine is switched off or a
firewall drops the connection. The connection may also fail on the test's own machine, as when no port is free there. The
reservation then tries for 5 seconds, and fails with another exception. If something accepts the connection and gives no answer,
the reservation waits for 45 seconds.

Once the process has found the service, it waits 30 seconds for one that restarts.

Each message says what happened at each address of the service's machine. A cause that it names is one that is possible, not
known.

## The protocol

A pool and its service talk over TCP: a connection for each request, which carries the request and the service's answer,
each a JSON message after its length. A client and service can be upgraded in either order while their protocol versions
match. The service refuses a request with a different protocol version and reports both versions. From 0.26.0-alpha
onward, a client opening a pool sends its process name, id and machine so the service can identify the processes holding
databases when a reservation times out. The synchronous reservation, as a
test's first `OpenConnection`, needs no thread-pool thread at all: it connects, writes and reads with blocking sockets,
whose own timeouts end a wait for a service that stops answering.

## License

Apache-2.0
