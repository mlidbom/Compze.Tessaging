using System.Text.Json;
using System.Text.Json.Serialization;
using Compze.Tessaging.Endpoints;
using Compze.Tessaging.Endpoints.Discovery;
using Compze.Tessaging.TessageTypes;

namespace Compze.Tessaging._private.Transport.Advertisement;

static class EndpointInformationQuerySerializer
{
   static readonly JsonSerializerOptions WireFormat = new()
   {
      Converters = { new EndpointAddressJsonConverter() }
   };

   public static string SerializeQuery(ITessage query) => JsonSerializer.Serialize(query, query.GetType(), WireFormat);
   public static ITuery DeserializeQuery(Type queryType, string json) => (ITuery)JsonSerializer.Deserialize(json, queryType, WireFormat)!;

   public static string SerializeResult(object result) => JsonSerializer.Serialize(result, result.GetType(), WireFormat);
   public static TResult? DeserializeResult<TResult>(string json) => JsonSerializer.Deserialize<TResult>(json, WireFormat);

   class EndpointAddressJsonConverter : JsonConverter<EndpointAddress>
   {
      public override EndpointAddress Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => new(new Uri(reader.GetString()!));
      public override void Write(Utf8JsonWriter writer, EndpointAddress value, JsonSerializerOptions options) => writer.WriteStringValue(value.Uri.AbsoluteUri);
   }
}
