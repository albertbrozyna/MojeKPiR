using System.Text.Json;
using System.Text.Json.Serialization;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Api.PolaWlasne;

/// <summary>Wartość pola własnego / opcje definicji jako zwykły JSON (liczba, tekst, bool, tablica, obiekt, null) w kontrakcie API.</summary>
public sealed class FieldNodeJsonConverter : JsonConverter<FieldNode>
{
    public override bool HandleNull => true;

    public override FieldNode Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var doc = JsonDocument.ParseValue(ref reader);
        try
        {
            return FieldNodeJson.From(doc.RootElement);
        }
        catch (FormatException ex)
        {
            throw new JsonException(ex.Message, ex);
        }
    }

    public override void Write(Utf8JsonWriter writer, FieldNode value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteRawValue(value.ToJson(), skipInputValidation: true);
    }
}
