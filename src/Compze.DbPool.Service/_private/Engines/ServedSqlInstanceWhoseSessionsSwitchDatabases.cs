using System.Data.Common;
using Compze.DbPool._internal.Connections;
using Compze.Threading.Tasks;

namespace Compze.DbPool.Service._private.Engines;

///<summary>A SQL instance whose sessions switch from one database to another, SQL Server's and MySQL's: the service works in a database on a<br/>
/// pooled session to the master database, which it switches into the database and back out. So it starts no session for its work in a<br/>
/// database, and leaves none idle there.</summary>
abstract class ServedSqlInstanceWhoseSessionsSwitchDatabases : ServedSqlInstance
{
   protected ServedSqlInstanceWhoseSessionsSwitchDatabases(string masterConnectionString) : base(masterConnectionString) {}

   ///<summary>On a pooled connection to the master database, switched into the database and back out, so that the pooled session leaves the<br/>
   /// database as it goes back to the pool: idle there, it would keep the drop of a retired database waiting, as it would SQL Server's reset,<br/>
   /// turning read-committed snapshot isolation back on. One that fails on the way leaves the pool, with every idle session of the pool: it<br/>
   /// may be left in the database.</summary>
   ///<remarks>MySqlConnector leaves a session that a statement switched into another database there, idle in its pool, until it resets the<br/>
   /// session as it hands it out again: dev_docs/Misc-Exploration/which-database-a-pooled-mysql-session-is-in-after-a-use.cs.</remarks>
   protected sealed override async Task InTheDatabaseAsync(string databaseName, Func<DbConnection, Task> work, CancellationToken cancellationToken)
   {
      var connection = NewConnectionToTheMasterDatabase();
      await using(connection.caf())
      {
         try
         {
            await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
            await ExecuteEachAsync(connection, [StatementSwitchingInto(databaseName)], cancellationToken).caf();
            await work(connection).caf();
            await ExecuteEachAsync(connection, [StatementSwitchingInto(MasterDatabase)], cancellationToken).caf();
         }
         catch
         {
            ClearThePoolOf(connection);
            throw;
         }
      }
   }

   ///<summary>The statement that switches a session into the database <paramref name="databaseName"/>.</summary>
   protected abstract string StatementSwitchingInto(string databaseName);

   ///<summary>The database the service's connections to the master database connect to, which a session goes back into once the work in<br/>
   /// another is done.</summary>
   protected abstract string MasterDatabase { get; }

   ///<summary>Closes the idle connections of the driver's pool that <paramref name="connection"/> is from, and <paramref name="connection"/><br/>
   /// itself once it is disposed.</summary>
   protected abstract void ClearThePoolOf(DbConnection connection);
}
