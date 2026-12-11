using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kvasir.Core.Storage;

/// <summary>
/// Reads a kind that is stored as a name. A kind used to be one of a fixed list; a file that holds
/// its position in that list instead of its name is still read. Always written as the name.
/// </summary>
internal abstract class KindNameConverter(IReadOnlyList<string> firstOrder) : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.GetString();
        }

        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out var position) && position >= 0 && position < firstOrder.Count)
        {
            return firstOrder[position];
        }

        throw new JsonException("A kind must be a name.");
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}

internal sealed class MaterialKindConverter() : KindNameConverter(LegacyNames.MaterialKinds);

internal sealed class SourceItemKindConverter() : KindNameConverter(LegacyNames.SourceItemKinds);

/// <summary>Reads the key of a fresh reader, and gives a reader that was renamed the key it has now.</summary>
internal sealed class LensKeyConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString() is { } key ? Model.Lenses.Current(key) : null;

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) => writer.WriteStringValue(value);
}
