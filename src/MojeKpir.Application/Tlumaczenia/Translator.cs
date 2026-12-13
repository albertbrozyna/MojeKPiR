using System.Collections.Concurrent;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.Tlumaczenia;

/// <summary>
/// Port tłumaczeń (ADR-064). Klucz = stabilny kod błędu (<c>kontrahenci.nip_zajety</c>) lub klucz z przestrzeni <c>ui.*</c>, <c>email.*</c>,
/// <c>permission.*</c>, <c>validation.*</c>. Łańcuch fallbacku: język bieżący → język firmy → domyślny → klucz; nigdy nie rzuca.
/// Szablony w składni ICU (podzbiór): <c>{nazwa}</c>, <c>{0}</c>, plural, select, number, date.
/// </summary>
public interface ITranslator
{
    string Language { get; }

    CultureInfo Culture { get; }

    /// <summary>Tłumaczy klucz; argumenty pozycyjne wypełniają <c>{0}</c>, <c>{1}</c>…. Brak tłumaczenia zwraca sam klucz.</summary>
    string T(string key, params object?[] args);

    /// <summary>Tłumaczy klucz z argumentami nazwanymi (<c>{liczba}</c>, plural, select).</summary>
    string T(string key, IReadOnlyDictionary<string, object?> args);

    /// <summary>Komunikat błędu: szablon pod kluczem <see cref="Error.Code"/> z <see cref="Error.Args"/>, a gdy go brak — <see cref="Error.Message"/>.</summary>
    string Translate(Error error);

    /// <summary>Czy istnieje szablon dla klucza w którymkolwiek języku łańcucha (z nadpisaniami firmy).</summary>
    bool Has(string key);

    /// <summary>Etykieta z danych: klucz tłumaczenia, <see cref="LocalizedText"/> (JSON <c>{"pl":"…","en":"…"}</c>) albo zwykły tekst.</summary>
    string Label(string? labelOrKey);

    string Label(LocalizedText text, string? fallback = null);

    /// <summary>Tłumacz związany z jawnym językiem (e-mail/PDF w języku odbiorcy lub dokumentu), z tym samym tenantem i nadpisaniami.</summary>
    ITranslator ForLanguage(string language);
}

/// <summary>Domyślna implementacja <see cref="ITranslator"/>: katalog modułów/pluginów + nadpisania firmy.</summary>
public sealed partial class Translator : ITranslator
{
    private readonly TranslationCatalog _catalog;
    private readonly MessageFormat _format;
    private readonly ITenantTranslationOverrides _overrides;
    private readonly ITenantContext? _tenant;
    private readonly IReadOnlyList<string> _chain;

    public Translator(
        TranslationCatalog catalog, MessageFormat format, ICurrentLanguage language, ITenantContext? tenant, ITenantTranslationOverrides overrides)
        : this(catalog, format, language.Code, language.Culture, language.Chain, tenant, overrides)
    {
    }

    private Translator(
        TranslationCatalog catalog, MessageFormat format, string language, CultureInfo culture, IReadOnlyList<string> chain, ITenantContext? tenant, ITenantTranslationOverrides overrides)
    {
        _catalog = catalog;
        _format = format;
        Language = language;
        Culture = culture;
        _chain = chain;
        _tenant = tenant;
        _overrides = overrides;
    }

    public string Language { get; }

    public CultureInfo Culture { get; }

    public ITranslator ForLanguage(string language) =>
        string.IsNullOrWhiteSpace(language) || !MojeKpir.Domain.Tlumaczenia.ReguliTlumaczen.PoprawnyKodJezyka(language)
            ? this
            : new Translator(
                _catalog, _format, MojeKpir.Domain.Tlumaczenia.ReguliTlumaczen.Normalizuj(language), JezykSupport.Culture(language),
                JezykSupport.Chain(language, _catalog.DefaultLanguage), _tenant, _overrides);

    public string T(string key, params object?[] args) => Render(key, MessageFormat.Positional(args), null);

    public string T(string key, IReadOnlyDictionary<string, object?> args) => Render(key, args, null);

    public string Translate(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return string.IsNullOrEmpty(error.Code) ? error.Message : Render(error.Key ?? error.Code, error.Args, error.Message);
    }

