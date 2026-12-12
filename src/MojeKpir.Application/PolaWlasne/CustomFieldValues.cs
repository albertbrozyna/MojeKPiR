namespace MojeKpir.Application.PolaWlasne;

/// <summary>
/// Niezmienny zbiór wartości pól własnych encji w formie zapisu (klucz → wartość). Wartości pól wrażliwych są zaszyfrowane
/// (<c>{"$enc":"…"}</c>); <see cref="ToString"/> (używane przez audyt) zastępuje je maską.
/// </summary>
public sealed class CustomFieldValues : IEquatable<CustomFieldValues>
{
    public const string EncryptedMarker = "$enc";

    public static readonly CustomFieldValues Empty = new(new Dictionary<string, FieldNode>());

    private readonly Dictionary<string, FieldNode> _values;

    private CustomFieldValues(Dictionary<string, FieldNode> values) => _values = values;

    public IReadOnlyDictionary<string, FieldNode> Stored => _values;

    public bool IsEmpty => _values.Count == 0;

    /// <summary>Wartości z odczytanego obiektu JSON (kolumna JSONB); <c>null</c>/pusty → <see cref="Empty"/>.</summary>
    public static CustomFieldValues FromNode(FieldNode? node)
    {
        if (node is not { Kind: FieldKind.Map } || node.EnumerateObject().Count == 0)
        {
            return Empty;
        }

        return new CustomFieldValues(node.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal));
    }

    public static bool IsEncrypted(FieldNode value, out string? ciphertext)
    {
        ArgumentNullException.ThrowIfNull(value);
        ciphertext = null;
        if (value.Kind != FieldKind.Map || !value.TryGetProperty(EncryptedMarker, out var enc) || enc.Kind != FieldKind.Text)
        {
            return false;
        }

        ciphertext = enc.GetString();
        return true;
    }

    public static FieldNode WrapEncrypted(string ciphertext) => FieldNode.Map([new FieldProperty(EncryptedMarker, FieldNode.From(ciphertext))]);

    public CustomFieldValues With(string key, FieldNode value)
    {
        var copy = new Dictionary<string, FieldNode>(_values, StringComparer.Ordinal) { [key] = value };
        return new CustomFieldValues(copy);
    }

    public CustomFieldValues Without(string key)
    {
        if (!_values.ContainsKey(key))
        {
            return this;
        }

        var copy = new Dictionary<string, FieldNode>(_values, StringComparer.Ordinal);
        copy.Remove(key);
        return copy.Count == 0 ? Empty : new CustomFieldValues(copy);
    }

    /// <summary>Kanoniczny JSON (klucze posortowane porządkowo) — do zapisu w JSONB i porównań.</summary>
    public string ToJson() => Node(masked: false).ToJson();

    /// <summary>Postać do audytu: wartości zaszyfrowanych pól zastąpione <c>***</c>.</summary>
    public override string ToString() => Node(masked: true).ToJson();

    public bool Equals(CustomFieldValues? other) => other is not null && string.Equals(ToJson(), other.ToJson(), StringComparison.Ordinal);

    public override bool Equals(object? obj) => Equals(obj as CustomFieldValues);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(ToJson());

    private FieldNode Node(bool masked) => FieldNode.Map(
        _values.OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => new FieldProperty(p.Key, masked && IsEncrypted(p.Value, out _) ? FieldNode.From("***") : p.Value)));
}
