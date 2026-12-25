using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Wyciagi.Parsing;

/// <summary>
/// Parser SWIFT MT940 (tagi :20:, :25:, :28C:, :60F/M:, :61:, :86:, :62F/M:). Pole :86: w wariantach: ustrukturyzowane z podpolami <c>?NN</c>/<c>~NN</c>
/// (konwencja polskich banków: ?20–?25 tytuł, ?32/?33 nazwa, ?38 IBAN, ?31 rachunek), z tagami <c>/NAME/ /IBAN/ /REMI/ /EREF/</c> albo tekst swobodny.
/// Wiele wyciągów w pliku jest łączonych, jeśli dotyczą tego samego rachunku i salda są ciągłe. Źródło formatu: SWIFT MT940 (V-19 — warianty bankowe do weryfikacji).
/// </summary>
public sealed partial class Mt940StatementParser : IStatementParser
{
    public string Kod => "mt940";

    public string Nazwa => "SWIFT MT940";

    public bool WymagaProfilu => false;

    public bool CzyObsluguje(ReadOnlySpan<byte> poczatek)
    {
        var t = Encoding.ASCII.GetString(poczatek[..Math.Min(poczatek.Length, 4096)]);
        return t.Contains(":20:", StringComparison.Ordinal) && (t.Contains(":60F:", StringComparison.Ordinal) || t.Contains(":60M:", StringComparison.Ordinal) || t.Contains(":61:", StringComparison.Ordinal));
    }

    public Result<ParsedStatement> Parsuj(ReadOnlyMemory<byte> tresc, ParserOptions options)
    {
        string tekst;
        try
        {
            tekst = ParserSupport.UsunBom(new UTF8Encoding(false, true).GetString(tresc.Span));
        }
        catch (DecoderFallbackException)
        {
            tekst = Encoding.Latin1.GetString(tresc.Span);
        }

        var linie = tekst.Split('\n');
        if (linie.Length > ParserSupport.MaksLinii)
        {
            return ParserSupport.Blad($"Plik ma za dużo linii (limit {ParserSupport.MaksLinii}).");
        }

        var pola = Pola(linie);
        var transakcje = new List<ParsedTransaction>();
        var ostrz = new List<string>();
        string? rachunek = null;
        string? waluta = null;
        decimal? otwarcie = null;
        decimal? zamkniecie = null;
        var licznikWyciagow = 0;
        decimal? biegnace = null;
        BiezacaTransakcja biezaca = default;
        var maTransakcje = false;

        void ZakonczTransakcje()
        {
            if (biezaca.Dane is { } d)
            {
                var opis = ParsujOpis(biezaca.Opis);
                var saldo = biegnace is null ? (decimal?)null : biegnace + d.Kwota;
                biegnace = saldo ?? biegnace;
                transakcje.Add(d with { KontrahentNazwa = opis.Nazwa, KontrahentIban = opis.Iban, Tytul = opis.Tytul ?? d.Tytul, SaldoPo = saldo, Referencja = d.Referencja ?? opis.Referencja });
                maTransakcje = true;
            }

            biezaca = default;
        }

        foreach (var (tag, wartosc, numer) in pola)
        {
            switch (tag)
            {
                case "20":
                    ZakonczTransakcje();
                    licznikWyciagow++;
                    break;
                case "25":
                    var numerRachunku = ParserSupport.NormalizujRachunek(wartosc.Split('/').Last().Trim()) ?? ParserSupport.NormalizujRachunek(wartosc.Trim());
                    if (rachunek is not null && numerRachunku is not null && rachunek != numerRachunku)
                    {
                        return ParserSupport.Blad("Plik zawiera wyciągi różnych rachunków.");
                    }

                    rachunek ??= numerRachunku;
                    break;
                case "60F" or "60M":
                    ZakonczTransakcje();
                    var otw = Saldo(wartosc);
                    if (otw is null)
                    {
                        return ParserSupport.Blad($"linia {numer}: niepoprawne saldo początkowe");
                    }

                    if (licznikWyciagow > 1 && zamkniecie is not null && zamkniecie != otw.Value.Kwota)
                    {
                        ostrz.Add($"Saldo początkowe kolejnego wyciągu w pliku ({otw.Value.Kwota.ToString("0.00", CultureInfo.InvariantCulture)}) nie równa się saldu końcowemu poprzedniego.");
                    }

                    if (waluta is not null && waluta != otw.Value.Waluta)
                    {
                        return ParserSupport.Blad("Plik zawiera wyciągi w różnych walutach.");
                    }

                    waluta = otw.Value.Waluta;
                    otwarcie ??= otw.Value.Kwota;
                    biegnace = otw.Value.Kwota;
                    break;
                case "61":
                    ZakonczTransakcje();
                    var t = Transakcja(wartosc, numer);
                    if (t.IsFailure)
                    {
                        return t.Error;
                    }

                    biezaca = new BiezacaTransakcja(t.Value, null);
                    break;
                case "86":
                    biezaca = biezaca with { Opis = wartosc };
                    break;
                case "62F" or "62M":
                    ZakonczTransakcje();
                    var zam = Saldo(wartosc);
                    if (zam is null)
                    {
                        return ParserSupport.Blad($"linia {numer}: niepoprawne saldo końcowe");
                    }

                    zamkniecie = zam.Value.Kwota;
                    break;
                default:
                    break;
            }
        }

        ZakonczTransakcje();
        if (licznikWyciagow == 0)
        {
            return ParserSupport.Blad("Nie znaleziono wyciągu MT940 (brak tagu :20:).");
        }

        if (!maTransakcje && transakcje.Count == 0 && otwarcie is null)
        {
            return ParserSupport.Blad("Wyciąg MT940 nie zawiera transakcji ani sald.");
        }

        var daty = transakcje.Select(t => t.DataKsiegowania).ToList();
        return new ParsedStatement(
            rachunek, waluta, daty.Count == 0 ? null : daty.Min(), daty.Count == 0 ? null : daty.Max(), otwarcie, zamkniecie, transakcje, ostrz);
    }

