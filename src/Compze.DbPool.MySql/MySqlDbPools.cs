using Compze.DbPool._internal;
using Compze.DbPool.MySql._private;
using Compze.DbPool.ServiceClient._internal;
using MySqlConnector;

namespace Compze.DbPool.MySql;

///<summary>Creates the <see cref="IDbPool"/>s of MySQL databases: <c>IDbPool.MySql()</c>.</summary>
public static class MySqlDbPools
{
   extension(IDbPool)
   {
      ///<summary>A pool of MySQL databases from the DbPool service the test project's build property <c>CompzeDbPoolService</c> names,<br/>
      /// such as <c>192.168.0.11:7531</c>, else the one on this machine, whose reservations last <paramref name="reservationLength"/>, else<br/>
      /// 65 seconds, or 10 minutes when a debugger is attached as the pool is created, so that a test stopped at a breakpoint keeps its databases.</summary>
      ///<param name="reservationLength">How long the pool reserves each database, from the first call for its reservation name.</param>
      public static IDbPool<MySqlConnection> MySql(TimeSpan? reservationLength = null)
      {
         //review-naming: IDbPool.MySql, chosen by Claude, 2026-12-05, as DbPool becomes its own fproj.
         return DbPool<MySqlConnection>.ReservingFrom(length => DbPoolServiceLenders.For(SqlEngine.MySql, length, MySqlDriverPools.OfThisProcess),
                                                               reservationLength);
      }
   }
}
