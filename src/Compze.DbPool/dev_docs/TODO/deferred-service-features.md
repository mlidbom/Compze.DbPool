# Deferred work on the shared DbPool service

The service runs as a .NET tool and lends databases on a trusted network. Its configuration selects up to one instance
of each SQL engine. The client connection holds a pool open, and each reservation has a time limit.
[Service and installation](../../../Compze.DbPool.Service/README.md)

The original scope left these capabilities open:

- MSI or WinGet distribution on Windows and native service packaging on Linux.
- Explicit renewal of a reservation before it expires.
- Persistent named sandboxes and multiple instances of one SQL engine behind a service.
- Authenticated, encrypted transport if the service is to be used across an untrusted network. Reservation replies carry
  the database credentials.
