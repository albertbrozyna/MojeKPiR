using System.Globalization;
using System.Text.RegularExpressions;

namespace MojeKpir.Application.Ocr.Extractors;

/// <summary>
/// Ekstraktor regułowy dla polskich faktur (heurystyki na tekście z pozycjami). Zwraca wyłącznie propozycje z oceną pewności; nic nie jest zgadywane ponad to,
/// co wynika z tekstu (brak pola = brak wartości). NIP weryfikowany sumą kontrolną (<c>Nip</c>), IBAN sumą mod 97 (<c>Iban</c>). Wszystkie wyrażenia mają limit czasu
/// (tekst pochodzi z niezaufanego pliku).
/// </summary>
public sealed partial class ReguliPlExtractor : IDocumentExtractor
{
    public const string KodEkstraktora = "reguly-pl";

    private static readonly string[] FormyPrawne = ["sp. z o.o.", "sp z o.o.", "s.a.", "sp.j.", "sp. j.", "s.c.", "sp. k.", "sp.k.", "spółka", "przedsiębiorstwo", "p.p.h.u.", "phu"];

    public string Kod => KodEkstraktora;

    public int Priorytet => 100;

    public Task<IReadOnlyDictionary<string, PoleSzkicu>> WyodrebnijAsync(TekstDokumentu tekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tekst);
        var pola = new Dictionary<string, PoleSzkicu>(StringComparer.Ordinal);
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            WyodrebnijStrony(tekst.Linie, pola);
            var wiersze = tekst.Wiersze;
            WyodrebnijNumerIDate(wiersze, pola);
            WyodrebnijKwotyIWalute(wiersze, pola);
            WyodrebnijIban(wiersze, pola);
        }
        catch (RegexMatchTimeoutException)
        {
            // niezaufany tekst: przerwany ekstraktor zwraca to, co zdążył (częściowy szkic)
        }

        return Task.FromResult<IReadOnlyDictionary<string, PoleSzkicu>>(pola);
    }

    private static PoleSzkicu Pole(string wartosc, decimal pewnosc, LiniaOcr linia) =>
        new(wartosc, pewnosc, linia.Region, Parsowanie.Fragment(linia.Tekst), KodEkstraktora);

    private static void Ustaw(Dictionary<string, PoleSzkicu> pola, string klucz, PoleSzkicu pole)
    {
        if (!pola.TryGetValue(klucz, out var obecne) || pole.Pewnosc > obecne.Pewnosc)
        {
            pola[klucz] = pole;
        }
    }

    // ---------- Sprzedawca / nabywca: nazwy i NIP ----------

    private enum Rola
    {
        Sprzedawca,
        Nabywca,
    }

    private sealed record Etykieta(Rola Rola, int Indeks, LiniaOcr Linia);

    [GeneratedRegex(@"\b(?:sprzedawca|dostawca|wystawca)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex SprzedawcaRegex();

    [GeneratedRegex(@"\b(?:nabywca|odbiorca|płatnik|platnik)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NabywcaRegex();

    [GeneratedRegex(@"\bNIP\b[^0-9A-Za-z]{0,6}(?:PL\s?)?(?<nip>[0-9][0-9\- ]{8,16}[0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NipRegex();

    private static void WyodrebnijStrony(IReadOnlyList<LiniaOcr> linie, Dictionary<string, PoleSzkicu> pola)
    {
        var etykiety = new List<Etykieta>();
        for (var i = 0; i < linie.Count; i++)
        {
            var s = SprzedawcaRegex().IsMatch(linie[i].Tekst);
            var n = NabywcaRegex().IsMatch(linie[i].Tekst);
            if (s && !n)
            {
                etykiety.Add(new Etykieta(Rola.Sprzedawca, i, linie[i]));
            }
            else if (n && !s)
            {
                etykiety.Add(new Etykieta(Rola.Nabywca, i, linie[i]));
            }
        }

        var nazwyZnalezione = new HashSet<Rola>();
        var nipy = new List<(string Wartosc, bool Poprawny, LiniaOcr Linia, Rola? Rola)>();
        for (var i = 0; i < linie.Count; i++)
        {
            var linia = linie[i];
            var etykieta = etykiety.FirstOrDefault(e => e.Indeks == i);
            if (etykieta is not null && NazwaZLinii(linia.Tekst, etykieta.Rola) is { } inline && nazwyZnalezione.Add(etykieta.Rola))
            {
                Ustaw(pola, NazwaPola(etykieta.Rola), Pole(inline, PewnoscNazwy(inline, true), linia));
            }
            else if (etykieta is null && PrzypiszRole(etykiety, i, linia) is { } rola && NazwaWygladaPoprawnie(linia.Tekst) && nazwyZnalezione.Add(rola))
            {
                Ustaw(pola, NazwaPola(rola), Pole(linia.Tekst.Trim(), PewnoscNazwy(linia.Tekst, false), linia));
            }

            foreach (Match m in NipRegex().Matches(linia.Tekst))
            {
                var cyfry = new string(m.Groups["nip"].Value.Where(char.IsAsciiDigit).ToArray());
                var poprawny = Parsowanie.NipPoprawny(cyfry, out var nip);
                Rola? rolaNip = RolaPrzedDopasowaniem(linia.Tekst, m.Index) ?? PrzypiszRole(etykiety, i, linia, dopuscTaSamaLinie: true);
                nipy.Add((poprawny ? nip : cyfry, poprawny, linia, rolaNip));
            }
        }

        // NIP bez wskazanej roli: pierwszy = sprzedawca, drugi = nabywca (niższa pewność).
        var nieprzypisane = nipy.Where(x => x.Rola is null).ToList();
        for (var k = 0; k < nipy.Count; k++)
        {
            var (wartosc, poprawny, linia, rola) = nipy[k];
            var przez = rola is not null;
            var wybrana = rola ?? (nieprzypisane.IndexOf(nipy[k]) == 0 ? Rola.Sprzedawca : Rola.Nabywca);
            var pewnosc = poprawny ? (przez ? 0.95m : 0.6m) : 0.2m;
            Ustaw(pola, NipPola(wybrana), Pole(wartosc, pewnosc, linia));
        }
    }

    private static string NazwaPola(Rola r) => r == Rola.Sprzedawca ? PolaSzkicu.SprzedawcaNazwa : PolaSzkicu.NabywcaNazwa;

    private static string NipPola(Rola r) => r == Rola.Sprzedawca ? PolaSzkicu.SprzedawcaNip : PolaSzkicu.NabywcaNip;

    private static Rola? RolaPrzedDopasowaniem(string tekst, int indeks)
    {
        var przed = tekst[..indeks];
        var s = SprzedawcaRegex().Matches(przed).LastOrDefault()?.Index ?? -1;
        var n = NabywcaRegex().Matches(przed).LastOrDefault()?.Index ?? -1;
        return s < 0 && n < 0 ? null : s > n ? Rola.Sprzedawca : Rola.Nabywca;
    }

    /// <summary>Etykieta „najbliżej” linii: bliskość w pionie (do 5 linii wstecz, ta sama strona) i w poziomie (układ dwukolumnowy).</summary>
    private static Rola? PrzypiszRole(List<Etykieta> etykiety, int indeks, LiniaOcr linia, bool dopuscTaSamaLinie = false)
    {
        Etykieta? najlepsza = null;
        var najlepszyWynik = decimal.MaxValue;
        foreach (var e in etykiety)
        {
            var odleglosc = indeks - e.Indeks;
            if (odleglosc < (dopuscTaSamaLinie ? 0 : 1) || odleglosc > 5 || e.Linia.Region.Strona != linia.Region.Strona)
            {
                continue;
            }

            var poziomo = Math.Abs(e.Linia.Region.X - linia.Region.X);
            var wynik = (poziomo * 10m) + (odleglosc * 0.3m);
            if (poziomo <= 0.25m && wynik < najlepszyWynik)
            {
                najlepszyWynik = wynik;
                najlepsza = e;
            }
        }

        return najlepsza?.Rola;
    }

    private static string? NazwaZLinii(string tekst, Rola rola)
    {
        var dopasowanie = (rola == Rola.Sprzedawca ? SprzedawcaRegex() : NabywcaRegex()).Match(tekst);
        var reszta = tekst[(dopasowanie.Index + dopasowanie.Length)..].TrimStart(' ', ':', '-', '\t');
        return NazwaWygladaPoprawnie(reszta) ? reszta.Trim() : null;
    }

    [GeneratedRegex(@"^(?:NIP|REGON|KRS|BDO|tel|e-?mail|ul\.|al\.|pl\.|os\.|konto|bank|IBAN|www|\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NieNazwaRegex();

    private static bool NazwaWygladaPoprawnie(string tekst)
    {
        var t = tekst.Trim();
        return t.Length is >= 3 and <= 200 && t.Count(char.IsLetter) >= 3 && !NieNazwaRegex().IsMatch(t) && !t.Contains('@', StringComparison.Ordinal);
    }

    private static decimal PewnoscNazwy(string nazwa, bool wLinii) =>
        FormyPrawne.Any(f => nazwa.Contains(f, StringComparison.OrdinalIgnoreCase)) ? 0.8m : wLinii ? 0.65m : 0.55m;

    // ---------- Numer i data ----------

    [GeneratedRegex(@"faktur[ay]\s+(?:vat\s+|koryguj[aą]ca\s+|pro\s*forma\s+)?(?:(?:nr|numer|no)\.?\s*:?\s*)?(?<nr>[A-Za-z0-9][A-Za-z0-9/\-.]{0,38}[A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NumerPoSlowieFakturaRegex();

    [GeneratedRegex(@"\bnumer\s+faktury\s*:?\s*(?<nr>[A-Za-z0-9][A-Za-z0-9/\-.]{0,38}[A-Za-z0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NumerFakturyRegex();

    [GeneratedRegex(@"^(?<nr>(?:FV|FA|FVS|F)[ /\-]?\d[A-Za-z0-9/\-.]{1,30})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NumerSamodzielnyRegex();

    [GeneratedRegex(@"(?:data\s+wystawienia|wystawiono|data\s+faktury|data\s+wyst\.)\s*:?\s*(?<d>\d{4}[-./]\d{1,2}[-./]\d{1,2}|\d{1,2}[-./]\d{1,2}[-./]\d{4})?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex DataWystawieniaRegex();

    [GeneratedRegex(@"(?<![\d])(?<d>\d{4}[-./]\d{1,2}[-./]\d{1,2}|\d{1,2}[-./]\d{1,2}[-./]\d{4})(?![\d])", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex DataRegex();

    private static readonly HashSet<string> SlowaNieNumery = new(StringComparer.OrdinalIgnoreCase) { "vat", "nr", "numer", "korygujaca", "proforma" };

    private static void WyodrebnijNumerIDate(IReadOnlyList<LiniaOcr> linie, Dictionary<string, PoleSzkicu> pola)
    {
        for (var i = 0; i < linie.Count; i++)
        {
            var linia = linie[i];
            foreach (var (regex, pewnosc) in new[] { (NumerFakturyRegex(), 0.9m), (NumerPoSlowieFakturaRegex(), 0.8m) })
            {
                var m = regex.Match(linia.Tekst);
                if (m.Success && m.Groups["nr"].Value is var nr && nr.Any(char.IsAsciiDigit) && !SlowaNieNumery.Contains(nr))
                {
                    Ustaw(pola, PolaSzkicu.NumerFaktury, Pole(nr, pewnosc, linia));
                    break;
                }
            }

            if (NumerSamodzielnyRegex().Match(linia.Tekst.Trim()) is { Success: true } sam)
            {
                Ustaw(pola, PolaSzkicu.NumerFaktury, Pole(sam.Groups["nr"].Value, 0.6m, linia));
            }

            var d = DataWystawieniaRegex().Match(linia.Tekst);
            if (d.Success)
            {
                var wartosc = d.Groups["d"].Success ? d.Groups["d"].Value : null;
                var zrodlo = linia;
                if (wartosc is null && i + 1 < linie.Count && DataRegex().Match(linie[i + 1].Tekst) is { Success: true } nastepna)
                {
                    wartosc = nastepna.Groups["d"].Value;
                    zrodlo = linie[i + 1];
                }

                if (wartosc is not null && ParsujDate(wartosc) is { } iso)
                {
                    Ustaw(pola, PolaSzkicu.DataWystawienia, Pole(iso, 0.9m, zrodlo));
                }
            }
        }

        if (!pola.ContainsKey(PolaSzkicu.DataWystawienia))
        {
            foreach (var linia in linie)
            {
                if (DataRegex().Match(linia.Tekst) is { Success: true } m && ParsujDate(m.Groups["d"].Value) is { } iso)
                {
                    pola[PolaSzkicu.DataWystawienia] = Pole(iso, 0.35m, linia);
                    break;
                }
            }
        }
    }

    private static string? ParsujDate(string tekst)
    {
        var czesci = tekst.Split(['-', '.', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (czesci.Length != 3 || !czesci.All(c => int.TryParse(c, NumberStyles.None, CultureInfo.InvariantCulture, out _)))
        {
            return null;
        }

        var a = int.Parse(czesci[0], CultureInfo.InvariantCulture);
        var b = int.Parse(czesci[1], CultureInfo.InvariantCulture);
        var c = int.Parse(czesci[2], CultureInfo.InvariantCulture);
        return czesci[0].Length == 4 ? Parsowanie.NormalizujDate(a, b, c) : Parsowanie.NormalizujDate(c, b, a);
    }

    // ---------- Kwoty i waluta ----------

    [GeneratedRegex(@"do\s+zap[łl]aty|nale[żz]no[śs][ćc]|razem\s+brutto|suma\s+brutto|warto[śs][ćc]\s+brutto|\bbrutto\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex BruttoRegex();

    [GeneratedRegex(@"razem\s+netto|suma\s+netto|warto[śs][ćc]\s+netto|\bnetto\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex NettoRegex();

    [GeneratedRegex(@"kwota\s+vat|podatek\s+vat|warto[śs][ćc]\s+vat|razem\s+vat|suma\s+vat|\bvat\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex VatRegex();

    [GeneratedRegex(@"^\s*(?:razem|suma|og[óo][łl]em)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex RazemRegex();

    [GeneratedRegex(@"\b(?<w>PLN|EUR|USD|GBP|CHF|CZK)\b", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex WalutaKodRegex();

    [GeneratedRegex(@"(?<![\p{L}])(?:zł|zl)(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex WalutaZlotyRegex();

    private sealed record Kandydat(decimal Kwota, decimal Pewnosc, LiniaOcr Linia);

    private static void WyodrebnijKwotyIWalute(IReadOnlyList<LiniaOcr> linie, Dictionary<string, PoleSzkicu> pola)
    {
        var kandydaci = new Dictionary<string, List<Kandydat>>(StringComparer.Ordinal)
        {
            [PolaSzkicu.Netto] = [],
            [PolaSzkicu.Vat] = [],
            [PolaSzkicu.Brutto] = [],
        };

        for (var i = 0; i < linie.Count; i++)
        {
            var linia = linie[i];
            var kwoty = Parsowanie.Kwoty(linia.Tekst);
            var slowa = Slowa(linia.Tekst);

            if (slowa.Count == 0 && kwoty.Count >= 3 && RazemRegex().IsMatch(linia.Tekst))
            {
                Dodaj(kandydaci, PolaSzkicu.Netto, kwoty[^3], 0.7m, linia);
                Dodaj(kandydaci, PolaSzkicu.Vat, kwoty[^2], 0.7m, linia);
                Dodaj(kandydaci, PolaSzkicu.Brutto, kwoty[^1], 0.7m, linia);
                continue;
            }

            if (slowa.Count == 0)
            {
                continue;
            }

            IReadOnlyList<decimal> wartosci = kwoty;
            var zrodlo = linia;
            var pewnoscBazowa = 0.75m;
            if (kwoty.Count == 0 && i + 1 < linie.Count && Slowa(linie[i + 1].Tekst).Count == 0)
            {
                wartosci = Parsowanie.Kwoty(linie[i + 1].Tekst);
                zrodlo = linie[i + 1];
                pewnoscBazowa = 0.6m;
            }

            if (wartosci.Count == slowa.Count)
            {
                for (var k = 0; k < slowa.Count; k++)
                {
                    Dodaj(kandydaci, slowa[k], wartosci[k], pewnoscBazowa, zrodlo);
                }
            }
            else if (slowa.Count == 1 && wartosci.Count > 0)
            {
                Dodaj(kandydaci, slowa[0], wartosci[^1], pewnoscBazowa - 0.05m, zrodlo);
            }
        }

        foreach (var (klucz, lista) in kandydaci)
        {
            if (lista.Count > 0)
            {
                var najlepszy = lista.OrderByDescending(k => k.Kwota).ThenByDescending(k => k.Pewnosc).First();
                pola[klucz] = Pole(Parsowanie.FormatujKwote(najlepszy.Kwota), najlepszy.Pewnosc, najlepszy.Linia);
            }
        }

        foreach (var linia in linie)
        {
            if (WalutaKodRegex().Match(linia.Tekst) is { Success: true } kod)
            {
                pola[PolaSzkicu.Waluta] = Pole(kod.Groups["w"].Value, 0.85m, linia);
                return;
            }
        }

        foreach (var linia in linie)
        {
            if (WalutaZlotyRegex().IsMatch(linia.Tekst))
            {
                pola[PolaSzkicu.Waluta] = Pole("PLN", 0.7m, linia);
                return;
            }
        }
    }

    private static void Dodaj(Dictionary<string, List<Kandydat>> kandydaci, string pole, decimal kwota, decimal pewnosc, LiniaOcr linia)
    {
        if (kwota >= 0)
        {
            kandydaci[pole].Add(new Kandydat(kwota, pewnosc, linia));
        }
    }

    /// <summary>Kolejność słów kluczowych kwot w linii (nagłówek tabeli „Netto VAT Brutto” → trzy pola); „Faktura VAT” nie jest słowem kluczowym kwoty VAT.</summary>
    private static List<string> Slowa(string tekst)
    {
        var znalezione = new List<(int Indeks, string Pole)>();
        foreach (Match m in NettoRegex().Matches(tekst))
        {
            znalezione.Add((m.Index, PolaSzkicu.Netto));
        }

        foreach (Match m in BruttoRegex().Matches(tekst))
        {
            znalezione.Add((m.Index, PolaSzkicu.Brutto));
        }

        if (!tekst.Contains("faktur", StringComparison.OrdinalIgnoreCase) && !tekst.Contains("NIP", StringComparison.Ordinal))
        {
            foreach (Match m in VatRegex().Matches(tekst))
            {
                znalezione.Add((m.Index, PolaSzkicu.Vat));
            }
        }

        // „wartość netto” może być dopasowana jako „netto”; usuń duplikaty w obrębie tego samego pola blisko siebie.
        var wynik = new List<string>();
        foreach (var (_, pole) in znalezione.OrderBy(z => z.Indeks))
        {
            if (wynik.Count == 0 || wynik[^1] != pole)
            {
                wynik.Add(pole);
            }
        }

        return wynik;
    }

    // ---------- IBAN ----------

    [GeneratedRegex(@"(?<![A-Za-z0-9])(?:PL\s?)?\d{2}(?:\s?\d{4}){6}(?!\d)", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex IbanPlRegex();

    [GeneratedRegex(@"\b[A-Z]{2}\d{2}(?:\s?[A-Z0-9]{4}){2,7}(?:\s?[A-Z0-9]{1,4})?\b", RegexOptions.CultureInvariant, 2000)]
    private static partial Regex IbanObcyRegex();

    [GeneratedRegex(@"konto|rachunek|iban|przelew|bank", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 2000)]
    private static partial Regex KontekstKontaRegex();

    private static void WyodrebnijIban(IReadOnlyList<LiniaOcr> linie, Dictionary<string, PoleSzkicu> pola)
    {
        foreach (var linia in linie)
        {
            var kontekst = KontekstKontaRegex().IsMatch(linia.Tekst);
            foreach (var regex in new[] { IbanPlRegex(), IbanObcyRegex() })
            {
                foreach (Match m in regex.Matches(linia.Tekst))
                {
                    if (Parsowanie.IbanPoprawny(m.Value, out var iban) && (kontekst || iban.StartsWith("PL", StringComparison.Ordinal)))
                    {
                        Ustaw(pola, PolaSzkicu.Iban, Pole(iban, kontekst ? 0.9m : 0.6m, linia));
                    }
                }
            }
        }
    }
}