    /// <summary>Dzieli plik na pola <c>:TAG:wartość</c> (kolejne linie bez tagu to kontynuacja). Linie koperty SWIFT (<c>{1:</c>, <c>-}</c>, <c>-</c>) są pomijane.</summary>
    private static List<(string Tag, string Wartosc, int Linia)> Pola(string[] linie)
    {
        var wynik = new List<(string, string, int)>();
        string? tag = null;
        var bufor = new StringBuilder();
        var start = 0;
        for (var i = 0; i < linie.Length; i++)
        {
            var linia = linie[i].TrimEnd('\r');
            var m = TagRegex().Match(linia);
            if (m.Success)
            {
                if (tag is not null)
                {
                    wynik.Add((tag, bufor.ToString(), start));
                }

                tag = m.Groups[1].Value;
                bufor.Clear().Append(m.Groups[2].Value);
                start = i + 1;
            }
            else if (tag is not null && (linia.StartsWith('{') || linia is "-" or "-}" || linia.StartsWith("-}", StringComparison.Ordinal)))
            {
                wynik.Add((tag, bufor.ToString(), start));
                tag = null;
                bufor.Clear();
            }
            else if (tag is not null && linia.Length > 0)
            {
                bufor.Append('\n').Append(linia);
            }
        }

        if (tag is not null)
        {
            wynik.Add((tag, bufor.ToString(), start));
        }

        return wynik;
    }

    private static (decimal Kwota, string Waluta)? Saldo(string wartosc)
    {
        var m = SaldoRegex().Match(wartosc.Trim());
        if (!m.Success || !Data6(m.Groups[2].Value, out _) || !ParserSupport.TryKwota(m.Groups[4].Value, ',', out var kwota))
        {
            return null;
        }

        return (m.Groups[1].Value == "D" ? -kwota : kwota, m.Groups[3].Value);
    }

    private static Result<ParsedTransaction> Transakcja(string wartosc, int numer)
    {
        var pierwsza = wartosc.Split('\n')[0].Trim();
        var m = Linia61Regex().Match(pierwsza);
        if (!m.Success)
        {
            return ParserSupport.Blad($"linia {numer}: niepoprawne pole :61:");
        }

        if (!Data6(m.Groups[1].Value, out var wartosciowa) || !ParserSupport.TryKwota(m.Groups[5].Value, ',', out var kwota))
        {
            return ParserSupport.Blad($"linia {numer}: niepoprawna data lub kwota w polu :61:");
        }

        DateOnly ksiegowania = wartosciowa;
        if (m.Groups[2].Success)
        {
            var mm = int.Parse(m.Groups[2].Value[..2], CultureInfo.InvariantCulture);
            var dd = int.Parse(m.Groups[2].Value[2..], CultureInfo.InvariantCulture);
            var rok = wartosciowa.Year;
            foreach (var kandydat in new[] { rok, rok + 1, rok - 1 })
            {
                if (mm is >= 1 and <= 12 && dd >= 1 && dd <= DateTime.DaysInMonth(kandydat, mm))
                {
                    var d = new DateOnly(kandydat, mm, dd);
                    if (Math.Abs(d.DayNumber - wartosciowa.DayNumber) <= 180)
                    {
                        ksiegowania = d;
                        break;
                    }
                }
            }
        }

        var znak = m.Groups[3].Value switch { "D" or "RC" => -1, _ => 1 };
        var referencja = m.Groups[7].Value.Trim();
        var bankowa = m.Groups[8].Success ? m.Groups[8].Value.Trim() : null;
        var ref2 = string.IsNullOrEmpty(bankowa) ? referencja : bankowa;
        if (string.Equals(ref2, "NONREF", StringComparison.OrdinalIgnoreCase))
        {
            ref2 = string.Empty;
        }

        return new ParsedTransaction(ksiegowania, wartosciowa, znak * kwota, null, null, null, null, ref2.Length == 0 ? null : ref2, null);
    }

