using System.Text.Json;
using System.Text.Json.Serialization;

namespace CFS.Integration.Api.Endpoints.GatePass;

[JsonConverter(typeof(GatePassBatchRequestConverter))]
public sealed class GatePassBatchRequest : List<GatePassItemRequest>
{
    public GatePassBatchRequest() { }

    public GatePassBatchRequest(IEnumerable<GatePassItemRequest> collection) : base(collection) { }
}

public sealed class GatePassBatchRequestConverter : JsonConverter<GatePassBatchRequest>
{
    public override GatePassBatchRequest? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return null;

        if (reader.TokenType == JsonTokenType.StartObject)
        {
            var item = JsonSerializer.Deserialize<GatePassItemRequest>(ref reader, options);
            var list = new GatePassBatchRequest();
            if (item is not null)
                list.Add(item);
            return list;
        }

        if (reader.TokenType == JsonTokenType.StartArray)
        {
            var list = new GatePassBatchRequest();
            while (reader.Read())
            {
                if (reader.TokenType == JsonTokenType.EndArray)
                    break;

                var item = JsonSerializer.Deserialize<GatePassItemRequest>(ref reader, options);
                if (item is not null)
                    list.Add(item);
            }
            return list;
        }

        throw new JsonException($"Expected JSON object or array for gate-pass request, but encountered {reader.TokenType}.");
    }

    public override void Write(Utf8JsonWriter writer, GatePassBatchRequest value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var item in value)
        {
            JsonSerializer.Serialize(writer, item, options);
        }
        writer.WriteEndArray();
    }
}
