using Compze.DbPool._internal;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.ServiceClient._internal;

///<summary>Creates the <see cref="IDatabaseLender"/>s of the PostgreSQL, MySQL and SQL Server providers: their pools reserve their databases<br/>
/// from the DbPool service of this process: <see cref="ConfiguredDbPoolService"/>.</summary>
static class DbPoolServiceLenders
{
   ///<summary>The lender of a pool on <paramref name="engine"/> whose reservations last <paramref name="reservationLength"/>, whose borrowers<br/>
   /// connect through <paramref name="driverPools"/>. As the process lets go of its idle connections to a database the pool returned, it runs<br/>
   /// <paramref name="closeIdleConnectionsToEachDatabase"/>, the pool's creator's: see <see cref="DriverPoolsOfLentDatabases.Returning"/>.</summary>
   internal static IDatabaseLender For(SqlEngine engine, TimeSpan reservationLength, DriverPoolsOfLentDatabases driverPools, Action<string>? closeIdleConnectionsToEachDatabase) =>
      new DbPoolServiceLender(DbPoolServiceClient.Of(ConfiguredDbPoolService.OfThisProcess), engine, reservationLength, driverPools, closeIdleConnectionsToEachDatabase);
}
