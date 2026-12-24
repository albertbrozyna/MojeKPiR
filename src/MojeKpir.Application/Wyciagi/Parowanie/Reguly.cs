using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parowanie;

/// <summary>Kody powodów używane przez cele inne niż rozrachunki; każdy ma wagę w ustawieniach firmy tak samo jak reguła.</summary>
public static class PowodyParowania
{
    public const string KwotaDokladna = "kwota_dokladna";
    public const string RozpoznanyPrzelew = "rozpoznany_przelew";
    public const string OkresWTytule = "okres_w_tytule";
    public const string IstniejacyZapis = "istniejacy_zapis";
}

/// <summary>Powód z domyślną wagą (0–1): prawdopodobieństwo trafienia, gdyby to był jedyny sygnał.</summary>
public sealed record WagaDomyslna(string Kod, decimal Waga);

/// <summary>Transakcja z danymi, których potrzebują reguły; numer rachunku jest jawny tylko w pamięci.</summary>
public sealed class KontekstParowania
{
    private readonly Lazy<IReadOnlySet<string>> _nipy;
    private readonly Lazy<IReadOnlySet<string>> _numeryKsef;
    private readonly Lazy<string> _tytulZwarty;

    public KontekstParowania(TransakcjaBankowa transakcja, string? iban, DaneUstawienParowania ustawienia)
    {
        ArgumentNullException.ThrowIfNull(transakcja);
        Transakcja = transakcja;
        Iban = iban;
        Ustawienia = ustawienia;
        Tytul = (transakcja.Tytul ?? string.Empty).ToUpperInvariant();
        _tytulZwarty = new(() => TekstParowania.Zwarty(Tytul));
        _nipy = new(() => TekstParowania.Nipy(Tytul));
        _numeryKsef = new(() => TekstParowania.NumeryKsef(Tytul));
    }

    public TransakcjaBankowa Transakcja { get; }

    public string? Iban { get; }

    public DaneUstawienParowania Ustawienia { get; }

    /// <summary>Tytuł wielkimi literami.</summary>
    public string Tytul { get; }

    public decimal Kwota => Math.Abs(Transakcja.Kwota);

    public KierunekPlatnosci Kierunek => Transakcja.Kwota > 0m ? KierunekPlatnosci.Wplyw : KierunekPlatnosci.Wyplyw;

    public IReadOnlySet<string> Nipy => _nipy.Value;

    public IReadOnlySet<string> NumeryKsef => _numeryKsef.Value;

    /// <summary>Kontrahenci, do których należy rachunek drugiej strony: z kartoteki albo z wcześniejszych dopasowań.</summary>
    public IReadOnlySet<Guid> KontrahenciRachunku { get; init; } = new HashSet<Guid>();

    /// <summary>Dokumenty, których numery KSeF są w tytule.</summary>
    public IReadOnlySet<Guid> DokumentyKsef { get; init; } = new HashSet<Guid>();

    public bool MaNumer(string numer) => TekstParowania.ZawieraNumer(Tytul, _tytulZwarty.Value, numer);
}

/// <summary>Jeden albo kilka rozrachunków opłacanych jednym przelewem.</summary>
public sealed record KandydatDopasowania(IReadOnlyList<Rozrachunek> Rozrachunki)
{
    public decimal Saldo => Rozrachunki.Sum(r => Math.Abs(r.Saldo));
}

/// <summary>
/// Reguła parowania (ADR-092). Nowa reguła — także z pluginu — to nowa klasa: silnik znajduje ją sam, a jej waga trafia do ustawień firmy.
/// Reguła mówi tylko, czy widzi związek; ile to znaczy, decyduje waga.
/// </summary>
public interface IMatchingRule
{
    string Kod { get; }

    decimal DomyslnaWaga { get; }

    /// <summary><c>null</c>, gdy reguła nic nie mówi o tym kandydacie. <see cref="UzasadnienieDopasowania.Sila"/> 0–1 zmniejsza wagę słabszego sygnału.</summary>
    UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat);
}

internal sealed class KwotaDokladnaRule : IMatchingRule
{
    public string Kod => PowodyParowania.KwotaDokladna;

    public decimal DomyslnaWaga => 0.6m;

    public UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat) => kandydat.Saldo == kontekst.Kwota ? new(Kod, 1m) : null;
}

internal sealed class NumerDokumentuRule : IMatchingRule
{
    public string Kod => "numer_dokumentu";

    public decimal DomyslnaWaga => 0.8m;

    public UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat) =>
        kandydat.Rozrachunki.All(r => kontekst.MaNumer(r.Numer)) ? new(Kod, 1m, TekstParowania.Lista(kandydat.Rozrachunki.Select(r => r.Numer))) : null;
}

internal sealed class NumerKsefRule : IMatchingRule
{
    public string Kod => "numer_ksef";

    public decimal DomyslnaWaga => 0.9m;

    public UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat) =>
        kandydat.Rozrachunki.All(r => r.DokumentId is { } d && kontekst.DokumentyKsef.Contains(d)) ? new(Kod, 1m) : null;
}

internal sealed class RachunekKontrahentaRule : IMatchingRule
{
    public string Kod => "rachunek_kontrahenta";

    public decimal DomyslnaWaga => 0.5m;

    public UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat) =>
        kandydat.Rozrachunki.All(r => r.KontrahentId is { } k && kontekst.KontrahenciRachunku.Contains(k)) ? new(Kod, 1m, kontekst.Transakcja.KontrahentIbanMaskowany) : null;
}

internal sealed class NipWTytuleRule : IMatchingRule
{
    public string Kod => "nip_w_tytule";

    public decimal DomyslnaWaga => 0.4m;

