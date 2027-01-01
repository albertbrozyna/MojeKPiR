using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Dokumenty;

public readonly record struct SeriaNumeracjiId(Guid Value) : IStronglyTypedId;

public enum ResetNumeracji
{
    Brak = 0,
    Roczny = 1,
    Miesieczny = 2,
}

[EventContract("dokumenty.seria-changed", 1)]
public sealed record SeriaNumeracjiZmieniona(Guid TenantId, Guid SeriaId) : IDomainEvent;

/// <summary>
/// Wzorzec numeru z tokenami <c>{NR}</c>, <c>{NR:000}</c> (dopełnienie zerami), <c>{MM}</c>, <c>{RRRR}</c>, <c>{RR}</c>, <c>{KW}</c> i stałym tekstem.
/// Parsowanie jest czystą funkcją (numer + data → tekst), niezależną od bazy.
/// </summary>
public sealed partial class WzorzecNumeru
{
    private static readonly Regex Tokeny = TokenRegex();
    private readonly List<(string? Literal, string? Token, int Szerokosc)> _czesci;

    private WzorzecNumeru(string tekst, List<(string?, string?, int)> czesci)
    {
        Tekst = tekst;
        _czesci = czesci;
    }

    public string Tekst { get; }

    public bool ZawieraRok => _czesci.Any(c => c.Token is "RRRR" or "RR");

    public bool ZawieraMiesiac => _czesci.Any(c => c.Token is "MM" or "KW");

    public static Result<WzorzecNumeru> Parsuj(string? tekst)
    {
        if (string.IsNullOrWhiteSpace(tekst) || tekst.Length > 64)
        {
            return Error.Validation("numeracja.wzorzec", "Wzorzec jest wymagany (do 64 znaków).");
        }

        var czesci = new List<(string?, string?, int)>();
        var pozycja = 0;
        foreach (Match m in Tokeny.Matches(tekst))
        {
            if (m.Index > pozycja)
            {
                czesci.Add((tekst[pozycja..m.Index], null, 0));
            }

            var token = m.Groups["t"].Value;
            czesci.Add((null, token, token == "NR" && m.Groups["w"].Success ? m.Groups["w"].Value.Length : 0));
            pozycja = m.Index + m.Length;
        }

        if (pozycja < tekst.Length)
        {
            czesci.Add((tekst[pozycja..], null, 0));
        }

        if (czesci.Count(c => c.Item2 == "NR") != 1)
        {
            return Error.Validation("numeracja.wzorzec", "Wzorzec musi zawierać dokładnie jeden token {NR}.");
        }

        // Pozostałe nawiasy klamrowe to nierozpoznane tokeny; dozwolone znaki stałe: litery, cyfry, spacja i / - _ . #
        var literaly = string.Concat(czesci.Where(c => c.Item1 is not null).Select(c => c.Item1));
        if (literaly.Any(c => !(char.IsLetterOrDigit(c) || c is ' ' or '/' or '-' or '_' or '.' or '#')))
        {
            return Error.Validation("numeracja.wzorzec", "Wzorzec zawiera nierozpoznany token lub niedozwolony znak.");
        }

        return new WzorzecNumeru(tekst, czesci);
    }

    /// <summary>Klucz okresu licznika dla danej daty i trybu resetu (np. <c>2026</c>, <c>2026-03</c>, <c>all</c>).</summary>
    public static string KluczOkresu(ResetNumeracji reset, DateOnly data) => reset switch
    {
        ResetNumeracji.Roczny => data.Year.ToString("0000", CultureInfo.InvariantCulture),
        ResetNumeracji.Miesieczny => data.ToString("yyyy-MM", CultureInfo.InvariantCulture),
        _ => "all",
    };

    public string Formatuj(long numer, DateOnly data)
    {
        var sb = new StringBuilder();
        foreach (var (literal, token, szerokosc) in _czesci)
        {
            sb.Append(token switch
            {
                null => literal,
                "NR" => numer.ToString(CultureInfo.InvariantCulture).PadLeft(szerokosc, '0'),
                "MM" => data.Month.ToString("00", CultureInfo.InvariantCulture),
                "RRRR" => data.Year.ToString("0000", CultureInfo.InvariantCulture),
                "RR" => (data.Year % 100).ToString("00", CultureInfo.InvariantCulture),
                "KW" => ((data.Month - 1) / 3 + 1).ToString(CultureInfo.InvariantCulture),
                _ => string.Empty,
            });
        }

        return sb.ToString();
    }

