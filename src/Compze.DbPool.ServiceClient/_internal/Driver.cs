using System.Data;
using System.Data.Common;
using System.Globalization;
using Compze.DbPool._internal;

namespace Compze.DbPool.ServiceClient._internal;

///<summary>A database's driver, such as SqlClient, as DbPool's client uses it: its connections, its connection strings, and the pools it keeps<br/>
/// of its connections, one for each connection string. Each SQL layer's package has one.</summary>
abstract class Driver<TConnection> where TConnection : DbConnection
{
   ///<summary>The connection string a borrower of a database gets: the one the service lent, <paramref name="lentConnectionString"/>, with the<br/>
   /// settings of the driver's pool that the provider sets for every borrower, whatever service lent it.</summary>
   internal virtual string ConnectionStringOfABorrower(string lentConnectionString) => lentConnectionString;

   ///<summary>The keywords of the driver's connection strings that the pool decides, as its connection string builder writes them: the server,<br/>
   /// the database and the login, whether an open connection tells its password, and whether the driver resets a pooled session as it hands<br/>
   /// it out again, which the reset before a database's return relies on. A consumer's settings can't change them.</summary>
   protected abstract IReadOnlyList<string> KeywordsThePoolDecides { get; }

   ///<summary>The settings a consumer set on <paramref name="builder"/>, the driver's connection string builder, which was empty: see<br/>
   /// <see cref="ConnectionSettings.SetOn"/>.</summary>
   internal ConnectionSettings SettingsSetOn(DbConnectionStringBuilder builder) => ConnectionSettings.SetOn(builder, KeywordsThePoolDecides);

   ///<summary><paramref name="connectionString"/>, with <paramref name="settings"/>.</summary>
   internal string ConnectionStringWith(string connectionString, ConnectionSettings settings)
   {
      if(settings.IsNone) return connectionString;
      var builder = BuilderOf(connectionString);
      settings.ApplyTo(builder);
      return builder.ConnectionString;
   }

   ///<summary>The driver's connection string builder, holding <paramref name="connectionString"/>.</summary>
   protected abstract DbConnectionStringBuilder BuilderOf(string connectionString);

   ///<summary>A new connection of the driver's, not yet open.</summary>
   internal abstract TConnection NewConnection(string connectionString);

   ///<summary>What names the session of the driver's pool that <paramref name="openConnection"/> got, for as long as the driver keeps it: a new<br/>
   /// session has a name never seen before. Read without a round trip.</summary>
   internal abstract string SessionOf(TConnection openConnection);

   ///<summary>Closes the idle connections of the driver's pool for <paramref name="connectionString"/>: a connection in use is closed once its<br/>
   /// user returns it to the pool.</summary>
   internal abstract void ClearPool(string connectionString);

   ///<summary>Runs a statement on <paramref name="connection"/>, a connection from the driver's pool, which the driver sends the reset of its session<br/>
   /// with: false when the session had ended, as one the server ended while it sat idle in the pool, which Npgsql hands out as it is: the<br/>
   /// statement fails, and the driver closes the connection.</summary>
   internal static bool TryToResetTheSessionOf(TConnection connection)
   {
      using var command = connection.CreateCommand();
      command.CommandText = "SELECT 1";
      try
      {
         command.ExecuteScalar();
         return true;
      }
      catch(DbException) when(connection.State != ConnectionState.Open)
      {
         return false;
      }
   }

   ///<summary>The sessions of the driver's pool for <paramref name="connectionString"/> left once those the process kept, <paramref name="kept"/>,<br/>
   /// are checked, as a pool of the process is lent their database again: without those the server ended meanwhile. By default, all of them:<br/>
   /// the driver checks a pooled session as it hands it out, and opens a new one in the place of one that ended, as SqlClient checks its<br/>
   /// connection and MySqlConnector resets its session.</summary>
   internal virtual IReadOnlySet<string> SessionsLeftOnceThoseKeptAreChecked(string connectionString, IReadOnlySet<string> kept) => kept;

   ///<summary>Whether the connections of <paramref name="connectionString"/> come from a pool of the driver's: unless it turns <c>Pooling</c> off.</summary>
   internal bool IsPooled(string connectionString) =>
      !BuilderOf(connectionString).TryGetValue("Pooling", out var pooling) || Convert.ToBoolean(pooling, CultureInfo.InvariantCulture);
}
