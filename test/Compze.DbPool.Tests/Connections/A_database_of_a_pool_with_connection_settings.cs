using Compze.Must;
using Compze.DbPool.Tests.Infrastructure.Matrix;
using Compze.DbPool.Tests.Infrastructure.XUnit;
using Xunit;
using static Compze.Must.MustActions;

namespace Compze.DbPool.Tests.Connections;

///<summary>A database of a pool whose connections open with settings of the provider's connection strings, which the consumer gives through its<br/>
/// SQL layer's <c>WithConnectionSettings</c>: the pool applies them to the connection string it was lent, which it never tells.</summary>
public class A_database_of_a_pool_with_connection_settings : DbPoolTestBase
{
   const string ReservationName = "opened with connection settings";

   ///<summary>The physical connections of two connections to <paramref name="database"/>, opened one after the other, each closed before the next opens.</summary>
   static IReadOnlyList<string> PhysicalConnectionsOfTwoConnectionsOpenedOneAfterTheOther(IReservedDatabase database) =>
   [
      ..Enumerable.Range(0, 2).Select(_ =>
      {
         using var connection = database.OpenConnection();
         return SessionsOfTheServer.PhysicalConnectionOf(connection);
      })
   ];

   [PCT] public void two_connections_opened_one_after_the_other_with_no_settings_are_one_physical_connection_of_the_providers_pool() =>
      PhysicalConnectionsOfTwoConnectionsOpenedOneAfterTheOther(Pool.DatabaseFor(ReservationName)).Must().Satisfy(it => it[0] == it[1]);

   [PCT] public void two_connections_opened_one_after_the_other_with_pooling_off_are_two_physical_connections() =>
      PhysicalConnectionsOfTwoConnectionsOpenedOneAfterTheOther(DatabaseOutsideTheProvidersPool(ReservationName)).Must().Satisfy(it => it[0] != it[1]);

   [PCT] public void settings_that_name_another_database_throw() =>
      Invoking(() => WithConnectionSettings(Pool.DatabaseFor(ReservationName), it => it["Database"] = "another_database")).Must().Throw<ArgumentException>();

   [PCT] public void settings_that_have_an_open_connection_tell_its_password_throw() =>
      Invoking(() => WithConnectionSettings(Pool.DatabaseFor(ReservationName), it => it["Persist Security Info"] = true)).Must().Throw<ArgumentException>();

   ///<summary>The process has the server reset each session the driver keeps before it returns a database, with the reset the driver sends as<br/>
   /// it hands a pooled session out again. SqlClient always resets.</summary>
   [PCT] public void settings_that_have_the_driver_hand_out_a_pooled_session_unreset_throw()
   {
      Assert.SkipWhen(TestEnv.SqlLayer == SqlLayer.MsSql, "SqlClient has no setting that turns its reset of a pooled session off.");
      Invoking(() => WithConnectionSettings(Pool.DatabaseFor(ReservationName), it =>
      {
         if(TestEnv.SqlLayer == SqlLayer.PgSql) it["No Reset On Close"] = true;
         else it["Connection Reset"] = false;
      })).Must().Throw<ArgumentException>();
   }
}