    public bool Has(string key) => Lookup(key, out _, out _);

    public string Label(string? labelOrKey)
    {
        if (string.IsNullOrEmpty(labelOrKey))
        {
            return string.Empty;
        }

        var trimmed = labelOrKey.AsSpan().Trim();
        if (trimmed.Length > 1 && trimmed[0] == '{' && trimmed[^1] == '}')
        {
            var text = LocalizedText.Parse(labelOrKey);
            if (!text.IsEmpty)
            {
                return Label(text, labelOrKey);
            }
        }

        return KeyShape().IsMatch(labelOrKey) && Lookup(labelOrKey, out _, out _) ? Render(labelOrKey, null, labelOrKey) : labelOrKey;
    }

    public string Label(LocalizedText text, string? fallback = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Resolve(_chain) ?? fallback ?? string.Empty;
    }

    private string Render(string key, IReadOnlyDictionary<string, object?>? args, string? fallback)
    {
        if (!Lookup(key, out var template, out var language))
        {
            return fallback ?? key;
        }

        return _format.Format(template, args, language, Culture);
    }

    private bool Lookup(string key, out string template, out string language)
    {
        var tenant = _tenant?.Current;
        foreach (var candidate in _chain)
        {
            if (tenant is { } t && _overrides.TryGet(t, candidate, key, out template))
            {
                language = candidate;
                return true;
            }

            if (_catalog.TryGet(candidate, key, out template))
            {
                language = candidate;
                return true;
            }
        }

        template = string.Empty;
        language = _catalog.DefaultLanguage;
        return false;
    }

    [GeneratedRegex("^[a-z][a-z0-9_-]*(\\.[A-Za-z0-9_-]+)+$")]
    private static partial Regex KeyShape();
}

/// <summary>Formatowanie zależne od kultury (daty, liczby, kwoty). Kwota w API/danych pozostaje decimal-string + waluta; to tylko prezentacja.</summary>
public static class TranslatorFormatting
{
    public static string FormatDate(this ITranslator translator, DateOnly date) => date.ToString("d", Culture(translator));

    public static string FormatDateTime(this ITranslator translator, DateTimeOffset value) => value.ToString("g", Culture(translator));

    public static string FormatNumber(this ITranslator translator, decimal value, int? decimals = null) =>
        value.ToString(decimals is { } d ? "N" + d.ToString(CultureInfo.InvariantCulture) : "#,##0.###", Culture(translator));

    /// <summary>Kwota do wyświetlenia: liczba w kulturze języka + kod waluty bez zmian (np. <c>1 234,50 PLN</c>).</summary>
    public static string FormatMoney(this ITranslator translator, decimal amount, string currency) =>
        amount.ToString("N2", Culture(translator)) + " " + currency;

    private static CultureInfo Culture(ITranslator translator)
    {
        ArgumentNullException.ThrowIfNull(translator);
        return translator.Culture;
    }
}

/// <summary>Pamięć podręczna z TTL i jawnym unieważnianiem (nadpisania firmy, preferencje języka).</summary>
internal sealed class TtlCache<TKey, TValue>(TimeProvider time, TimeSpan ttl)
    where TKey : notnull
{
    private readonly ConcurrentDictionary<TKey, (DateTimeOffset LoadedAt, TValue Value)> _items = new();

    public bool TryGet(TKey key, out TValue value)
    {
        if (_items.TryGetValue(key, out var entry) && time.GetUtcNow() - entry.LoadedAt < ttl)
        {
            value = entry.Value;
            return true;
        }

        value = default!;
        return false;
    }

    public void Set(TKey key, TValue value) => _items[key] = (time.GetUtcNow(), value);

    public void Remove(TKey key) => _items.TryRemove(key, out _);
}

/// <summary>Nadpisania tłumaczeń firmy (ładowane asynchronicznie przez middleware/usługi, odczyt synchroniczny w <see cref="ITranslator"/>).</summary>
public interface ITenantTranslationOverrides
{
    Task EnsureLoadedAsync(TenantId tenant, CancellationToken cancellationToken);

    bool TryGet(TenantId tenant, string language, string key, out string text);

