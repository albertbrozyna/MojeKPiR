using System.Globalization;
using System.Text;

namespace MojeKpir.Application.PolaWlasne;

public enum FieldKind
{
    Null = 0,
    True = 1,
    False = 2,
    Number = 3,
    Text = 4,
    List = 5,
    Map = 6,
}

public readonly record struct FieldProperty(string Name, FieldNode Value);

/// <summary>
/// Niezmienne drzewo wartości w stylu JSON (null, bool, liczba <c>decimal</c>, tekst, tablica, obiekt) — neutralna reprezentacja wartości pól
/// własnych w warstwie Application (która nie zależy od frameworków serializacji). Parsowanie JSON → <see cref="IFieldNodeParser"/>
/// (implementacja w Infrastructure); zapis → <see cref="ToJson"/>.
/// </summary>
public sealed class FieldNode : IEquatable<FieldNode>
{
    public static readonly FieldNode Null = new(FieldKind.Null);
    public static readonly FieldNode True = new(FieldKind.True);
    public static readonly FieldNode False = new(FieldKind.False);

    private readonly decimal _number;
    private readonly string? _text;
    private readonly IReadOnlyList<FieldNode>? _items;
    private readonly IReadOnlyList<FieldProperty>? _properties;

    private FieldNode(FieldKind kind) => Kind = kind;

    private FieldNode(decimal number)
    {
        Kind = FieldKind.Number;
        _number = number;
    }

    private FieldNode(string text)
    {
        Kind = FieldKind.Text;
        _text = text;
    }

    private FieldNode(IReadOnlyList<FieldNode> items)
    {
        Kind = FieldKind.List;
        _items = items;
    }

    private FieldNode(IReadOnlyList<FieldProperty> properties)
    {
        Kind = FieldKind.Map;
        _properties = properties;
    }

    public FieldKind Kind { get; }

    public static FieldNode From(bool value) => value ? True : False;

    public static FieldNode From(decimal value) => new(value);

    public static FieldNode From(string value) => new(value ?? throw new ArgumentNullException(nameof(value)));

    public static FieldNode List(IEnumerable<FieldNode> items) => new([.. items]);

    public static FieldNode Map(IEnumerable<FieldProperty> properties) => new([.. properties]);

    /// <summary>Buduje węzeł z prostych wartości CLR: tekst, bool, liczby, kolekcje tekstów/węzłów i słowniki tekst → wartość.</summary>
    public static FieldNode Of(object? value) => value switch
    {
        null => Null,
        FieldNode node => node,
        string s => From(s),
        bool b => From(b),
        int i => From(i),
        long l => From(l),
        decimal d => From(d),
        System.Collections.IDictionary dictionary => Map(dictionary.Keys.Cast<object>().Select(k => new FieldProperty((string)k, Of(dictionary[k])))),
        System.Collections.IEnumerable list => List(list.Cast<object?>().Select(Of)),
        _ => throw new ArgumentException($"Nieobsługiwany typ wartości {value.GetType().Name}.", nameof(value)),
    };

    public string? GetString() => _text;

    public bool GetBoolean() => Kind == FieldKind.True;

    public bool TryGetDecimal(out decimal value)
    {
        value = _number;
        return Kind == FieldKind.Number;
    }

    public bool TryGetInt32(out int value)
    {
        value = 0;
        if (Kind != FieldKind.Number || _number != decimal.Truncate(_number) || _number < int.MinValue || _number > int.MaxValue)
        {
            return false;
        }

        value = (int)_number;
        return true;
    }

    public int GetArrayLength() => _items?.Count ?? 0;

    public IReadOnlyList<FieldNode> EnumerateArray() => _items ?? [];

    public IReadOnlyList<FieldProperty> EnumerateObject() => _properties ?? [];

    public bool TryGetProperty(string name, out FieldNode value)
    {
        foreach (var property in EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                value = property.Value;
                return true;
            }
        }

        value = Null;
        return false;
    }

    public FieldNode GetProperty(string name) => TryGetProperty(name, out var value) ? value : throw new KeyNotFoundException(name);

    /// <summary>Kanoniczny zapis JSON (kolejność właściwości zachowana).</summary>
    public string ToJson()
    {
        var builder = new StringBuilder();
        Write(builder);
        return builder.ToString();
    }

    public override string ToString() => ToJson();

    public bool Equals(FieldNode? other) => other is not null && string.Equals(ToJson(), other.ToJson(), StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as FieldNode);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(ToJson());

    private static void WriteString(StringBuilder builder, string text)
    {
        builder.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                case < ' ': builder.Append(CultureInfo.InvariantCulture, $"\\u{(int)c:x4}"); break;
                default: builder.Append(c); break;
            }
        }

        builder.Append('"');
    }

    private void Write(StringBuilder builder)
    {
        switch (Kind)
        {
            case FieldKind.Null:
                builder.Append("null");
                break;
            case FieldKind.True:
                builder.Append("true");
                break;
            case FieldKind.False:
                builder.Append("false");
                break;
            case FieldKind.Number:
                builder.Append(_number.ToString(CultureInfo.InvariantCulture));
                break;
            case FieldKind.Text:
                WriteString(builder, _text!);
                break;
            case FieldKind.List:
                builder.Append('[');
                for (var i = 0; i < _items!.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    _items[i].Write(builder);
                }

                builder.Append(']');
                break;
            default:
                builder.Append('{');
                for (var i = 0; i < _properties!.Count; i++)
                {
                    if (i > 0)
                    {
                        builder.Append(',');
                    }

                    WriteString(builder, _properties[i].Name);
                    builder.Append(':');
                    _properties[i].Value.Write(builder);
                }

                builder.Append('}');
                break;
        }
    }
}

/// <summary>Port parsowania JSON → <see cref="FieldNode"/> (implementacja w Infrastructure; Application nie używa System.Text.Json).</summary>
public interface IFieldNodeParser
{
    /// <summary>Zgłasza <see cref="FormatException"/> dla niepoprawnego JSON.</summary>
    FieldNode Parse(string json);
}
