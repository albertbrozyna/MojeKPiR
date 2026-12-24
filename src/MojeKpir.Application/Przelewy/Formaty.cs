using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

public sealed record StronaPrzelewu(string Nazwa, string? Adres1, string? Adres2, string Nrb);

/// <summary>Treść przelewu — od niej zależy pole tytułu i klasyfikacja w pliku.</summary>
public abstract record TrescPrzelewu;

public sealed record TrescZwykla(string Tytul) : TrescPrzelewu;

/// <summary>Komunikat przelewu podzielonej płatności: kwota VAT, NIP wystawcy, numer faktury (albo numer KSeF).</summary>
public sealed record TrescMpp(decimal KwotaVat, string Nip, string NumerFaktury, string? Opis) : TrescPrzelewu;

/// <summary>Przelew podatkowy; <paramref name="Okres"/> już w zapisie bankowym, np. <c>26M11</c>.</summary>
public sealed record TrescPodatkowa(string Nip, string Symbol, string Okres, string? Opis) : TrescPrzelewu;

public sealed record PrzelewDoPliku(int Lp, StronaPrzelewu Nadawca, StronaPrzelewu Odbiorca, decimal Kwota, DateOnly Data, TrescPrzelewu Tresc);

/// <summary>
/// Format pliku z paczką przelewów (ADR-098). Kolejny bank, także z pluginu, to nowa klasa — trafia do rejestru ze skanowania assembly.
/// Format sam odpowiada za to, żeby dane użytkownika nie zmieniły budowy pliku (separatory, słowa kluczowe).
/// </summary>
public interface IFormatPaczkiPrzelewow
{
    /// <summary>Stały kod; nazwa pochodzi z tłumaczenia <c>przelewy.format.&lt;kod&gt;</c>.</summary>
    string Kod { get; }

    int Kolejnosc { get; }

    /// <summary>Rozszerzenie pliku z kropką.</summary>
    string Rozszerzenie { get; }

    int MaksymalniePrzelewow { get; }

    /// <summary>Dlaczego tego przelewu nie da się zapisać; <c>null</c> — da się.</summary>
    Error? Sprawdz(PrzelewDoPliku przelew);

    Result<byte[]> Zapisz(IReadOnlyList<PrzelewDoPliku> przelewy);
}

public sealed class RejestrFormatowPaczek
{
    private readonly Dictionary<string, IFormatPaczkiPrzelewow> _formaty;

    public RejestrFormatowPaczek(IEnumerable<IFormatPaczkiPrzelewow> formaty)
    {
        _formaty = formaty.ToDictionary(f => f.Kod, StringComparer.Ordinal);
        Wszystkie = [.. _formaty.Values.OrderBy(f => f.Kolejnosc).ThenBy(f => f.Kod, StringComparer.Ordinal)];
    }

    public IReadOnlyList<IFormatPaczkiPrzelewow> Wszystkie { get; }

    public IFormatPaczkiPrzelewow? Znajdz(string? kod) => kod is null ? null : _formaty.GetValueOrDefault(kod);
}

/// <summary>Oczyszczanie tekstów do plików Elixir-O.</summary>
public static partial class TekstElixir
{
    private const string PolskieLitery = "ąćęłńóśźżĄĆĘŁŃÓŚŹŻ";

    // Część wspólna znaków dozwolonych w opisach Alior, Nest i Pocztowego (ukośnik: Alior i Nest) — reszta zamienia się w odstęp.
    private const string DozwoloneZnaki = " .-/()+";

