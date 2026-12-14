using Compze.DbPool._internal;
using Compze.DbPool.MicrosoftSql._private;
using Compze.DbPool.ServiceClient._internal;
using Microsoft.Data.SqlClient;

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
      ///<param name="durability">Whether a commit to the pool's databases returns before or after the server has it on disk:<br/>
      /// <see cref="CommitDurability.Fastest"/>, the fastest the DbPool service can give, unless given.</param>
      public static IDbPool<SqlConnection> MsSql(TimeSpan? reservationLength = null, CommitDurability durability = CommitDurability.Fastest)
      {
         //review-naming: IDbPool.MsSql, chosen by Claude, 2026-12-05, as DbPool becomes its own fproj.
         return DbPool<SqlConnection>.ReservingFrom(length => DbPoolServiceLenders.For(SqlEngine.MicrosoftSql, durability, length, MsSqlDriverPools.OfThisProcess),
                                                               reservationLength);
      }
   }
}
