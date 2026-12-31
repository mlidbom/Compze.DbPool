using System.Data.Common;
using Compze.DbPool._internal;

namespace Compze.DbPool._private;

///<summary>An <see cref="IReservedDatabase{TConnection}"/> of a DbPool's, which takes the settings of a driver's connection string that its<br/>
/// database's package hands it.</summary>
interface IReservedDatabaseOfAPool<TConnection> : IReservedDatabase<TConnection> where TConnection : DbConnection
{
   ///<summary>The same database, whose connections open with its settings, then <paramref name="settings"/>.</summary>
   IReservedDatabase<TConnection> WithConnectionSettings(ConnectionSettings settings);
}