    /// <summary>Numer kolejny odczytany z numeru dokumentu albo <c>null</c>, gdy numer nie pasuje do wzorca (np. wpisany ręcznie).</summary>
    public long? Odczytaj(string? numerDokumentu)
    {
        if (string.IsNullOrEmpty(numerDokumentu))
        {
            return null;
        }

        var wzor = new StringBuilder("^");
        foreach (var (literal, token, szerokosc) in _czesci)
        {
            wzor.Append(token switch
            {
                null => Regex.Escape(literal!),
                "NR" => string.Create(CultureInfo.InvariantCulture, $"(?<nr>[0-9]{{{Math.Max(1, szerokosc)},18}})"),
                "RRRR" => "[0-9]{4}",
                "KW" => "[1-4]",
                _ => "[0-9]{2}",
            });
        }

        var m = Regex.Match(numerDokumentu, wzor.Append('$').ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        return m.Success ? long.Parse(m.Groups["nr"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture) : null;
    }

    [GeneratedRegex(@"\{(?:(?<t>NR)(?::(?<w>0+))?|(?<t>MM|RRRR|RR|KW))\}", RegexOptions.CultureInvariant)]
    private static partial Regex TokenRegex();
}

/// <summary>Seria numeracji dokumentów. Jedna aktywna seria na typ dokumentu (wybór serii przy zatwierdzaniu jest jednoznaczny).</summary>
public sealed class SeriaNumeracji : AggregateRoot<SeriaNumeracjiId>, ITenantOwned
{
    public const int MaksymalnaDlugoscKodu = 16;

    private List<string> _typyDokumentow = [];

    private SeriaNumeracji()
        : base(new SeriaNumeracjiId(Guid.AllBitsSet))
    {
    }

    private SeriaNumeracji(SeriaNumeracjiId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Kod { get; private set; } = string.Empty;

    public string Nazwa { get; private set; } = string.Empty;

    public IReadOnlyList<string> TypyDokumentow => _typyDokumentow.AsReadOnly();

    public string Wzorzec { get; private set; } = string.Empty;

    public ResetNumeracji Reset { get; private set; }

    public bool Aktywna { get; private set; }

    public static Result<SeriaNumeracji> Utworz(
        SeriaNumeracjiId id, TenantId tenantId, string? kod, string? nazwa, IEnumerable<string>? typy, string? wzorzec, ResetNumeracji reset)
    {
        var seria = new SeriaNumeracji(id) { TenantId = tenantId, Aktywna = true };
        if (string.IsNullOrWhiteSpace(kod) || kod.Trim().Length > MaksymalnaDlugoscKodu || !kod.Trim().All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            return Error.Validation("numeracja.kod", $"Kod serii: litery/cyfry/-/_ (do {MaksymalnaDlugoscKodu} znaków).");
        }

        seria.Kod = kod.Trim().ToUpperInvariant();
        var wynik = seria.Ustaw(nazwa, typy, wzorzec, reset);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        seria.Raise(new SeriaNumeracjiZmieniona(tenantId.Value, id.Value));
        return seria;
    }

    /// <summary>Zmiana wzorca/typów jest dozwolona tylko, gdy w bieżącym okresie resetu nie wydano jeszcze numerów (<paramref name="wydanoWOkresie"/>).</summary>
    public Result Zmien(string? nazwa, IEnumerable<string>? typy, string? wzorzec, ResetNumeracji reset, bool wydanoWOkresie)
    {
        var wzorzecZmieniony = wzorzec?.Trim() != Wzorzec || reset != Reset;
        if (wydanoWOkresie && wzorzecZmieniony)
        {
            return Error.BusinessRule("numeracja.wzorzec_zablokowany", "Wzorca i resetu nie można zmienić po wydaniu numerów w bieżącym okresie.");
        }

        var wynik = Ustaw(nazwa, typy, wzorzec, reset);
        if (wynik.IsSuccess)
        {
            Raise(new SeriaNumeracjiZmieniona(TenantId.Value, Id.Value));
        }

        return wynik;
    }

    public Result Dezaktywuj()
    {
        if (!Aktywna)
        {
            return Error.BusinessRule("numeracja.nieaktywna", "Seria jest już nieaktywna.");
        }

        Aktywna = false;
        Raise(new SeriaNumeracjiZmieniona(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public Result Aktywuj()
    {
        if (Aktywna)
        {
            return Error.BusinessRule("numeracja.aktywna", "Seria jest już aktywna.");
        }

        Aktywna = true;
        Raise(new SeriaNumeracjiZmieniona(TenantId.Value, Id.Value));
        return Result.Success();
    }

    public WzorzecNumeru ParsowanyWzorzec => WzorzecNumeru.Parsuj(Wzorzec).Value;

    private Result Ustaw(string? nazwa, IEnumerable<string>? typy, string? wzorzec, ResetNumeracji reset)
    {
        var bledy = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(nazwa) || nazwa.Trim().Length > 100)
        {
            bledy["nazwa"] = ["Nazwa jest wymagana (do 100 znaków)."];
        }

        var typyLista = (typy ?? []).Select(t => t.Trim().ToUpperInvariant()).Where(t => t.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        if (typyLista.Count is 0 or > 20 || typyLista.Any(t => t.Length > 16))
        {
            bledy["typyDokumentow"] = ["Podaj od 1 do 20 kodów typów dokumentów (do 16 znaków)."];
        }

        var parsowany = WzorzecNumeru.Parsuj(wzorzec);
        if (parsowany.IsFailure)
        {
            bledy["wzorzec"] = [parsowany.Error.Message];
        }
        else
        {
            // Unikalność numeru między okresami: reset wymaga w wzorcu elementów okresu.
            if (reset == ResetNumeracji.Roczny && !parsowany.Value.ZawieraRok)
            {
                bledy["wzorzec"] = ["Przy resecie rocznym wzorzec musi zawierać {RRRR} lub {RR}."];
            }

            if (reset == ResetNumeracji.Miesieczny && !(parsowany.Value.ZawieraRok && parsowany.Value.ZawieraMiesiac))
            {
                bledy["wzorzec"] = ["Przy resecie miesięcznym wzorzec musi zawierać rok ({RRRR}/{RR}) i miesiąc ({MM})."];
            }
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("numeracja.niepoprawna", "Seria numeracji jest niepoprawna.", bledy);
        }

        Nazwa = nazwa!.Trim();
        _typyDokumentow = typyLista;
        Wzorzec = wzorzec!.Trim();
        Reset = reset;
        return Result.Success();
    }
}
