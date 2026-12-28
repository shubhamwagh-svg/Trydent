using System.Text.Json;
using System.Text.Json.Serialization;

namespace CFS.YardOps.Application.Common;

public sealed class NullableDateTimeOffsetConverter : JsonConverter<DateTimeOffset?>
{
    public override DateTimeOffset? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var str = reader.GetString();
            if (string.IsNullOrWhiteSpace(str) || string.Equals(str, "null", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (DateTimeOffset.TryParse(str, out var dto))
            {
                return dto;
            }

            throw new JsonException($"Unable to convert \"{str}\" to DateTimeOffset.");
        }

        if (reader.TryGetDateTimeOffset(out var value))
        {
            return value;
        }

        return null;
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset? value, JsonSerializerOptions options)
    {
        if (value.HasValue)
        {
            writer.WriteStringValue(value.Value.ToString("O"));
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}

