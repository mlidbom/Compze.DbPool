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

   ///<summary>Whether the physical connection of a connection to <paramref name="database"/>, opened and closed, is still open once the server<br/>
   /// has had a moment to end it, as a connection outside the provider's pool sees it.</summary>
   ///<remarks>Not whether the next connection gets the same one: the provider's pool may hold other sessions of the database, as the process<br/>
   /// keeps them across its pools' reservations, and Npgsql hands its idle sessions out first in, first out.</remarks>
   bool ThePhysicalConnectionOfAConnectionClosedStaysOpen(IReservedDatabase database)
   {
      string physicalConnection;
      using(var connection = database.OpenConnection()) physicalConnection = SessionsOfTheServer.PhysicalConnectionOf(connection);
      using var observer = DatabaseOutsideTheProvidersPool(ReservationName).OpenConnection();
      return SessionsOfTheServer.IsOpenOnceTheServerHasHadAMomentToEndIt(physicalConnection, observer);
   }

   [PCT] public void closing_a_connection_with_no_settings_leaves_its_physical_connection_open_in_the_providers_pool() =>
      ThePhysicalConnectionOfAConnectionClosedStaysOpen(Pool.DatabaseFor(ReservationName)).Must().BeTrue();

   [PCT] public void closing_a_connection_with_pooling_off_ends_its_physical_connection() =>
      ThePhysicalConnectionOfAConnectionClosedStaysOpen(DatabaseOutsideTheProvidersPool(ReservationName)).Must().BeFalse();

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