    public UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat) =>
        kandydat.Rozrachunki.All(r => r.KontrahentNip is { } nip && kontekst.Nipy.Contains(TekstParowania.Cyfry(nip))) ? new(Kod, 1m, kandydat.Rozrachunki[0].KontrahentNip) : null;
}

internal sealed class NazwaKontrahentaRule : IMatchingRule
{
    public string Kod => "nazwa_kontrahenta";

    public decimal DomyslnaWaga => 0.3m;

    public UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat) =>
        kandydat.Rozrachunki.All(r => TekstParowania.TaSamaNazwa(r.KontrahentNazwa, kontekst.Transakcja.KontrahentNazwa))
            ? new(Kod, 1m, kandydat.Rozrachunki[0].KontrahentNazwa)
            : null;
}

internal sealed class TerminZblizonyRule : IMatchingRule
{
    public string Kod => "termin_zblizony";

    public decimal DomyslnaWaga => 0.1m;

    public UzasadnienieDopasowania? Ocen(KontekstParowania kontekst, KandydatDopasowania kandydat) =>
        kandydat.Rozrachunki.All(r => Math.Abs((r.Termin ?? r.DataDokumentu).DayNumber - kontekst.Transakcja.DataKsiegowania.DayNumber) <= kontekst.Ustawienia.TolerancjaDni)
            ? new(Kod, 1m, (kandydat.Rozrachunki[0].Termin ?? kandydat.Rozrachunki[0].DataDokumentu).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            : null;
}

/// <summary>Porównywanie tekstów z wyciągu, gdzie bank gubi spacje, ukośniki, polskie znaki i łamie wiersze.</summary>
internal static partial class TekstParowania
{
    private const int MaksymalnaDlugoscWartosci = 200;
    private const int NajkrotszyNumer = 3;
    private const string NumerPrzed = @"(?<![A-Z0-9][/\\_.-]?)";
    private const string NumerPo = @"(?![/\\_-]?[A-Z0-9])";

    private static readonly HashSet<string> SlowaFormyPrawnej = new(
        ["SPOLKA", "OGRANICZONA", "ODPOWIEDZIALNOSCIA", "AKCYJNA", "JAWNA", "KOMANDYTOWA", "CYWILNA", "FIRMA", "SP", "ZOO", "OO", "SA", "SC", "SPK", "SPJ", "PHU", "PPHU", "FHU"], StringComparer.Ordinal);

    public static string Cyfry(string s) => new([.. s.Where(char.IsAsciiDigit)]);

    public static string Zwarty(string s) => new([.. s.ToUpperInvariant().Where(char.IsAsciiLetterOrDigit)]);

    public static string Lista(IEnumerable<string> wartosci)
    {
        var s = string.Join(", ", wartosci);
        return s.Length <= MaksymalnaDlugoscWartosci ? s : string.Concat(s.AsSpan(0, MaksymalnaDlugoscWartosci - 1), "…");
    }

    /// <summary>Numer dokumentu jako całość: „1/2026” nie pasuje do „FV/11/2026” ani „FV/1/2026”.</summary>
    public static bool ZawieraNumer(string tytul, string tytulZwarty, string numer)
    {
        var zwarty = Zwarty(numer);
        if (zwarty.Length < NajkrotszyNumer || !zwarty.Any(char.IsAsciiDigit) || !tytulZwarty.Contains(zwarty, StringComparison.Ordinal))
        {
            return false;
        }

        var wzorzec = string.Join(@"[^A-Z0-9]*", Czlony().Matches(numer.ToUpperInvariant()).Select(m => m.Value));
        return Regex.IsMatch(tytul, NumerPrzed + wzorzec + NumerPo, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    public static HashSet<string> Nipy(string tytul) => [.. NipWTekscie().Matches(tytul).Select(m => Cyfry(m.Value))];

    public static HashSet<string> NumeryKsef(string tytul)
    {
        var wynik = new HashSet<string>(StringComparer.Ordinal);
        foreach (var tekst in new[] { tytul, string.Concat(tytul.Where(c => !char.IsWhiteSpace(c))) })
        {
            wynik.UnionWith(KsefWTekscie().Matches(tekst).Select(m => $"{m.Groups[1].Value}-{m.Groups[2].Value}-{m.Groups[3].Value}-{m.Groups[4].Value}"));
        }

        return wynik;
    }

    public static bool TaSamaNazwa(string? nasza, string? zBanku)
    {
        var a = Slowa(nasza);
        var b = Slowa(zBanku);
        return a.Count > 0 && b.Count > 0 && a.Sum(s => s.Length) >= 4 && a.All(b.Contains);
    }

    private static HashSet<string> Slowa(string? nazwa)
    {
        if (string.IsNullOrWhiteSpace(nazwa))
        {
            return [];
        }

        var bez = new StringBuilder(nazwa.Length);
        foreach (var c in nazwa.ToUpperInvariant().Replace('Ł', 'L').Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
            {
                bez.Append(c);
            }
        }

        return [.. Czlony().Matches(bez.ToString()).Select(m => m.Value).Where(s => s.Length > 1 && !SlowaFormyPrawnej.Contains(s))];
    }

    [GeneratedRegex("[A-Z0-9]+", RegexOptions.CultureInvariant)]
    private static partial Regex Czlony();

    [GeneratedRegex(@"(?<!\d)(?:\d{10}|\d{3}-\d{3}-\d{2}-\d{2}|\d{3}-\d{2}-\d{2}-\d{3})(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex NipWTekscie();

    [GeneratedRegex(@"(?<!\d)(\d{10})-?(\d{8})-?([0-9A-F]{12})-?([0-9A-F]{2})(?![0-9A-F])", RegexOptions.CultureInvariant)]
    private static partial Regex KsefWTekscie();
}
