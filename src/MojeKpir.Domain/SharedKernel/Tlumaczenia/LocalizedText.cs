
namespace MojeKpir.Domain.SharedKernel.Tlumaczenia;

/// <summary>
/// Tekst wielojęzyczny w danych (etykiety pól własnych, akcji, układów, szablonów; ADR-064). Konwencja zapisu: zwykły tekst = wartość
/// bez języka (traktowana jako domyślna), obiekt JSON <c>{"pl":"…","en":"…"}</c> = słownik język → tekst. Rozstrzyganie przez łańcuch
/// języków (np. <c>["en","pl"]</c>), nigdy nie rzuca; pusty wynik = <c>null</c>, wtedy wywołujący pokazuje klucz/fallback.
/// </summary>
public sealed class LocalizedText : IEquatable<LocalizedText>
{
    public const string NeutralKey = "*";

    private readonly Dictionary<string, string> _values;

    private LocalizedText(Dictionary<string, string> values) => _values = values;

    public IReadOnlyDictionary<string, string> Values => _values;

    public bool IsEmpty => _values.Count == 0;

    public static LocalizedText Empty { get; } = new([]);

    public static LocalizedText Of(string text) =>
        string.IsNullOrEmpty(text) ? Empty : new LocalizedText(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [NeutralKey] = text });

    public static LocalizedText Of(IEnumerable<KeyValuePair<string, string>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (language, text) in values)
        {
            if (!string.IsNullOrWhiteSpace(language) && !string.IsNullOrEmpty(text))
            {
                map[language.Trim()] = text;
            }
        }

        return map.Count == 0 ? Empty : new LocalizedText(map);
    }

    /// <summary>Parsuje zapis z danych; niepoprawny JSON traktuje jak zwykły tekst (nigdy nie rzuca).</summary>
    public static LocalizedText Parse(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return Empty;
        }

        var trimmed = raw.AsSpan().Trim();
        if (trimmed.Length > 1 && trimmed[0] == '{' && trimmed[^1] == '}')
        {
            try
            {
                if (MiniJson.Parse(raw) is Dictionary<string, object?> obj)
                {
                    return Of(obj.Where(p => p.Value is string).Select(p => KeyValuePair.Create(p.Key, (string)p.Value!)));
                }
            }
            catch (FormatException)
            {
                // Zwykły tekst, który tylko wygląda jak JSON.
            }
        }

        return Of(raw);
    }

    /// <summary>Zapis do danych: zwykły tekst, gdy jest tylko wartość neutralna, inaczej obiekt JSON.</summary>
    public string ToStorage()
    {
        if (_values.Count == 0)
        {
            return string.Empty;
        }

        if (_values.Count == 1 && _values.TryGetValue(NeutralKey, out var neutral) && !LooksLikeJsonObject(neutral))
        {
            return neutral;
        }

        return MiniJson.WriteObject(_values.OrderBy(p => p.Key, StringComparer.Ordinal));
    }

    /// <summary>Pierwszy dostępny tekst wg kolejności języków (dopasowanie dokładne, potem sam język bez regionu, na końcu wartość neutralna).</summary>
    public string? Resolve(IEnumerable<string> languageChain)
    {
        ArgumentNullException.ThrowIfNull(languageChain);
        foreach (var language in languageChain)
        {
            if (_values.TryGetValue(language, out var exact))
            {
                return exact;
            }

            var dash = language.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0 && _values.TryGetValue(language[..dash], out var primary))
            {
                return primary;
            }
        }

        return _values.TryGetValue(NeutralKey, out var neutral) ? neutral : null;
    }

    public bool Equals(LocalizedText? other) =>
        other is not null && _values.Count == other._values.Count
        && _values.All(p => other._values.TryGetValue(p.Key, out var v) && string.Equals(v, p.Value, StringComparison.Ordinal));

    public override bool Equals(object? obj) => Equals(obj as LocalizedText);

    public override int GetHashCode() => _values.Count;

    public override string ToString() => ToStorage();

    private static bool LooksLikeJsonObject(string s)
    {
        var t = s.AsSpan().Trim();
        return t.Length > 1 && t[0] == '{' && t[^1] == '}';
    }
}
