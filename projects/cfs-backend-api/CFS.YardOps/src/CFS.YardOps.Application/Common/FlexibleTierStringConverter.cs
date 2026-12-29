using System.Text.Json;
using System.Text.Json.Serialization;

namespace CFS.YardOps.Application.Common;

/// <summary>
/// Accepts both string tier codes ("G", "1", "2", "3") and numeric values (1, 2, 3, 4) from JSON payloads.
/// </summary>
public sealed class FlexibleTierStringConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var str = reader.GetString();
            return string.IsNullOrWhiteSpace(str) ? null : str.Trim();
        }

        if (reader.TokenType == JsonTokenType.Number)
        {
            if (reader.TryGetInt32(out var intVal))
            {
                return intVal.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if (reader.TryGetInt64(out var longVal))
            {
                return longVal.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            using var doc = JsonDocument.ParseValue(ref reader);
            return doc.RootElement.GetRawText();
        }

        return null;
    }

    public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options)
    {
        if (value is not null)
        {
            writer.WriteStringValue(value);
        }
        else
        {
            writer.WriteNullValue();
        }
    }
}