    /// <summary>Nadpisania firmy dla języka (klucz → tekst); puste, gdy nie załadowano.</summary>
    IReadOnlyDictionary<string, string> Snapshot(TenantId tenant, string language);

    void Invalidate(TenantId tenant);
}

/// <summary>Preferencje języka z bazy (użytkownik, firma) z krótkim cache; używane przez middleware i wysyłkę e-maili.</summary>
public interface ILanguagePreferences
{
    Task<string?> GetUserLanguageAsync(UserId user, CancellationToken cancellationToken);

    Task<string?> GetFirmLanguageAsync(TenantId tenant, CancellationToken cancellationToken);

    void InvalidateUser(UserId user);

    void InvalidateFirm(TenantId tenant);
}

internal sealed class TenantTranslationOverrides(IServiceScopeFactory scopes, TimeProvider time, IOptions<TlumaczeniaOptions> options) : ITenantTranslationOverrides
{
    private static readonly IReadOnlyDictionary<string, string> Empty = new Dictionary<string, string>();

    private readonly TtlCache<Guid, Dictionary<string, Dictionary<string, string>>> _cache = new(time, TimeSpan.FromSeconds(Math.Max(1, options.Value.CacheSekundy)));

    public async Task EnsureLoadedAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        if (_cache.TryGet(tenant.Value, out _))
        {
            return;
        }

        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var list = await sp.GetRequiredService<INadpisaniaTlumaczenRepository>().ListAsync(null, cancellationToken).ConfigureAwait(false);
        var map = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in list)
        {
            if (!map.TryGetValue(n.Jezyk, out var inner))
            {
                map[n.Jezyk] = inner = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            inner[n.Klucz] = n.Tekst;
        }

        _cache.Set(tenant.Value, map);
    }

    public bool TryGet(TenantId tenant, string language, string key, out string text)
    {
        if (_cache.TryGet(tenant.Value, out var map) && map.TryGetValue(language, out var inner) && inner.TryGetValue(key, out var found))
        {
            text = found;
            return true;
        }

        text = string.Empty;
        return false;
    }

    public IReadOnlyDictionary<string, string> Snapshot(TenantId tenant, string language) =>
        _cache.TryGet(tenant.Value, out var map) && map.TryGetValue(language, out var inner) ? inner : Empty;

    public void Invalidate(TenantId tenant) => _cache.Remove(tenant.Value);
}

internal sealed class LanguagePreferences(IServiceScopeFactory scopes, TimeProvider time, IOptions<TlumaczeniaOptions> options) : ILanguagePreferences
{
    private static readonly TimeSpan MinTtl = TimeSpan.FromSeconds(1);

    private readonly TtlCache<Guid, string?> _users = new(time, TimeSpan.FromSeconds(Math.Max(MinTtl.TotalSeconds, options.Value.CacheSekundy)));
    private readonly TtlCache<Guid, string?> _firms = new(time, TimeSpan.FromSeconds(Math.Max(MinTtl.TotalSeconds, options.Value.CacheSekundy)));

    public async Task<string?> GetUserLanguageAsync(UserId user, CancellationToken cancellationToken)
    {
        if (_users.TryGet(user.Value, out var cached))
        {
            return cached;
        }

        using var scope = scopes.CreateScope();
        var found = await scope.ServiceProvider.GetRequiredService<IJezykiRepository>().GetUzytkownikAsync(user, cancellationToken).ConfigureAwait(false);
        _users.Set(user.Value, found?.Jezyk);
        return found?.Jezyk;
    }

    public async Task<string?> GetFirmLanguageAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        if (_firms.TryGet(tenant.Value, out var cached))
        {
            return cached;
        }

        using var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant, null);
        var found = await scope.ServiceProvider.GetRequiredService<IJezykiRepository>().GetFirmaAsync(cancellationToken).ConfigureAwait(false);
        _firms.Set(tenant.Value, found?.Jezyk);
        return found?.Jezyk;
    }

    public void InvalidateUser(UserId user) => _users.Remove(user.Value);

    public void InvalidateFirm(TenantId tenant) => _firms.Remove(tenant.Value);
}
