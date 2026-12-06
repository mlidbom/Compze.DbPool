using System.Text.Json;
using System.Text.Json.Serialization;
using Compze.Must;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.Tests.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.DbPool.Service.InternalSpecifications.Protocol;

///<summary>A client of this version reserves a database naming the databases its process keeps connections to, which no service of<br/>
/// 0.23.0-alpha and earlier knows of: such a service, as Magnus's machines run until they are upgraded, reads the request as it read its own<br/>
/// clients', skipping the property it doesn't know, and lends as it always did. Read here as such a service read a request: into the request<br/>
/// it knew, with the options it read it with.</summary>
public class A_request_to_reserve_a_database_read_by_a_service_of_0_23_0_alpha : UniversalTestBase
{
   static readonly string[] SchemaStatements = ["CREATE TABLE declared (id int)"];
   readonly ReserveDatabase _written = new(SqlEngine.PostgreSql, Guid.CreateVersion7(), "reserved", SchemaStatements, ["compze_dbpool_000001", "compze_dbpool_000002"]);
   readonly ReserveDatabaseOf0_23_0 _read;

   public A_request_to_reserve_a_database_read_by_a_service_of_0_23_0_alpha() =>
      _read = JsonSerializer.Deserialize<RequestOf0_23_0>(TheMessageWritten(), HowAServiceOf0_23_0ReadIt) as ReserveDatabaseOf0_23_0
           ?? throw new InvalidOperationException("The message reads as no request to reserve a database.");

   [XF] public void it_names_the_version_of_the_protocol_that_service_serves() => _written.ProtocolVersion.Must().Be(2);
   [XF] public void the_service_reads_the_pool() => _read.PoolId.Must().Be(_written.PoolId);
   [XF] public void the_service_reads_the_reservation_name() => _read.ReservationName.Must().Be("reserved");
   [XF] public void the_service_reads_the_schema_statements() => _read.SchemaStatements.Must().SequenceEqual(SchemaStatements);

   ///<summary>The message the wire writes for the request, without the length before it.</summary>
   byte[] TheMessageWritten()
   {
      using var written = new MemoryStream();
      new DbPoolServiceWire(written).Write(_written);
      return written.ToArray()[sizeof(int)..];
   }

   ///<summary>The options DbPoolServiceWire of 0.23.0-alpha read requests with.</summary>
   static readonly JsonSerializerOptions HowAServiceOf0_23_0ReadIt = new()
   {
      Converters = { new JsonStringEnumConverter() },
      AllowOutOfOrderMetadataProperties = true,
      RespectRequiredConstructorParameters = true,
      RespectNullableAnnotations = true
   };

   ///<summary>The requests of 0.23.0-alpha, as its service read them: here only the one to reserve a database.</summary>
   [JsonPolymorphic(TypeDiscriminatorPropertyName = "Operation")]
   [JsonDerivedType(typeof(ReserveDatabaseOf0_23_0), "ReserveDatabase")]
   abstract class RequestOf0_23_0
   {
      protected RequestOf0_23_0(SqlEngine engine, Guid poolId)
      {
         Engine = engine;
         PoolId = poolId;
      }

      public SqlEngine Engine { get; }
      public Guid PoolId { get; }
   }

   ///<summary>The request to reserve a database of 0.23.0-alpha.</summary>
#pragma warning disable CA1812 // Instantiated by System.Text.Json, which reads the message into it.
   sealed class ReserveDatabaseOf0_23_0 : RequestOf0_23_0
#pragma warning restore CA1812
   {
      [JsonConstructor]
      public ReserveDatabaseOf0_23_0(SqlEngine engine, Guid poolId, string reservationName, IReadOnlyList<string> schemaStatements) : base(engine, poolId)
      {
         ReservationName = reservationName;
         SchemaStatements = schemaStatements;
      }

      public string ReservationName { get; }
      public IReadOnlyList<string> SchemaStatements { get; }
   }
}
