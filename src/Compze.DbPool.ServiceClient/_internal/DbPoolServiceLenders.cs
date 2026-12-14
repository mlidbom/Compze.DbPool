using System.Data.Common;
using Compze.DbPool._internal;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.ServiceClient._internal;

///<summary>Creates the <see cref="IDatabaseLender{TConnection}"/>s of the PostgreSQL, MySQL and SQL Server providers: their pools reserve their<br/>
/// databases from the DbPool service of this process: <see cref="ConfiguredDbPoolService"/>.</summary>
static class DbPoolServiceLenders
{
   ///<summary>The lender of a pool on <paramref name="engine"/> whose reservations last <paramref name="reservationLength"/>, whose databases commit<br/>
   /// with <paramref name="durability"/>, and whose connections open through <paramref name="driverPools"/>.</summary>
   internal static IDatabaseLender<TConnection> For<TConnection>(SqlEngine engine, CommitDurability durability, TimeSpan reservationLength, DriverPoolsOfLentDatabases<TConnection> driverPools)
      where TConnection : DbConnection =>
      new DbPoolServiceLender<TConnection>(DbPoolServiceClient.Of(ConfiguredDbPoolService.OfThisProcess), engine, durability, reservationLength, driverPools);
}
