using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;
using MojeKpir.Domain.Tlumaczenia;

namespace MojeKpir.Application.Tlumaczenia;

/// <summary>
/// Plik katalogu tłumaczeń (dane, ADR-064): <c>{"language":"pl","module":"kontrahenci","languageName":"Polski","messages":{"klucz":"tekst"},"needsTranslation":["klucz"]}</c>.
/// Osadzony w assembly modułu/pluginu jako zasób o nazwie <c>i18n.{modul}.{jezyk}.json</c>.
/// </summary>
public sealed class CatalogFile
{
    public string Language { get; set; } = string.Empty;

    public string Module { get; set; } = string.Empty;

    public string? LanguageName { get; set; }

    public Dictionary<string, string> Messages { get; set; } = [];

    /// <summary>Klucze skopiowane z języka źródłowego i oczekujące na tłumaczenie (raport kompletności).</summary>
    public List<string> NeedsTranslation { get; set; } = [];

    /// <summary>Parsuje plik katalogu (rzuca <see cref="FormatException"/> przy niepoprawnym JSON); nazwy właściwości bez rozróżniania wielkości liter.</summary>
    public static CatalogFile? FromJson(string json)
    {
        if (MiniJson.Parse(json) is not Dictionary<string, object?> root)
        {
            return null;
        }

        string? Text(string name) => root.FirstOrDefault(p => string.Equals(p.Key, name, StringComparison.OrdinalIgnoreCase)).Value as string;
        var file = new CatalogFile { Language = Text("language") ?? string.Empty, Module = Text("module") ?? string.Empty, LanguageName = Text("languageName") };
        foreach (var (key, value) in root)
        {
            if (string.Equals(key, "messages", StringComparison.OrdinalIgnoreCase) && value is Dictionary<string, object?> messages)
            {
                foreach (var (k, v) in messages.Where(p => p.Value is string))
                {
                    file.Messages[k] = (string)v!;
                }
            }
            else if (string.Equals(key, "needsTranslation", StringComparison.OrdinalIgnoreCase) && value is List<object?> list)
            {
                file.NeedsTranslation.AddRange(list.OfType<string>());
            }
        }

        return file;
    }
}

public sealed record LanguageInfo(string Code, string Name, bool IsDefault);

/// <summary>
/// Scalony katalog tłumaczeń modułów i pluginów (singleton, tylko do odczytu po starcie). Kolizja klucza między plikami nie zmienia wartości
/// pierwszego (rdzeń przed pluginami) i trafia do <see cref="Conflicts"/> — test pilnuje, że w rdzeniu ich nie ma.
/// </summary>
public sealed class TranslationCatalog
{
    private readonly Dictionary<string, Dictionary<string, string>> _messages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HashSet<string>> _needs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, SortedSet<string>> _modules = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _conflicts = [];
    private readonly List<string> _diagnostics = [];

    public TranslationCatalog(string defaultLanguage = "pl") => DefaultLanguage = defaultLanguage;

    public string DefaultLanguage { get; }

    public IReadOnlyList<string> Conflicts => _conflicts;

    /// <summary>Pliki, których nie dało się odczytać (zły JSON, brak języka) — widoczne w teście i raporcie, nie wywracają startu.</summary>
    public IReadOnlyList<string> Diagnostics => _diagnostics;

