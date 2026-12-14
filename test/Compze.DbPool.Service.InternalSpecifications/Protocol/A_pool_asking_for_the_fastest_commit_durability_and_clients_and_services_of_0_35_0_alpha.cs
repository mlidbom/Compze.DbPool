using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Compze.Must;
using Compze.DbPool.ServiceClient._internal;
using Compze.DbPool.ServiceClient._internal.Protocol;
using Compze.DbPool.Tests.Infrastructure;
using Compze.xUnitBDD;

namespace Compze.DbPool.Service.InternalSpecifications.Protocol;

///<summary>A pool of this version asks for <see cref="CommitDurability.Fastest"/>, its default, which the protocol names as the clients and<br/>
/// services of 0.35.0-alpha name theirs, <c>AsTheServerIs</c>: so, with no new version of the protocol, a service of 0.35.0-alpha reads the<br/>
/// request as one asking for its default, and lends as its server is set up, and a service of this version reads the request of a pool of<br/>
/// 0.35.0-alpha that asks for its default as one asking for Fastest. A pool that asks for <see cref="CommitDurability.Full"/> or<br/>
/// <see cref="CommitDurability.Delayed"/> is read as asking for it, by both.</summary>
public class A_pool_asking_for_the_fastest_commit_durability_and_clients_and_services_of_0_35_0_alpha : UniversalTestBase
{
   static OpenPool Asking(CommitDurability durability) => new(SqlEngine.PostgreSql, Guid.CreateVersion7(), TimeSpan.FromMinutes(1), durability: durability);

   [XF] public void it_names_the_version_of_the_protocol_that_service_serves() => Asking(CommitDurability.Fastest).ProtocolVersion.Must().Be(2);

   [XF] public void a_service_of_0_35_0_alpha_reads_a_pool_asking_for_the_fastest_as_one_asking_for_its_default() =>
      DurabilityAsAServiceOf0_35_0ReadsIt(Asking(CommitDurability.Fastest)).Must().Be(CommitDurabilityOf0_35_0.AsTheServerIs);

   [XF] public void a_service_of_0_35_0_alpha_reads_a_pool_asking_for_Full_as_one_asking_for_Full() =>
      DurabilityAsAServiceOf0_35_0ReadsIt(Asking(CommitDurability.Full)).Must().Be(CommitDurabilityOf0_35_0.Full);

   [XF] public void a_service_of_0_35_0_alpha_reads_a_pool_asking_for_Delayed_as_one_asking_for_Delayed() =>
      DurabilityAsAServiceOf0_35_0ReadsIt(Asking(CommitDurability.Delayed)).Must().Be(CommitDurabilityOf0_35_0.Delayed);

   [XF] public async Task this_service_reads_a_pool_of_0_35_0_alpha_asking_for_its_default_as_one_asking_for_the_fastest() =>
      (await DurabilityAsThisServiceReadsAsync(AsAPoolOf0_35_0WritesIt(CommitDurabilityOf0_35_0.AsTheServerIs))).Must().Be(CommitDurability.Fastest);

   [XF] public async Task this_service_reads_a_pool_of_0_35_0_alpha_asking_for_Full_as_one_asking_for_Full() =>
      (await DurabilityAsThisServiceReadsAsync(AsAPoolOf0_35_0WritesIt(CommitDurabilityOf0_35_0.Full))).Must().Be(CommitDurability.Full);

   [XF] public async Task this_service_reads_a_pool_of_its_own_version_asking_for_the_fastest_as_one_asking_for_the_fastest() =>
      (await DurabilityAsThisServiceReadsAsync(TheMessageWritten(Asking(CommitDurability.Fastest)))).Must().Be(CommitDurability.Fastest);

   [XF] public async Task this_service_reads_the_name_Fastest_too() =>
      (await DurabilityAsThisServiceReadsAsync(AsAPoolOf0_35_0WritesIt(CommitDurabilityOf0_35_0.AsTheServerIs).Replace("\"AsTheServerIs\"", "\"Fastest\"", StringComparison.Ordinal)))
     .Must().Be(CommitDurability.Fastest);

   ///<summary>The message the wire writes for <paramref name="request"/>, without the length before it.</summary>
   static string TheMessageWritten(DbPoolServiceRequest request)
   {
      using var written = new MemoryStream();
      new DbPoolServiceWire(written).Write(request);
      return Encoding.UTF8.GetString(written.ToArray()[sizeof(int)..]);
   }

   static CommitDurabilityOf0_35_0 DurabilityAsAServiceOf0_35_0ReadsIt(OpenPool request) =>
      JsonElement.Parse(TheMessageWritten(request)).GetProperty("Durability").Deserialize<CommitDurabilityOf0_35_0>(HowAServiceOf0_35_0ReadIt);

   ///<summary>The message a pool of 0.35.0-alpha writes to open a pool asking for <paramref name="durability"/>: one of this version's, with<br/>
   /// the durability named as that version names it.</summary>
   static string AsAPoolOf0_35_0WritesIt(CommitDurabilityOf0_35_0 durability)
   {
      var message = JsonNode.Parse(TheMessageWritten(Asking(CommitDurability.Full)))!.AsObject();
      message["Durability"] = JsonSerializer.SerializeToNode(durability, HowAServiceOf0_35_0ReadIt);
      return message.ToJsonString();
   }

   static async Task<CommitDurability> DurabilityAsThisServiceReadsAsync(string message)
   {
      var bytes = Encoding.UTF8.GetBytes(message);
      var withItsLength = new byte[sizeof(int) + bytes.Length];
      BinaryPrimitives.WriteInt32BigEndian(withItsLength, bytes.Length);
      bytes.CopyTo(withItsLength, sizeof(int));
      return ((RequestOfAPool)await new DbPoolServiceWire(new MemoryStream(withItsLength)).ReadRequestAsync(CancellationToken.None)).Durability;
   }

   ///<summary>The options DbPoolServiceWire of 0.35.0-alpha read and wrote messages with.</summary>
   static readonly JsonSerializerOptions HowAServiceOf0_35_0ReadIt = new()
   {
      Converters = { new JsonStringEnumConverter() },
      AllowOutOfOrderMetadataProperties = true,
      RespectRequiredConstructorParameters = true,
      RespectNullableAnnotations = true
   };

   ///<summary>CommitDurability of 0.35.0-alpha.</summary>
   enum CommitDurabilityOf0_35_0 { AsTheServerIs, Full, Delayed }
}
