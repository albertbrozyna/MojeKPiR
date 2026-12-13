using System.Globalization;
using Microsoft.Extensions.Options;
using MojeKpir.Domain.Tlumaczenia;

namespace MojeKpir.Application.Tlumaczenia;

/// <summary>Opcje tłumaczeń (sekcja <c>Tlumaczenia</c>, ADR-064).</summary>
public sealed class TlumaczeniaOptions
{
    public const string Section = "Tlumaczenia";

    /// <summary>Język źródłowy (źródło prawdy komunikatów) i ostatnie ogniwo łańcucha fallbacku przed samym kluczem.</summary>
    public string JezykDomyslny { get; set; } = "pl";

    /// <summary>Czas życia (sekundy) pamięci podręcznej nadpisań firmy i preferencji języka; edycja unieważnia ją od razu w tej instancji.</summary>
    public int CacheSekundy { get; set; } = 60;
}

/// <summary>Skąd pochodzi język bieżącego żądania.</summary>
public enum ZrodloJezyka
{
    Domyslny,
    Naglowek,
    Uzytkownik,
    Firma,
    Jawny,
}

/// <summary>
/// Język bieżącego żądania/zadania (scoped, jawna zależność — nie globalny stan). Ustawiany przez middleware API
/// (<c>Accept-Language</c> → preferencja użytkownika → język firmy → domyślny), poza HTTP zostaje językiem domyślnym.
/// </summary>
public interface ICurrentLanguage
{
    /// <summary>Kod języka w formie kanonicznej (np. <c>pl</c>, <c>en</c>, <c>pt-BR</c>).</summary>
    string Code { get; }

    CultureInfo Culture { get; }

    /// <summary>Kolejność prób dla brakującego klucza: język bieżący, język firmy, język domyślny.</summary>
    IReadOnlyList<string> Chain { get; }

    ZrodloJezyka Source { get; }
}

/// <summary>Implementacja <see cref="ICurrentLanguage"/> ustawiana raz na żądanie.</summary>
public sealed class CurrentLanguage(IOptions<TlumaczeniaOptions> options) : ICurrentLanguage
{
    private string _code = options.Value.JezykDomyslny;
    private CultureInfo? _culture;
    private IReadOnlyList<string>? _chain;

    public string Code => _code;

    public CultureInfo Culture => _culture ??= JezykSupport.Culture(_code);

    public IReadOnlyList<string> Chain => _chain ??= JezykSupport.Chain(_code, options.Value.JezykDomyslny);

    public ZrodloJezyka Source { get; private set; } = ZrodloJezyka.Domyslny;

    /// <summary>Ustawia język żądania; <paramref name="chain"/> to dodatkowe języki (np. firmy) przed domyślnym.</summary>
    public void Set(string code, ZrodloJezyka source, IEnumerable<string>? chain = null)
    {
        _code = ReguliTlumaczen.Normalizuj(code);
        _culture = null;
        Source = source;
        _chain = JezykSupport.Chain(_code, options.Value.JezykDomyslny, chain);
    }
}

public static class JezykSupport
{
    /// <summary>Kultura dla kodu języka; nieznana kultura to kultura niezmienna (nigdy wyjątek).</summary>
    public static CultureInfo Culture(string code)
    {
        try
        {
            return CultureInfo.GetCultureInfo(code);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.InvariantCulture;
        }
    }

    /// <summary>Łańcuch: kod (i sam język bez regionu), dodatkowe, domyślny — bez duplikatów, w kolejności.</summary>
    public static IReadOnlyList<string> Chain(string code, string defaultLanguage, IEnumerable<string>? extra = null)
    {
        var result = new List<string>();
        void Add(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var n = ReguliTlumaczen.Normalizuj(value);
            if (!result.Contains(n, StringComparer.OrdinalIgnoreCase))
            {
                result.Add(n);
            }

            var dash = n.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0 && !result.Contains(n[..dash], StringComparer.OrdinalIgnoreCase))
            {
                result.Add(n[..dash]);
            }
        }

        Add(code);
        foreach (var e in extra ?? [])
        {
            Add(e);
        }

        Add(defaultLanguage);
        return result;
    }
}

/// <summary>Parser nagłówka <c>Accept-Language</c> (RFC 9110 §12.5.4): języki wg malejącej wagi <c>q</c>, odporny na śmieci.</summary>
public static class AcceptLanguage
{
    public static IReadOnlyList<string> Parse(string? header)
    {
        if (string.IsNullOrWhiteSpace(header) || header.Length > 512)
        {
            return [];
        }

        var items = new List<(string Code, decimal Q, int Index)>();
        var index = 0;
        foreach (var part in header.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var pieces = part.Split(';', StringSplitOptions.TrimEntries);
            var code = pieces[0];
            if (code == "*" || !ReguliTlumaczen.PoprawnyKodJezyka(code))
            {
                continue;
            }

            var q = 1m;
            foreach (var parameter in pieces.Skip(1))
            {
                if (parameter.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                    && decimal.TryParse(parameter[2..], NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                {
                    q = Math.Clamp(parsed, 0, 1);
                }
            }

            if (q > 0)
            {
                items.Add((ReguliTlumaczen.Normalizuj(code), q, index++));
            }
        }

        return items.OrderByDescending(i => i.Q).ThenBy(i => i.Index).Select(i => i.Code).ToList();
    }
}
