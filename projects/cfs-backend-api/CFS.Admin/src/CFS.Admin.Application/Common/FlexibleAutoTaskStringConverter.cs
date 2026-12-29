using System.Text.Json;
using System.Text.Json.Serialization;

namespace CFS.Admin.Application.Common;

/// <summary>
/// Accepts both string AutoTask settings ("on", "off") and JSON booleans (true -> "on", false -> "off").
/// </summary>
public sealed class FlexibleAutoTaskStringConverter : JsonConverter<string?>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.True => "on",
            JsonTokenType.False => "off",
            JsonTokenType.String => NormalizeString(reader.GetString()),
            _ => throw new JsonException("AutoTask must be 'on', 'off', or a boolean.")
        };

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

    private static string? NormalizeString(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
