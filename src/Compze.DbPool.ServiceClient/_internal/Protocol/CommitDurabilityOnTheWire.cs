using System.Text.Json;
using System.Text.Json.Serialization;

namespace Compze.DbPool.ServiceClient._internal.Protocol;

///<summary>How the protocol writes a <see cref="CommitDurability"/>: by name, and <see cref="CommitDurability.Fastest"/> as <c>AsTheServerIs</c>,<br/>
/// the name that the clients and services of 0.35.0-alpha give a pool's default durability. So, with no new version of the protocol, a<br/>
/// service of 0.35.0-alpha lends a pool that asks for Fastest as its server is set up, and a service of today lends a pool of 0.35.0-alpha<br/>
/// that asks for the default the fastest it can. It reads <c>Fastest</c> too.</summary>
sealed class CommitDurabilityOnTheWire : JsonConverter<CommitDurability>
{
   const string FastestAsTheProtocolNamesIt = "AsTheServerIs";

   public override CommitDurability Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
   {
      if(reader.TokenType != JsonTokenType.String) throw new JsonException($"A CommitDurability is written by name, not as {reader.TokenType}.");
      var name = reader.GetString();
      if(name == FastestAsTheProtocolNamesIt) return CommitDurability.Fastest;
      return Enum.TryParse<CommitDurability>(name, out var durability) && Enum.IsDefined(durability) && name == durability.ToString()
                ? durability
                : throw new JsonException($"{name} is no CommitDurability.");
   }

   public override void Write(Utf8JsonWriter writer, CommitDurability value, JsonSerializerOptions options) =>
      writer.WriteStringValue(value == CommitDurability.Fastest ? FastestAsTheProtocolNamesIt : value.ToString());
}