    private static bool Data6(string yymmdd, out DateOnly data)
    {
        data = default;
        if (!int.TryParse(yymmdd.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var rr)
            || !int.TryParse(yymmdd.AsSpan(2, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var mm)
            || !int.TryParse(yymmdd.AsSpan(4, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var dd))
        {
            return false;
        }

        var rok = rr < 70 ? 2000 + rr : 1900 + rr;
        if (mm is < 1 or > 12 || dd < 1 || dd > DateTime.DaysInMonth(rok, mm))
        {
            return false;
        }

        data = new DateOnly(rok, mm, dd);
        return true;
    }

    private static (string? Nazwa, string? Iban, string? Tytul, string? Referencja) ParsujOpis(string? opis)
    {
        if (string.IsNullOrWhiteSpace(opis))
        {
            return default;
        }

        var jednaLinia = string.Join(string.Empty, opis.Split('\n').Select(l => l.TrimEnd()));
        var podpola = PodpolaRegex().Matches(jednaLinia);
        if (podpola.Count >= 2 && PodpolaRegex().IsMatch(jednaLinia))
        {
            // Powtórzone podpola łączymy raz na końcu: doklejanie do tekstu przy każdym rosłoby kwadratowo i plik 4 MB zająłby procesor na wiele minut.
            var slownik = podpola.GroupBy(m => m.Groups[1].Value, m => m.Groups[2].Value, StringComparer.Ordinal).ToDictionary(g => g.Key, string.Concat, StringComparer.Ordinal);

            var tytul = string.Join(' ', PodpolaTytulu.Where(slownik.ContainsKey).Select(k => slownik[k].Trim()).Where(s => s.Length > 0));
            var nazwa = string.Join(' ', PodpolaNazwy.Where(slownik.ContainsKey).Select(k => slownik[k].Trim()).Where(s => s.Length > 0));
            slownik.TryGetValue("38", out var iban38);
            slownik.TryGetValue("31", out var konto31);
            slownik.TryGetValue("30", out var bank30);
            var iban = ParserSupport.NormalizujRachunek(iban38) ?? ParserSupport.NormalizujRachunek((bank30 ?? string.Empty) + konto31) ?? ParserSupport.NormalizujRachunek(konto31);
            return (nazwa.Length == 0 ? null : nazwa, iban, tytul.Length == 0 ? null : tytul, null);
        }

        if (jednaLinia.StartsWith('/') && TagiSlashRegex().IsMatch(jednaLinia))
        {
            var slownik = new Dictionary<string, string>(StringComparer.Ordinal);
            var czesci = TagiSlashRegex().Split(jednaLinia);
            // Split z grupą zwraca na przemian: tekst, tag, tekst…
            for (var i = 1; i + 1 < czesci.Length; i += 2)
            {
                slownik[czesci[i]] = czesci[i + 1].Trim('/').Trim();
            }

            slownik.TryGetValue("NAME", out var nazwa);
            slownik.TryGetValue("IBAN", out var iban);
            if (iban is null)
            {
                slownik.TryGetValue("ACC", out iban);
            }

            slownik.TryGetValue("REMI", out var remi);
            if (remi is null)
            {
                slownik.TryGetValue("TITL", out remi);
            }

            slownik.TryGetValue("EREF", out var eref);
            return (string.IsNullOrWhiteSpace(nazwa) ? null : nazwa, ParserSupport.NormalizujRachunek(iban), string.IsNullOrWhiteSpace(remi) ? null : remi, string.IsNullOrWhiteSpace(eref) ? null : eref);
        }

        var swobodny = string.Join(' ', opis.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0));
        return (null, null, swobodny.Length == 0 ? null : swobodny, null);
    }

    private static readonly string[] PodpolaTytulu = ["20", "21", "22", "23", "24", "25", "26", "27", "28", "29"];

    private static readonly string[] PodpolaNazwy = ["32", "33"];

    private readonly record struct BiezacaTransakcja(ParsedTransaction? Dane, string? Opis);

    [GeneratedRegex(@"^:(\d{2}[A-Z]?):(.*)$")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"^([CD])(\d{6})([A-Z]{3})(\d+(?:,\d*)?)$")]
    private static partial Regex SaldoRegex();

    // :61: RRMMDD[MMDD](D|C|RD|RC)[litera funduszu]kwota N typ(3) referencja[//referencja banku]
    [GeneratedRegex(@"^(\d{6})(\d{4})?(D|C|RD|RC)([A-Z])?(\d+(?:,\d*)?)N([A-Z0-9]{3})([^/]*)(?://(.*))?$")]
    private static partial Regex Linia61Regex();

    [GeneratedRegex(@"[?~](\d{2})([^?~]*)")]
    private static partial Regex PodpolaRegex();

    [GeneratedRegex(@"/(NAME|IBAN|ACC|REMI|TITL|EREF|BENM|ORDP)/")]
    private static partial Regex TagiSlashRegex();
}
