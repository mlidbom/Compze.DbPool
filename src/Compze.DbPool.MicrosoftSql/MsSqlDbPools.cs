using Compze.DbPool._internal;
using Compze.DbPool.MicrosoftSql._private;
using Compze.DbPool.ServiceClient._internal;
using Microsoft.Data.SqlClient;

namespace Compze.DbPool.MicrosoftSql;

///<summary>Creates the <see cref="IDbPool"/>s of SQL Server databases: <c>IDbPool.NewMsSql()</c>.</summary>
public static class MsSqlDbPools
{
   extension(IDbPool)
   {
      ///<summary>A pool of SQL Server databases from the DbPool service the test project's build property <c>CompzeDbPoolService</c> names,<br/>
      /// such as <c>192.168.0.11:7531</c>, else the one on this machine, whose reservations last <paramref name="reservationLength"/>, else<br/>
      /// 65 seconds, or 10 minutes when a debugger is attached as the pool is created, so that a test stopped at a breakpoint keeps its databases.</summary>
      ///<param name="reservationLength">How long the pool reserves each database, from the first connection open or request to share it.</param>
      ///<param name="durability">Whether a commit to the pool's databases returns before or after the server has it on disk:<br/>
      /// <see cref="CommitDurability.Fastest"/>, the fastest the DbPool service can give, unless given.</param>
      public static IDbPool<SqlConnection> NewMsSql(TimeSpan? reservationLength = null, CommitDurability durability = CommitDurability.Fastest)
      {
         return DbPool<SqlConnection>.ReservingFrom(length => DbPoolServiceLenders.For(SqlEngine.MicrosoftSql, durability, length, MsSqlDriverPools.OfThisProcess),
                                                               reservationLength);
      }
   }
}
