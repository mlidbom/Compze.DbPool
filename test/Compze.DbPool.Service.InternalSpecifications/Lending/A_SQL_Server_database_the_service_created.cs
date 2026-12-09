using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;

namespace Compze.DbPool.Service.InternalSpecifications.Lending;

///<summary>A SQL Server database the service created to lend. SQL Server Express, and so LocalDB, creates a database with AUTO_CLOSE on,<br/>
/// whatever the model database has, and other editions with it off: only on those two does a database the service failed to set shut down<br/>
/// as its last connection closes, so only there does this specification tell.</summary>
public class A_SQL_Server_database_the_service_created : DbPoolServiceSpecification
{
   bool _autoCloseIsOn;

   protected override async Task InitializeAsyncInternal()
   {
      Assert.SkipUnless(Instance.Layer == SqlLayer.MsSql, "Only SQL Server shuts a database down as its last connection closes.");
      await base.InitializeAsyncInternal();
      _autoCloseIsOn = await Instance.AutoCloseIsOnInAsync(await ConnectionStringOfTheDatabaseLentAsync(NewPool(), "created"));
   }

   [PCT] public void stays_open_when_its_last_connection_closes() => _autoCloseIsOn.Must().BeFalse();
}
