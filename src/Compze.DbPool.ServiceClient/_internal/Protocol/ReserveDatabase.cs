using System.Text.Json.Serialization;
using Compze.DbPool.ServiceClient._private;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>Asks the DbPool service for a database reserved for the pool <see cref="RequestOfAPool.PoolId"/> under<br/>
/// <see cref="ReservationName"/>, set up with the tables <see cref="SchemaStatements"/> create, and empty but for them. A pool holds one<br/>
/// database for each reservation name, so asking again, as after an answer that was lost, gets the same database.</summary>
///<remarks>It names the databases whose idle connections the pool's process keeps, <see cref="DatabasesItsProcessKeepsConnectionsTo"/>: the<br/>
/// service lends one of those first, so that the process reuses its connections rather than starting new sessions.</remarks>
sealed class ReserveDatabase : RequestAnsweredWith<DatabaseReserved>
{
   ///<remarks><paramref name="databasesItsProcessKeepsConnectionsTo"/> has a default, so that the request of a client of 0.23.0-alpha and<br/>
   /// earlier, which hasn't the property, is read, as none: the wire refuses a request that lacks a parameter with none. A service of<br/>
   /// 0.23.0-alpha and earlier skips the property, as it does any property its request hasn't.</remarks>
   [JsonConstructor]
   internal ReserveDatabase(SqlEngine engine, Guid poolId, string reservationName, IReadOnlyList<string> schemaStatements,
                            IReadOnlyList<string>? databasesItsProcessKeepsConnectionsTo = null, CommitDurability durability = CommitDurability.AsTheServerIs)
      : base(engine, poolId, durability)
   {
      ReservationName = reservationName;
      SchemaStatements = schemaStatements;
      DatabasesItsProcessKeepsConnectionsTo = databasesItsProcessKeepsConnectionsTo ?? [];
   }

   public string ReservationName { get; }

   ///<summary>The statements that create the tables the pool's users leave to the pool, in the order they run: none for an empty database.</summary>
   public IReadOnlyList<string> SchemaStatements { get; }

   ///<summary>The names of the databases whose idle connections the pool's process keeps, as they were returned: the service lends a ready one<br/>
   /// of them set up with <see cref="SchemaStatements"/> before any other, and waits a little for one being emptied. None from a client of<br/>
   /// 0.23.0-alpha and earlier.</summary>
   public IReadOnlyList<string> DatabasesItsProcessKeepsConnectionsTo { get; }
}
