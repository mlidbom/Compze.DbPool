using System.Data.Common;
using System.Globalization;
using System.Transactions;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool._internal;
using Compze.DbPool._internal.Connections;
using Compze.Threading.Tasks;
using Npgsql;

namespace Compze.DbPool.PostgreSql._private;

///<summary>Npgsql, the driver of PgSql's pools, as DbPool's client uses it.</summary>
sealed class PgSqlDriver : Driver<NpgsqlConnection>
{
   internal static readonly PgSqlDriver Instance = new();

   PgSqlDriver() {}

   ///<summary>Npgsql's own pruning of the driver's pool: it closes a connection idle for 5 minutes, down to none. The service lends a connection<br/>
   /// string that keeps one connection to the database for good and closes the others once idle for 10 seconds, as older clients had it, which<br/>
   /// closed a database's idle connections as they returned it. The process keeps them for its next borrower of the database: see<br/>
   /// <see cref="PgSqlDriverPools"/>.</summary>
   internal override string ConnectionStringOfABorrower(string lentConnectionString) =>
      new NpgsqlConnectionStringBuilder(lentConnectionString) { MinPoolSize = 0, ConnectionIdleLifetime = 300 }.ConnectionString;

   ///<remarks>With <c>No Reset On Close</c>, Npgsql would hand a pooled session out again as it is, with what its last user left in it.</remarks>
   protected override IReadOnlyList<string> KeywordsThePoolDecides { get; } = ["Host", "Port", "Database", "Username", "Password", "Passfile", "Integrated Security", "Persist Security Info", "No Reset On Close"];

   protected override NpgsqlConnectionStringBuilder BuilderOf(string connectionString) => new(connectionString);

   ///<summary>Options a consumer sets come after those the service lent, rather than in their place: those give each session the commit<br/>
   /// durability the pool asked for (<see cref="CommitDurability"/>).</summary>
   protected override void Apply(ConnectionSettings settings, DbConnectionStringBuilder lent)
   {
      var builder = (NpgsqlConnectionStringBuilder)lent;
      var lentOptions = builder.Options;
      settings.ApplyTo(builder);
      if(!string.IsNullOrEmpty(lentOptions) && builder.Options != lentOptions) builder.Options = $"{lentOptions} {builder.Options}";
   }

   internal override NpgsqlConnection NewConnection(string connectionString) => new(connectionString);

   internal override string SessionOf(NpgsqlConnection openConnection) => openConnection.ProcessID.ToString(CultureInfo.InvariantCulture);

   ///<summary>Npgsql keeps the statements prepared on a session through the reset it sends with the session's next command: a later borrower that<br/>
   /// prepares the same SQL against tables created anew with other columns would have its first execution fail, with 0A000, "cached plan must<br/>
   /// not change result type". Unpreparing them all is a statement, which Npgsql sends its reset with: about a round trip.</summary>
   protected override void ResetTheSessionOf(NpgsqlConnection connection) => connection.UnprepareAll();

   ///<summary>Npgsql hands out a session the server ended as it is, whose first statement then fails: so each session kept is checked with a<br/>
   /// statement, holding each connection, until each has been handed out. Npgsql hands out its idle sessions before it opens a new one, and<br/>
   /// clears its pool as a statement fails for its session having ended: so the check stops at a new session, and at an ended one.</summary>
   ///<remarks>Outside any ambient transaction, which would have Npgsql give it sessions of the transaction's own.</remarks>
   internal override IReadOnlySet<string> SessionsLeftOnceThoseKeptAreChecked(string connectionString, IReadOnlySet<string> kept)
   {
      using var noAmbientTransaction = new TransactionScope(TransactionScopeOption.Suppress);
      var toCheck = kept.ToHashSet();
      var held = new List<(NpgsqlConnection Connection, string Session)>();
      try
      {
         while(toCheck.Count > 0)
         {
            var connection = NewConnection(connectionString);
            connection.Open();
            var session = SessionOf(connection);
            held.Add((connection, session));
            if(!toCheck.Remove(session)) break; //A new session: Npgsql had no idle one left.
            if(!TryToRunAStatementOn(connection)) return new HashSet<string>(); //It had ended, and Npgsql cleared its pool.
         }

         return held.Select(it => it.Session).ToHashSet();
      }
      finally
      {
         held.ForEach(it => it.Connection.Dispose());
      }
   }

   ///<summary><see cref="SessionsLeftOnceThoseKeptAreChecked"/>, for a caller that awaits it: no thread waits while the sessions are checked.</summary>
   internal override async Task<IReadOnlySet<string>> SessionsLeftOnceThoseKeptAreCheckedAsync(string connectionString, IReadOnlySet<string> kept, CancellationToken cancellationToken)
   {
      using var noAmbientTransaction = new TransactionScope(TransactionScopeOption.Suppress, TransactionScopeAsyncFlowOption.Enabled);
      var toCheck = kept.ToHashSet();
      var held = new List<(NpgsqlConnection Connection, string Session)>();
      try
      {
         while(toCheck.Count > 0)
         {
            var connection = NewConnection(connectionString);
            await connection.OpenReportingCancellationAsSuchAsync(cancellationToken).caf();
            var session = SessionOf(connection);
            held.Add((connection, session));
            if(!toCheck.Remove(session)) break; //A new session: Npgsql had no idle one left.
            if(!await TryToRunAStatementOnAsync(connection, cancellationToken).caf()) return new HashSet<string>(); //It had ended, and Npgsql cleared its pool.
         }

         return held.Select(it => it.Session).ToHashSet();
      }
      finally
      {
         foreach(var (connection, _) in held) await connection.DisposeAsync().caf();
      }
   }

   internal override int MostSessionsInThePoolOf(string connectionString) => BuilderOf(connectionString).MaxPoolSize;

   internal override void ClearPool(string connectionString)
   {
      using var connection = new NpgsqlConnection(connectionString);
      NpgsqlConnection.ClearPool(connection);
   }
}
