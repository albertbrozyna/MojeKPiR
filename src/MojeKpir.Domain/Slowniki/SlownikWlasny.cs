using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;
using MojeKpir.Domain.Tlumaczenia;

namespace MojeKpir.Domain.Slowniki;

public readonly record struct SlownikWlasnyId(Guid Value) : IStronglyTypedId;

/// <summary>
/// Pozycja słownika własnego (ADR-068). Kod jest stały (zapisywany w wartościach pól własnych i innych danych), etykieta wielojęzyczna
/// (<see cref="LocalizedText"/>, fallback jak w innych danych). Pozycji się nie usuwa — tylko dezaktywuje (mogą być użyte w danych).
/// </summary>
public sealed record PozycjaSlownika(string Kod, LocalizedText Etykieta, int Kolejnosc, bool Aktywna, string? Kolor, string? Wartosc);

/// <summary>Tekst wielojęzyczny z formularza: tekst domyślny (bez języka) i opcjonalne tłumaczenia <c>język → tekst</c>.</summary>
public sealed record TekstWielojezyczny(string? Tekst, IReadOnlyDictionary<string, string>? Tlumaczenia = null);

/// <summary>
/// Słownik własny użytkownika (per firma/tenant): lista wartości do wyboru w polach własnych i innych modułach (ADR-068).
/// Kod słownika jest unikalny w firmie i niezmienny; pozycje nie są usuwane, tylko dezaktywowane.
/// </summary>
public sealed partial class SlownikWlasny : AggregateRoot<SlownikWlasnyId>, ITenantOwned
{
    public const int MaksymalnaDlugoscKodu = 64;
    public const int MaksymalnaDlugoscNazwy = 200;
    public const int MaksymalnaDlugoscOpisu = 1000;
    public const int MaksymalnaDlugoscEtykiety = 200;
    public const int MaksymalnaDlugoscWartosci = 200;
    public const int MaksymalnaLiczbaPozycji = 500;
    public const int MaksymalnaLiczbaTlumaczen = 20;
    public const int KrokKolejnosci = 10;

    private List<PozycjaSlownika> _pozycje = [];

    private SlownikWlasny()
        : base(new SlownikWlasnyId(Guid.AllBitsSet))
    {
    }

