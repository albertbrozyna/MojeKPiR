using System.Text.Json;
using MojeKpir.Application.PolaWlasne;

namespace MojeKpir.Infrastructure.PolaWlasne;

/// <summary>Most między <see cref="System.Text.Json"/> a neutralnym drzewem wartości <see cref="FieldNode"/> (Application nie zależy od serializacji).</summary>
public static class FieldNodeJson
{
    private const int MaxDepth = 16;

    /// <summary>Parsuje JSON; błąd składni lub liczba poza zakresem <c>decimal</c> → <see cref="FormatException"/>.</summary>
    public static FieldNode Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = MaxDepth });
            return From(doc.RootElement);
        }
        catch (JsonException ex)
        {
            throw new FormatException("Niepoprawny JSON.", ex);
        }
    }

    /// <summary>Węzeł z elementu JSON; liczba poza zakresem albo tekst z niesparowanym surogatem → <see cref="FormatException"/>.</summary>
    public static FieldNode From(JsonElement element)
    {
        try
        {
            return Wezel(element);
        }
        catch (InvalidOperationException ex)
        {
            throw new FormatException("Tekst zawiera niepoprawny Unicode.", ex);
        }
    }

    private static FieldNode Wezel(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.True => FieldNode.True,
        JsonValueKind.False => FieldNode.False,
        JsonValueKind.Number => element.TryGetDecimal(out var number) ? FieldNode.From(number) : throw new FormatException("Liczba poza zakresem."),
        JsonValueKind.String => FieldNode.From(element.GetString()!),
        JsonValueKind.Array => FieldNode.List(element.EnumerateArray().Select(Wezel)),
        JsonValueKind.Object => FieldNode.Map(element.EnumerateObject().Select(p => new FieldProperty(p.Name, Wezel(p.Value)))),
        _ => FieldNode.Null,
    };
}

internal sealed class FieldNodeParser : IFieldNodeParser
{
    public FieldNode Parse(string json) => FieldNodeJson.Parse(json);
}
