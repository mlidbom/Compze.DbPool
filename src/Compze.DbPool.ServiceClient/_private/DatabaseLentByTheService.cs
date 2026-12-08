using System.Data.Common;
using Compze.DbPool._internal;
using Compze.DbPool.ServiceClient._internal;
using Compze.Threading.ResourceAccess;

namespace Compze.DbPool.ServiceClient._private;

///<summary>A database the DbPool service lent a pool, or that the pool joined: it connects with the connection string the service lent, which<br/>
/// it keeps to itself, through the driver pools of this process.</summary>
sealed class DatabaseLentByTheService<TConnection> : LentDatabase<TConnection> where TConnection : DbConnection
{
   readonly DriverPoolsOfLentDatabases<TConnection> _driverPools;

   ///<summary>The connection string the service lent, with the settings of the driver's pool that the provider sets for every borrower:<br/>
   /// <see cref="Driver{TConnection}.ConnectionStringOfABorrower"/>.</summary>
   readonly string _connectionString;

   ///<summary>The connection string of each set of settings its connections opened with: so that an opening doesn't make it again.</summary>
   readonly IThreadShared<Dictionary<ConnectionSettings, string>> _connectionStrings = IThreadShared.New(new Dictionary<ConnectionSettings, string>());

   internal DatabaseLentByTheService(string name, string connectionString, DriverPoolsOfLentDatabases<TConnection> driverPools) : base(name)
   {
      _connectionString = connectionString;
      _driverPools = driverPools;
   }

   internal override TConnection NewConnection(ConnectionSettings settings) => _driverPools.Driver.NewConnection(ConnectionStringWith(settings));

   internal override void Opened(TConnection connection, ConnectionSettings settings) => _driverPools.Opened(_connectionString, ConnectionStringWith(settings), connection);

   internal override Exception? ExplainedFailureToOpen(Exception failure) => _driverPools.Driver.ExplainedFailureToOpen(_connectionString, failure);

   ///<summary>Has the server reset the sessions its driver pools keep, as its pool returns it: see <see cref="DriverPoolsOfLentDatabases{TConnection}.Returning"/>.</summary>
   internal void Returning() => _driverPools.Returning(Name, _connectionString);

   ///<summary>Closes the idle connections of its driver pools, as its pool returns it past the end of its reservation, and the service retires it:<br/>
   /// see <see cref="DriverPoolsOfLentDatabases{TConnection}.ReturningRetired"/>.</summary>
   internal void ReturningRetired() => _driverPools.ReturningRetired(_connectionString);

   string ConnectionStringWith(ConnectionSettings settings) =>
      _connectionStrings.Locked(it => it.TryGetValue(settings, out var connectionString)
                                         ? connectionString
                                         : it[settings] = _driverPools.Driver.ConnectionStringWith(_connectionString, settings));
}