    private SlownikWlasny(SlownikWlasnyId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    /// <summary>Kod (małe litery, cyfry, <c>_ . -</c>); unikalny w firmie, niezmienny.</summary>
    public string Kod { get; private set; } = string.Empty;

    public LocalizedText Nazwa { get; private set; } = LocalizedText.Empty;

    public string? Opis { get; private set; }

    public bool Aktywny { get; private set; } = true;

    public DateTimeOffset UtworzonoO { get; private set; }

    /// <summary>Pozycje w kolejności wyświetlania (aktywne i nieaktywne).</summary>
    public IReadOnlyList<PozycjaSlownika> Pozycje => [.. _pozycje.OrderBy(p => p.Kolejnosc).ThenBy(p => p.Kod, StringComparer.Ordinal)];

    public static string NormalizujKod(string? kod) => (kod ?? string.Empty).Trim().ToLowerInvariant();

    public static bool PoprawnyKod(string? kod) => kod is { Length: > 0 and <= MaksymalnaDlugoscKodu } && FormatKodu().IsMatch(kod);

    public static Result<SlownikWlasny> Utworz(SlownikWlasnyId id, TenantId tenantId, string? kod, TekstWielojezyczny? nazwa, string? opis, DateTimeOffset teraz)
    {
        var k = NormalizujKod(kod);
        if (!PoprawnyKod(k))
        {
            return BladKodu("kod");
        }

        var slownik = new SlownikWlasny(id) { TenantId = tenantId, Kod = k, UtworzonoO = teraz };
        var wynik = slownik.Zmien(nazwa, opis);
        return wynik.IsFailure ? wynik.Error : slownik;
    }

    public Result Zmien(TekstWielojezyczny? nazwa, string? opis)
    {
        var tekst = Tekst(nazwa, MaksymalnaDlugoscNazwy, "nazwa");
        if (tekst.IsFailure)
        {
            return tekst.Error;
        }

        if (opis is { Length: > MaksymalnaDlugoscOpisu })
        {
            return Error.Validation("slownik.niepoprawny", "Dane słownika są niepoprawne.", new Dictionary<string, string[]> { ["opis"] = [$"Opis może mieć najwyżej {MaksymalnaDlugoscOpisu} znaków."] });
        }

        Nazwa = tekst.Value;
        Opis = string.IsNullOrWhiteSpace(opis) ? null : opis.Trim();
        return Result.Success();
    }

    public Result Dezaktywuj()
    {
        if (!Aktywny)
        {
            return Error.BusinessRule("slownik.juz_nieaktywny", "Słownik jest już nieaktywny.");
        }

        Aktywny = false;
        return Result.Success();
    }

    public Result Aktywuj()
    {
        if (Aktywny)
        {
            return Error.BusinessRule("slownik.juz_aktywny", "Słownik jest już aktywny.");
        }

        Aktywny = true;
        return Result.Success();
    }

    public Result DodajPozycje(string? kod, TekstWielojezyczny? etykieta, string? kolor, string? wartosc)
    {
        var k = NormalizujKod(kod);
        if (!PoprawnyKod(k))
        {
            return BladKodu("kod");
        }

        if (_pozycje.Count >= MaksymalnaLiczbaPozycji)
        {
            return Error.BusinessRule("slownik.limit_pozycji", $"Słownik może mieć najwyżej {MaksymalnaLiczbaPozycji} pozycji.");
        }

        if (_pozycje.Any(p => p.Kod == k))
        {
            return Error.Conflict("slownik.pozycja_istnieje", "Pozycja o tym kodzie już istnieje w słowniku (także nieaktywna).");
        }

        var dane = DanePozycji(etykieta, kolor, wartosc);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        var kolejnosc = _pozycje.Count == 0 ? KrokKolejnosci : _pozycje.Max(p => p.Kolejnosc) + KrokKolejnosci;
        _pozycje = [.. _pozycje, new PozycjaSlownika(k, dane.Value.Etykieta, kolejnosc, true, dane.Value.Kolor, dane.Value.Wartosc)];
        return Result.Success();
    }

    public Result ZmienPozycje(string? kod, TekstWielojezyczny? etykieta, string? kolor, string? wartosc)
    {
        if (Znajdz(kod) is not { } pozycja)
        {
            return BrakPozycji;
        }

        var dane = DanePozycji(etykieta, kolor, wartosc);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        Zastap(pozycja, pozycja with { Etykieta = dane.Value.Etykieta, Kolor = dane.Value.Kolor, Wartosc = dane.Value.Wartosc });
        return Result.Success();
    }

    public Result DezaktywujPozycje(string? kod)
    {
        if (Znajdz(kod) is not { } pozycja)
        {
            return BrakPozycji;
        }

        if (!pozycja.Aktywna)
        {
            return Error.BusinessRule("slownik.pozycja_juz_nieaktywna", "Pozycja jest już nieaktywna.");
        }

        Zastap(pozycja, pozycja with { Aktywna = false });
        return Result.Success();
    }

    public Result AktywujPozycje(string? kod)
    {
        if (Znajdz(kod) is not { } pozycja)
        {
            return BrakPozycji;
        }

        if (pozycja.Aktywna)
        {
            return Error.BusinessRule("slownik.pozycja_juz_aktywna", "Pozycja jest już aktywna.");
        }

        Zastap(pozycja, pozycja with { Aktywna = true });
        return Result.Success();
    }

    /// <summary>Nowa kolejność: lista musi zawierać każdy kod pozycji dokładnie raz (aktywne i nieaktywne).</summary>
    public Result UstawKolejnosc(IReadOnlyList<string>? kody)
    {
        var lista = (kody ?? []).Select(NormalizujKod).ToList();
        var obecne = _pozycje.Select(p => p.Kod).ToHashSet(StringComparer.Ordinal);
        if (lista.Count != obecne.Count || lista.Distinct(StringComparer.Ordinal).Count() != lista.Count || !lista.All(obecne.Contains))
        {
            return Error.Validation(
                "slownik.kolejnosc", "Kolejność musi zawierać każdy kod pozycji słownika dokładnie raz.",
                new Dictionary<string, string[]> { ["kody"] = ["Podaj wszystkie kody pozycji (także nieaktywnych) bez powtórzeń."] });
        }

        _pozycje = [.. lista.Select((k, i) => _pozycje.First(p => p.Kod == k) with { Kolejnosc = (i + 1) * KrokKolejnosci })];
        return Result.Success();
    }

    /// <summary>Buduje tekst wielojęzyczny: tekst domyślny jest wymagany, tłumaczenia mają poprawne kody języków i ograniczoną długość.</summary>
    public static Result<LocalizedText> Tekst(TekstWielojezyczny? tekst, int maksymalnaDlugosc, string pole)
    {
        var bazowy = tekst?.Tekst?.Trim();
        if (string.IsNullOrEmpty(bazowy) || bazowy.Length > maksymalnaDlugosc)
        {
            return Error.Validation(
                "slownik.tekst", "Tekst jest wymagany i ma ograniczoną długość.",
                new Dictionary<string, string[]> { [pole] = [$"Wymagany tekst, najwyżej {maksymalnaDlugosc} znaków."] });
        }

        var wartosci = new List<KeyValuePair<string, string>> { new(LocalizedText.NeutralKey, bazowy) };
        var tlumaczenia = tekst!.Tlumaczenia ?? new Dictionary<string, string>();
        if (tlumaczenia.Count > MaksymalnaLiczbaTlumaczen)
        {
            return Error.Validation(
                "slownik.tekst", "Tekst jest wymagany i ma ograniczoną długość.",
                new Dictionary<string, string[]> { [pole] = [$"Najwyżej {MaksymalnaLiczbaTlumaczen} tłumaczeń."] });
        }

        foreach (var (jezyk, wartosc) in tlumaczenia)
        {
            var kod = jezyk is null ? null : ReguliTlumaczen.Normalizuj(jezyk);
            var t = wartosc?.Trim();
            if (!ReguliTlumaczen.PoprawnyKodJezyka(kod) || t is null || t.Length > maksymalnaDlugosc)
            {
                return Error.Validation(
                    "slownik.tekst", "Tekst jest wymagany i ma ograniczoną długość.",
                    new Dictionary<string, string[]> { [pole] = [$"Tłumaczenie '{jezyk}': poprawny kod języka i tekst do {maksymalnaDlugosc} znaków."] });
            }

            if (t.Length > 0)
            {
                wartosci.Add(new(kod!, t));
            }
        }

        return LocalizedText.Of(wartosci);
    }

    private static readonly Error BrakPozycji = Error.NotFound("slownik.pozycja_nie_istnieje", "Pozycja słownika nie istnieje.");

    private PozycjaSlownika? Znajdz(string? kod)
    {
        var k = NormalizujKod(kod);
        return _pozycje.FirstOrDefault(p => p.Kod == k);
    }

    private void Zastap(PozycjaSlownika stara, PozycjaSlownika nowa) => _pozycje = [.. _pozycje.Select(p => ReferenceEquals(p, stara) ? nowa : p)];

    private static Result<(LocalizedText Etykieta, string? Kolor, string? Wartosc)> DanePozycji(TekstWielojezyczny? etykieta, string? kolor, string? wartosc)
    {
        var tekst = Tekst(etykieta, MaksymalnaDlugoscEtykiety, "etykieta");
        if (tekst.IsFailure)
        {
            return tekst.Error;
        }

        var k = string.IsNullOrWhiteSpace(kolor) ? null : kolor.Trim().ToLowerInvariant();
        if (k is not null && !FormatKoloru().IsMatch(k))
        {
            return Error.Validation("slownik.niepoprawny", "Dane słownika są niepoprawne.", new Dictionary<string, string[]> { ["kolor"] = ["Kolor w formacie #rrggbb."] });
        }

        var w = string.IsNullOrWhiteSpace(wartosc) ? null : wartosc.Trim();
        if (w is { Length: > MaksymalnaDlugoscWartosci })
        {
            return Error.Validation(
                "slownik.niepoprawny", "Dane słownika są niepoprawne.",
                new Dictionary<string, string[]> { ["wartosc"] = [$"Wartość pomocnicza może mieć najwyżej {MaksymalnaDlugoscWartosci} znaków."] });
        }

        return (tekst.Value, k, w);
    }

    private static Error BladKodu(string pole) => Error.Validation(
        "slownik.kod", "Kod jest niepoprawny.",
        new Dictionary<string, string[]> { [pole] = [$"Kod: małe litery, cyfry oraz _ . - (zaczyna się literą lub cyfrą, najwyżej {MaksymalnaDlugoscKodu} znaków)."] });

    [GeneratedRegex("^[a-z0-9][a-z0-9_.-]*$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex FormatKodu();

    [GeneratedRegex("^#[0-9a-f]{6}$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex FormatKoloru();
}
