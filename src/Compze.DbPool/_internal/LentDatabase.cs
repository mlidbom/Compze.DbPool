using System.Data.Common;

namespace Compze.DbPool._internal;

///<summary>A database an <see cref="IDatabaseLender{TConnection}"/> lent a <see cref="IDbPool"/>, reserved for the pool and empty: it makes the<br/>
/// connections to it, from the connection string its lender keeps to itself.</summary>
abstract class LentDatabase<TConnection> where TConnection : DbConnection
{
   protected LentDatabase(string name) => Name = name;

   ///<summary>The database's name on its server, for the pool's messages.</summary>
   internal string Name { get; }

   ///<summary>A new connection to the database, not yet open, with <paramref name="settings"/>.</summary>
   internal abstract TConnection NewConnection(ConnectionSettings settings);

   ///<summary><paramref name="connection"/>, which <see cref="NewConnection"/> made with <paramref name="settings"/>, has opened: the lender notes the<br/>
   /// session of the driver's pool it got, which it has the server reset before it returns the database.</summary>
   internal abstract void Opened(TConnection connection, ConnectionSettings settings);

   ///<summary>The exception to throw for <paramref name="failure"/>, a connection that <see cref="NewConnection"/> made failing to open, with<br/>
   /// <paramref name="failure"/> inside: when the lender knows why better than the driver says, such as that the server refused a Windows login<br/>
   /// the lender lent. Else null, and the driver's exception stands.</summary>
   internal abstract Exception? ExplainedFailureToOpen(Exception failure);
}
