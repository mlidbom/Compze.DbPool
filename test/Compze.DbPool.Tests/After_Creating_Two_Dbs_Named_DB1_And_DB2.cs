using Compze.DbPool.Tests.Infrastructure.XUnit;
using Compze.Must;


namespace Compze.DbPool.Tests;

public class After_Creating_Two_Dbs_Named_DB1_And_DB2 : DbPoolTestBase
{
   const string Db1 = "LocalDBManagerTests_After_creating_connection_Db1";
   const string Db2 = "LocalDBManagerTests_After_creating_connection_Db2";

   [PCT] public void Connection_to_Db1_can_be_opened_and_used()
   {
      UseConnection(Db1,
                    Pool,
                    connection =>
                    {
                       using var command = connection.CreateCommand();
                       command.CommandText = "select '1'";
                       command.ExecuteScalar().Must().Be("1");
                    });
   }

   [PCT] public void Connection_to_Db2_can_be_opened_and_used()
   {
      UseConnection(Db2,
                    Pool,
                    connection =>
                    {
                       using var command = connection.CreateCommand();
                       command.CommandText = "select '1'";
                       command.ExecuteScalar().Must().Be("1");
                    });
   }

   [PCT] public void Each_connection_opened_for_Db1_is_to_the_same_database() =>
      GetDatabaseName(Db1, Pool).Must().Be(GetDatabaseName(Db1, Pool));

   [PCT] public void Repeated_calls_to_GetDatabase_for_Db1_return_equal_handles() =>
      Pool.GetDatabase(Db1).Equals(Pool.GetDatabase(Db1)).Must().BeTrue();

   [PCT] public void The_database_of_Db1_does_not_equal_the_database_of_Db2() =>
      Pool.GetDatabase(Db1).Equals(Pool.GetDatabase(Db2)).Must().BeFalse();

   [PCT] public void Each_connection_opened_for_Db2_is_to_the_same_database() =>
      GetDatabaseName(Db2, Pool).Must().Be(GetDatabaseName(Db2, Pool));

   [PCT] public void The_Db1_database_is_another_than_the_Db2_database() =>
      GetDatabaseName(Db1, Pool).Must().NotBe(GetDatabaseName(Db2, Pool));

   [PCT] public void Using_disposed_pool_throws_Exception()
   {
      var disposedPool = CreatePool();
      disposedPool.Dispose();
      var exception = disposedPool.Invoking(action: _ => disposedPool.GetDatabase(Db1))
                                  .Must().Throw<Exception>();
      exception.Which.Message.ToUpperInvariant().Must().Contain("DISPOSED");
   }
}
