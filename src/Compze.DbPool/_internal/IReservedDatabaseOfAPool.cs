using System.Data.Common;

namespace Compze.DbPool._internal;

///<summary>An <see cref="IReservedDatabase{TConnection}"/> of a DbPool's, which takes the settings of a driver's connection string that its<br/>
/// database's package hands it.</summary>
interface IReservedDatabaseOfAPool<TConnection> : IReservedDatabase<TConnection> where TConnection : DbConnection
{
   ///<summary>The same database, whose connections open with its settings, then <paramref name="settings"/>.</summary>
   IReservedDatabase<TConnection> WithConnectionSettings(ConnectionSettings settings);
}
