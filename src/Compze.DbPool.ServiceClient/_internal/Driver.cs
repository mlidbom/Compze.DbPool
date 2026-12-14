using System.Data;
using System.Data.Common;
using System.Globalization;
using Compze.DbPool._internal;
using Compze.Threading.Tasks;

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
      Apply(settings, builder);
      return builder.ConnectionString;
   }

   ///<summary>Sets <paramref name="settings"/> on <paramref name="lent"/>, the builder of a connection string a DbPool service lent: by default,<br/>
   /// each in the place of what the service lent.</summary>
   protected virtual void Apply(ConnectionSettings settings, DbConnectionStringBuilder lent) => settings.ApplyTo(lent);

   ///<summary>The driver's connection string builder, holding <paramref name="connectionString"/>.</summary>
   protected abstract DbConnectionStringBuilder BuilderOf(string connectionString);

   ///<summary>A new connection of the driver's, not yet open.</summary>
   internal abstract TConnection NewConnection(string connectionString);

   ///<summary>The exception to throw for <paramref name="failure"/>, a connection with <paramref name="connectionString"/>, which a DbPool<br/>
   /// service lent, failing to open, with <paramref name="failure"/> inside: when the driver's exception leaves out why, as when the server<br/>
   /// refused the Windows login a service lends a process on its own machine. Else null, and the driver's exception stands: by default,<br/>
   /// as only SQL Server's connections log in as a Windows account.</summary>
   internal virtual Exception? ExplainedFailureToOpen(string connectionString, Exception failure) => null;

   ///<summary>What names the session of the driver's pool that <paramref name="openConnection"/> got, for as long as the driver keeps it: a new<br/>
   /// session has a name never seen before. Read without a round trip.</summary>
   internal abstract string SessionOf(TConnection openConnection);

   ///<summary>Closes the idle connections of the driver's pool for <paramref name="connectionString"/>: a connection in use is closed once its<br/>
   /// user returns it to the pool.</summary>
   internal abstract void ClearPool(string connectionString);

   ///<summary>Has the server reset the session of <paramref name="connection"/>, a connection from the driver's pool, so that it holds nothing of<br/>
   /// its last user's: <see cref="ResetTheSessionOf"/>. False when the session had ended, as one the server ended while it sat idle in the pool,<br/>
   /// which Npgsql hands out as it is: the reset fails, and the driver closes the connection.</summary>
   internal bool TryToResetTheSessionOf(TConnection connection)
   {
      try
      {
         ResetTheSessionOf(connection);
         return true;
      }
      catch(DbException) when(connection.State != ConnectionState.Open)
      {
         return false;
      }
   }

   ///<summary>Resets the session of <paramref name="connection"/>: by default, runs a statement, which the driver sends the reset of its session<br/>
   /// with, as it does with the first command of a pooled connection.</summary>
   protected virtual void ResetTheSessionOf(TConnection connection)
   {
      using var command = AStatementOn(connection);
      command.ExecuteScalar();
   }

   ///<summary>Runs a statement on <paramref name="connection"/>, a connection from the driver's pool: false when its session had ended, as for<br/>
   /// <see cref="TryToResetTheSessionOf"/>.</summary>
   internal static bool TryToRunAStatementOn(TConnection connection)
   {
      using var command = AStatementOn(connection);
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

   ///<summary><see cref="TryToRunAStatementOn"/>, for a caller that awaits it.</summary>
   internal static async Task<bool> TryToRunAStatementOnAsync(TConnection connection, CancellationToken cancellationToken)
   {
      var command = AStatementOn(connection);
      await using var _ = command.caf();
      try
      {
         await command.ExecuteScalarAsync(cancellationToken).caf();
         return true;
      }
      catch(DbException) when(connection.State != ConnectionState.Open)
      {
         return false;
      }
   }

   static DbCommand AStatementOn(TConnection connection)
   {
      var command = connection.CreateCommand();
      command.CommandText = "SELECT 1";
      return command;
   }

   ///<summary>The sessions of the driver's pool for <paramref name="connectionString"/> left once those the process kept, <paramref name="kept"/>,<br/>
   /// are checked, as a pool of the process is lent their database again: without those the server ended meanwhile. By default, all of them:<br/>
   /// the driver checks a pooled session as it hands it out, and opens a new one in the place of one that ended, as SqlClient checks its<br/>
   /// connection and MySqlConnector resets its session.</summary>
   internal virtual IReadOnlySet<string> SessionsLeftOnceThoseKeptAreChecked(string connectionString, IReadOnlySet<string> kept) => kept;

   ///<summary><see cref="SessionsLeftOnceThoseKeptAreChecked"/>, for a caller that awaits it.</summary>
   internal virtual Task<IReadOnlySet<string>> SessionsLeftOnceThoseKeptAreCheckedAsync(string connectionString, IReadOnlySet<string> kept, CancellationToken cancellationToken) =>
      Task.FromResult(kept);

   ///<summary>The most sessions the driver's pool for <paramref name="connectionString"/> holds, open and idle together: its <c>Max Pool Size</c>.<br/>
   /// Opening a connection while it holds that many in use waits for one, and fails once the connection string's timeout has passed.</summary>
   internal abstract int MostSessionsInThePoolOf(string connectionString);

   ///<summary>Whether the connections of <paramref name="connectionString"/> come from a pool of the driver's: unless it turns <c>Pooling</c> off.</summary>
   internal bool IsPooled(string connectionString) =>
      !BuilderOf(connectionString).TryGetValue("Pooling", out var pooling) || Convert.ToBoolean(pooling, CultureInfo.InvariantCulture);
}
