using Compze.DbPool._internal;
using Compze.DbPool.MicrosoftSql._private;
using Compze.DbPool.ServiceClient._internal;

namespace Compze.DbPool.MicrosoftSql;

///<summary>Creates the <see cref="IDbPool"/>s of SQL Server databases: <c>IDbPool.MsSql()</c>.</summary>
public static class MsSqlDbPools
{
   extension(IDbPool)
   {
      ///<summary>A pool of SQL Server databases from the DbPool service the test project's build property <c>CompzeDbPoolService</c> names,<br/>
      /// such as <c>192.168.0.11:7531</c>, else the one on this machine, whose reservations last <paramref name="reservationLength"/>, else<br/>
      /// 65 seconds, or 10 minutes when a debugger is attached as the pool is created, so that a test stopped at a breakpoint keeps its databases.</summary>
      ///<param name="reservationLength">How long the pool reserves each database, from the first call for its reservation name.</param>
      ///<param name="closeIdleConnectionsToEachDatabase">Runs with the connection string of each database the pool was lent, once the process lets go of its idle<br/>
      /// connections to it: a process keeps those to the 16 SQL Server databases it returned last, for its next borrower of one to reuse, and<br/>
      /// lets go of a database's once it has returned 16 others since. For a process that connects to it through connection strings of its own,<br/>
      /// derived from that one, to close its idle connections in their pools, as DbPool does in the driver's pool for the connection string itself.</param>
      public static IDbPool MsSql(TimeSpan? reservationLength = null, Action<string>? closeIdleConnectionsToEachDatabase = null)
      {
         //review-naming: IDbPool.MsSql, chosen by Claude, 2026-12-05, as DbPool becomes its own fproj, and its closeIdleConnectionsToEachDatabase,
         //   chosen by Claude, 2026-12-06, as a process keeps its connections to the SQL Server databases it returned last.
         return _internal.DbPool.ReservingFrom(length => DbPoolServiceLenders.For(SqlEngine.MicrosoftSql, length, MsSqlDriverPools.OfThisProcess, closeIdleConnectionsToEachDatabase),
                                               reservationLength);
      }
   }
}