    [GeneratedRegex(@"(?<przed>^|/)(?<slowo>VAT|IDC|INV|TXT|TI|OKR|SFP|IDP|NIP)(?<po>/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SlowoKluczowe();

    [GeneratedRegex(" {2,}", RegexOptions.CultureInvariant)]
    private static partial Regex Odstepy();

    /// <summary>
    /// Zostawia litery (polskie i podstawowe łacińskie), cyfry i bezpieczne znaki. Separatory pól, wierszy i cudzysłów znikają zawsze, a słowa kluczowe komunikatów
    /// (<c>/VAT/</c>, <c>/TXT/</c>…) tracą ukośniki, więc nazwa ani numer dokumentu nie może udawać części komunikatu.
    /// </summary>
    public static string Oczysc(string? tekst)
    {
        if (string.IsNullOrWhiteSpace(tekst))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(tekst.Length);
        foreach (var c in tekst.Normalize(NormalizationForm.FormC))
        {
            sb.Append(Znak(c));
        }

        var wynik = Odstepy().Replace(sb.ToString(), " ").Trim();
        for (string poprzedni; ;)
        {
            poprzedni = wynik;
            wynik = SlowoKluczowe().Replace(wynik, Rozbroj);
            if (wynik == poprzedni)
            {
                return wynik;
            }
        }
    }

    /// <summary>Po skróceniu sprawdza słowa kluczowe jeszcze raz — obcięcie mogłoby je odsłonić na końcu tekstu.</summary>
    public static string Oczysc(string? tekst, int maks)
    {
        var s = Oczysc(tekst);
        return s.Length <= maks ? s : Oczysc(s[..maks]);
    }

    /// <summary>Dzieli tekst na podpola po 35 znaków; bank łączy je z powrotem bez dodawania odstępów.</summary>
    public static IEnumerable<string> Podpola(string tekst)
    {
        for (var i = 0; i < tekst.Length; i += FormatElixirO.DlugoscPodpola)
        {
            yield return tekst.Substring(i, Math.Min(FormatElixirO.DlugoscPodpola, tekst.Length - i));
        }
    }

    private static string Rozbroj(Match m) =>
        m.Groups["przed"].Index == 0 && m.Groups["przed"].Length == 0 && m.Groups["po"].Length == 0 && m.Length == m.Groups["slowo"].Length
            ? m.Groups["slowo"].Value + "-"
            : $"{(m.Groups["przed"].Length > 0 ? "-" : string.Empty)}{m.Groups["slowo"].Value}{(m.Groups["po"].Length > 0 ? "-" : string.Empty)}";

    private static string Znak(char c)
    {
        if (char.IsAsciiLetterOrDigit(c) || PolskieLitery.Contains(c, StringComparison.Ordinal) || DozwoloneZnaki.Contains(c, StringComparison.Ordinal))
        {
            return c.ToString();
        }

        if (c is '–' or '—' or '−' or '‑')
        {
            return "-";
        }

        // Litery z innymi znakami diakrytycznymi: sama litera podstawowa.
        var baza = c.ToString().Normalize(NormalizationForm.FormD)[0];
        return char.IsAsciiLetter(baza) ? baza.ToString() : c == 'ß' ? "ss" : " ";
    }
}

/// <summary>
/// Elixir-O — tekstowy plik przelewów krajowych importowany przez systemy bankowe. Budowa wg dokumentacji banków (docs/ZRODLA.md, V-19): jeden wiersz na przelew,
/// 16 pól oddzielonych przecinkiem, bez nagłówka i stopki, koniec wiersza CR LF.
/// </summary>
public abstract class FormatElixirO : IFormatPaczkiPrzelewow
{
    public const int DlugoscPodpola = 35;
    private const int PodpolaTytulu = 4;
    private const int DlugoscTytulu = DlugoscPodpola * PodpolaTytulu;
    private const int MaksCyfrKwoty = 12;
    private const string KoniecWiersza = "\r\n";
    private static readonly char[] Zakazane = ['"', '|', '\r', '\n'];

    public abstract string Kod { get; }

    public abstract int Kolejnosc { get; }

    public string Rozszerzenie => ".pli";

    public virtual int MaksymalniePrzelewow => 1000;

    /// <summary>Strona kodowa pliku.</summary>
    protected abstract int StronaKodowa { get; }

    /// <summary>Pole 15 dla podzielonej płatności.</summary>
    protected virtual string KlasaMpp => "53";

    /// <summary>Pole 1 dla przelewu podatkowego.</summary>
    protected virtual string TypPodatkowy => "110";

    /// <summary>Najdłuższy symbol formularza w tytule przelewu podatkowego wg opisu banku.</summary>
    protected virtual int DlugoscSymbolu => 6;

    /// <summary>Pole 16.</summary>
    protected virtual string Informacja(PrzelewDoPliku przelew) => string.Empty;

    public Error? Sprawdz(PrzelewDoPliku przelew)
    {
        ArgumentNullException.ThrowIfNull(przelew);
        if (!Nrb(przelew.Nadawca.Nrb) || !Nrb(przelew.Odbiorca.Nrb))
        {
            return Error.BusinessRule("przelewy.format_rachunek", "Ten format przyjmuje tylko polskie numery rachunków.");
        }

        if (TekstElixir.Oczysc(przelew.Odbiorca.Nazwa).Length == 0 || TekstElixir.Oczysc(przelew.Nadawca.Nazwa).Length == 0)
        {
            return Error.BusinessRule("przelewy.format_nazwa", "Nazwa nadawcy lub odbiorcy nie ma znaków, które przyjmie bank.");
        }

        if (przelew.Kwota <= 0m || Grosze(przelew.Kwota).Length > MaksCyfrKwoty)
        {
            return Error.BusinessRule("przelewy.format_kwota", "Kwota nie mieści się w pliku przelewów.");
        }

        return przelew.Tresc switch
        {
            TrescZwykla z when TekstElixir.Oczysc(z.Tytul).Length == 0 => Error.BusinessRule("przelewy.format_tytul", "Przelew musi mieć tytuł ze znakami, które przyjmie bank."),
            TrescMpp m when TekstElixir.Oczysc(m.NumerFaktury).Length == 0 || !Cyfry(m.Nip, 10) || m.KwotaVat <= 0m || m.KwotaVat > przelew.Kwota =>
                Error.BusinessRule("przelewy.format_mpp", "Komunikat podzielonej płatności jest niepełny."),
            TrescPodatkowa p when !Cyfry(p.Nip, 10) || p.Okres.Length == 0 || !p.Okres.All(char.IsAsciiLetterOrDigit) =>
                Error.BusinessRule("przelewy.format_podatek", "Dane przelewu podatkowego są niepełne."),
            TrescPodatkowa p when p.Symbol.Length == 0 || p.Symbol.Length > DlugoscSymbolu || !p.Symbol.All(c => char.IsAsciiLetterOrDigit(c) || c == '-') =>
                Error.BusinessRule("przelewy.format_symbol", "Opis tego formatu nie przewiduje tak długiego symbolu podatku — wpłać go w banku albo wybierz inny format."),
            _ => null,
        };
    }

    public Result<byte[]> Zapisz(IReadOnlyList<PrzelewDoPliku> przelewy)
    {
        ArgumentNullException.ThrowIfNull(przelewy);
        if (przelewy.Count == 0 || przelewy.Count > MaksymalniePrzelewow)
        {
            return Error.BusinessRule("przelewy.format_liczba", $"Plik może mieć od 1 do {MaksymalniePrzelewow} przelewów.").WithArgs(("max", MaksymalniePrzelewow));
        }

        var sb = new StringBuilder();
        foreach (var p in przelewy)
        {
            if (Sprawdz(p) is { } blad)
            {
                return blad;
            }

            sb.Append(Wiersz(p)).Append(KoniecWiersza);
        }

        // Znaku spoza strony kodowej nie wolno po cichu zamienić na „?” — tekst jest już oczyszczony, więc to byłby błąd programu.
        var kodowanie = CodePagesEncodingProvider.Instance.GetEncoding(StronaKodowa, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)
            ?? throw new InvalidOperationException($"Brak strony kodowej {StronaKodowa}.");
        return kodowanie.GetBytes(sb.ToString());
    }

    private static bool Nrb(string s) => Cyfry(s, 26);

    private static bool Cyfry(string s, int dlugosc) => s.Length == dlugosc && s.All(char.IsAsciiDigit);

    private static string Grosze(decimal kwota) => decimal.ToInt64(kwota * 100m).ToString(CultureInfo.InvariantCulture);

    /// <summary>Numer rozliczeniowy banku: cyfry 3–10 numeru rachunku.</summary>
    private static string Bank(string nrb) => nrb.Substring(2, 8);

    private static string Pole(IEnumerable<string> podpola)
    {
        var lista = podpola.ToList();
        if (lista.Exists(p => p.IndexOfAny(Zakazane) >= 0 || p.Length > DlugoscPodpola))
        {
            throw new InvalidOperationException("Podpole pliku Elixir-O zawiera separator albo jest za długie.");
        }

        return $"\"{string.Join('|', lista)}\"";
    }

    /// <summary>Nadawca w trzech wierszach (tyle przyjmują wszystkie opisane banki): nazwa, ulica, miejscowość.</summary>
    private static string Nadawca(StronaPrzelewu s) => Pole([TekstElixir.Oczysc(s.Nazwa, DlugoscPodpola), TekstElixir.Oczysc(s.Adres1, DlugoscPodpola), TekstElixir.Oczysc(s.Adres2, DlugoscPodpola)]);

    /// <summary>Odbiorca: podpola 1–2 to nazwa, 3–4 adres.</summary>
    private static string Odbiorca(StronaPrzelewu s)
    {
        var nazwa = TekstElixir.Podpola(TekstElixir.Oczysc(s.Nazwa, 2 * DlugoscPodpola)).ToList();
        return Pole([nazwa[0].Trim(), nazwa.Count > 1 ? nazwa[1].Trim() : string.Empty, TekstElixir.Oczysc(s.Adres1, DlugoscPodpola), TekstElixir.Oczysc(s.Adres2, DlugoscPodpola)]);
    }

    private static string Tytul(TrescPrzelewu tresc)
    {
        switch (tresc)
        {
            case TrescMpp m:
                var vat = m.KwotaVat.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
                var opis = TekstElixir.Oczysc(m.Opis, 33);
                return Pole(TekstElixir.Podpola($"/VAT/{vat}/IDC/{m.Nip}/INV/{TekstElixir.Oczysc(m.NumerFaktury, 35)}{(opis.Length > 0 ? "/TXT/" + opis : string.Empty)}"));
            case TrescPodatkowa p:
                return Pole(Podatkowy(["/TI/N" + p.Nip, "/OKR/" + p.Okres, "/SFP/" + p.Symbol], TekstElixir.Oczysc(p.Opis, 30)));
            default:
                return Pole(TekstElixir.Podpola(TekstElixir.Oczysc(((TrescZwykla)tresc).Tytul, DlugoscTytulu)));
        }
    }

    /// <summary>Elementy przelewu podatkowego nie są dzielone: nowe podpole zaczyna się od słowa kluczowego, jak w przykładach banków.</summary>
    private static List<string> Podatkowy(IEnumerable<string> elementy, string opis)
    {
        var wynik = new List<string> { string.Empty };
        foreach (var e in elementy)
        {
            if (wynik[^1].Length + e.Length > DlugoscPodpola)
            {
                wynik.Add(string.Empty);
            }

            wynik[^1] += e;
        }

        if (opis.Length > 0)
        {
            wynik.Add("/TXT/" + opis);
        }

        return wynik;
    }

    private string Wiersz(PrzelewDoPliku p)
    {
        var podatek = p.Tresc is TrescPodatkowa;
        var klasa = p.Tresc switch { TrescMpp => KlasaMpp, TrescPodatkowa => "71", _ => "51" };
        string[] pola =
        [
            podatek ? TypPodatkowy : "110", p.Data.ToString("yyyyMMdd", CultureInfo.InvariantCulture), Grosze(p.Kwota), Bank(p.Nadawca.Nrb), "0", $"\"{p.Nadawca.Nrb}\"", $"\"{p.Odbiorca.Nrb}\"",
            Nadawca(p.Nadawca), Odbiorca(p.Odbiorca), "0", Bank(p.Odbiorca.Nrb), Tytul(p.Tresc), "\"\"", "\"\"", $"\"{klasa}\"", $"\"{Informacja(p)}\"",
        ];
        return string.Join(',', pola);
    }
}

/// <summary>Elixir-O w stronie kodowej 852, wg opisu iPKO biznes.</summary>
public sealed class ElixirOFormat : FormatElixirO
{
    public override string Kod => "elixir-o";

    public override int Kolejnosc => 10;

    protected override int StronaKodowa => 852;
}

/// <summary>Millennium: jak podstawowy, ale z miejscem na siedmioznakowy symbol formularza (<c>JPK-V7M</c>).</summary>
public sealed class ElixirOMillenniumFormat : FormatElixirO
{
    public override string Kod => "elixir-o-millennium";

    public override int Kolejnosc => 15;

    protected override int StronaKodowa => 852;

    protected override int DlugoscSymbolu => 7;
}

/// <summary>mBank CompanyNet: przelewy podatkowe mają typ 190; plik w Windows-1250.</summary>
public sealed class ElixirOMbankFormat : FormatElixirO
{
    public override string Kod => "elixir-o-mbank";

    public override int Kolejnosc => 20;

    protected override int StronaKodowa => 1250;

    protected override string TypPodatkowy => "190";

    protected override int DlugoscSymbolu => 7;
}

/// <summary>Alior: Windows-1250, podzielona płatność z klasą 51 i znacznikiem w ostatnim polu.</summary>
public sealed class ElixirOAliorFormat : FormatElixirO
{
    public override string Kod => "elixir-o-alior";

    public override int Kolejnosc => 30;

    protected override int StronaKodowa => 1250;

    protected override string KlasaMpp => "51";

    protected override string Informacja(PrzelewDoPliku przelew) => przelew.Tresc is TrescMpp ? "1" : "0";
}