    public IReadOnlyList<LanguageInfo> Languages => _messages.Keys
        .OrderBy(l => string.Equals(l, DefaultLanguage, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(l => l, StringComparer.Ordinal)
        .Select(l => new LanguageInfo(l, _names.GetValueOrDefault(l) ?? l, string.Equals(l, DefaultLanguage, StringComparison.OrdinalIgnoreCase)))
        .ToList();

    public IReadOnlyCollection<string> Modules(string language) =>
        _modules.TryGetValue(language, out var m) ? m : [];

    /// <summary>Skanuje zasoby <c>i18n.*.json</c> podanych assembly (kolejność = priorytet przy kolizji).</summary>
    public static TranslationCatalog Load(IEnumerable<Assembly> assemblies, string defaultLanguage = "pl")
    {
        ArgumentNullException.ThrowIfNull(assemblies);
        var catalog = new TranslationCatalog(defaultLanguage);
        foreach (var assembly in assemblies.Distinct())
        {
            foreach (var name in assembly.GetManifestResourceNames().Where(IsCatalogResource).Order(StringComparer.Ordinal))
            {
                using var stream = assembly.GetManifestResourceStream(name);
                if (stream is null)
                {
                    continue;
                }

                using var streamReader = new StreamReader(stream, Encoding.UTF8);

                try
                {
                    var file = CatalogFile.FromJson(streamReader.ReadToEnd());
                    catalog.Add(file, $"{assembly.GetName().Name}:{name}");
                }
                catch (FormatException ex)
                {
                    catalog._diagnostics.Add($"{assembly.GetName().Name}:{name}: {ex.Message}");
                }
            }
        }

        return catalog;
    }

    /// <summary>Dodaje plik katalogu (testy, importy); niepoprawny plik trafia do diagnostyki.</summary>
    public void Add(CatalogFile? file, string source)
    {
        if (file is null || !ReguliTlumaczen.PoprawnyKodJezyka(file.Language))
        {
            _diagnostics.Add($"{source}: brak lub niepoprawny kod języka.");
            return;
        }

        var language = ReguliTlumaczen.Normalizuj(file.Language);
        if (!_messages.TryGetValue(language, out var map))
        {
            _messages[language] = map = new Dictionary<string, string>(StringComparer.Ordinal);
        }

        if (!string.IsNullOrWhiteSpace(file.LanguageName))
        {
            _names.TryAdd(language, file.LanguageName);
        }

        if (!_modules.TryGetValue(language, out var modules))
        {
            _modules[language] = modules = [];
        }

        modules.Add(string.IsNullOrWhiteSpace(file.Module) ? source : file.Module);
        if (!_needs.TryGetValue(language, out var needs))
        {
            _needs[language] = needs = new HashSet<string>(StringComparer.Ordinal);
        }

        foreach (var (key, text) in file.Messages)
        {
            if (!ReguliTlumaczen.PoprawnyKlucz(key))
            {
                _diagnostics.Add($"{source}: niepoprawny klucz '{key}'.");
                continue;
            }

            if (!map.TryAdd(key, text))
            {
                _conflicts.Add($"{language}:{key} ({source})");
                continue;
            }

            if (file.NeedsTranslation.Contains(key, StringComparer.Ordinal))
            {
                needs.Add(key);
            }
        }
    }

    public bool HasLanguage(string language) => Resolve(language) is not null;

    /// <summary>Dopasowanie kodu do dostępnego języka: dokładne, potem sam język bez regionu; <c>null</c>, gdy nie ma.</summary>
    public string? Resolve(string? language)
    {
        if (string.IsNullOrWhiteSpace(language) || !ReguliTlumaczen.PoprawnyKodJezyka(language))
        {
            return null;
        }

        var normalized = ReguliTlumaczen.Normalizuj(language);
        if (_messages.ContainsKey(normalized))
        {
            return _messages.Keys.First(k => string.Equals(k, normalized, StringComparison.OrdinalIgnoreCase));
        }

        var dash = normalized.IndexOf('-', StringComparison.Ordinal);
        return dash > 0 && _messages.ContainsKey(normalized[..dash])
            ? _messages.Keys.First(k => string.Equals(k, normalized[..dash], StringComparison.OrdinalIgnoreCase))
            : null;
    }

    /// <summary>Tekst z katalogu dla dokładnego języka (bez fallbacku — ten realizuje <see cref="ITranslator"/>).</summary>
    public bool TryGet(string language, string key, out string text)
    {
        if (_messages.TryGetValue(language, out var map) && map.TryGetValue(key, out var found))
        {
            text = found;
            return true;
        }

        text = string.Empty;
        return false;
    }

    public IReadOnlyDictionary<string, string> Messages(string language) =>
        _messages.TryGetValue(language, out var map) ? map : new Dictionary<string, string>();

    public bool NeedsTranslation(string language, string key) => _needs.TryGetValue(language, out var set) && set.Contains(key);

    /// <summary>Wszystkie klucze znane w którymkolwiek języku (dla raportów i eksportu).</summary>
    public IReadOnlyCollection<string> AllKeys() => _messages.Values.SelectMany(m => m.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    /// <summary>Wersja treści katalogu języka (SHA-256 skrót) — baza ETagu.</summary>
    public string Fingerprint(string language, IReadOnlyDictionary<string, string>? overrides = null)
    {
        var sb = new StringBuilder();
        foreach (var (k, v) in Messages(language).OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            sb.Append(k).Append('\u0001').Append(v).Append('\u0002');
        }

        if (overrides is not null)
        {
            foreach (var (k, v) in overrides.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                sb.Append('!').Append(k).Append('\u0001').Append(v).Append('\u0002');
            }
        }

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())))[..16].ToLowerInvariant();
    }

    private static bool IsCatalogResource(string name) =>
        name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
        && (name.StartsWith("i18n.", StringComparison.Ordinal) || name.Contains(".i18n.", StringComparison.Ordinal));
}
