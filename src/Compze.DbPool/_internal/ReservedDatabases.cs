using System.Data.Common;
using Compze.DbPool._private;

namespace Compze.DbPool._internal;

///<summary>What the databases' packages do with the <see cref="IReservedDatabase{TConnection}"/>s of their pools.</summary>
static class ReservedDatabases
{
   ///<summary><paramref name="database"/>, whose connections open with <paramref name="settings"/> too: what the databases' packages'<br/>
   /// <c>WithConnectionSettings</c> returns.</summary>
   internal static IReservedDatabase<TConnection> WithConnectionSettings<TConnection>(IReservedDatabase<TConnection> database, ConnectionSettings settings) where TConnection : DbConnection =>
      database is IReservedDatabaseOfAPool<TConnection> ofAPool
         ? ofAPool.WithConnectionSettings(settings)
         : throw new ArgumentException($"{database} is no database of a DbPool's: only those take connection settings.", nameof(database));
}
