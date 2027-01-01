using System.Globalization;
using System.Xml.Linq;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Wiersz faktury z pliku FA. <paramref name="Stawka"/> — klucz stawki programu albo <c>null</c>, gdy reguła nie zna kodu <paramref name="KodStawki"/>.</summary>
public sealed record WierszZKsef(
    int? Lp, string? Nazwa, string? Jednostka, decimal? Ilosc, decimal? CenaJednostkowa, string? KodStawki, string? Stawka, decimal? Netto, decimal? Vat, decimal? Brutto, bool StanPrzed);

/// <summary>Suma stawki z pliku FA; <paramref name="Pole"/> — pole podstawy (np. <c>P_13_1</c>).</summary>
public sealed record SumaZKsef(string Pole, string? Stawka, decimal Netto, decimal Vat);

public sealed record KorygowanaZKsef(string? Numer, DateOnly? DataWystawienia, string? NumerKsef);

/// <summary>Uwaga do odczytanego pliku: <paramref name="Kod"/> to klucz tłumaczenia <c>ksef.odczyt.*</c>.</summary>
public sealed record UwagaOdczytuFa(string Kod, IReadOnlyDictionary<string, object?>? Argumenty = null);

/// <summary>Faktura odczytana z pliku FA. Brakujące dane mają wartość <c>null</c> i uwagę — odczyt nie odrzuca faktury z powodu treści, której program nie zna.</summary>
public sealed record FakturaZKsef(
    string? Struktura, string? Rodzaj, string? Numer, DateOnly? DataWystawienia, DateOnly? DataSprzedazy, string Waluta, StronaFaktury? Sprzedawca, StronaFaktury? Nabywca,
    IReadOnlyList<WierszZKsef> Wiersze, IReadOnlyList<SumaZKsef> Sumy, decimal? BruttoRazem, DateOnly? TerminPlatnosci, string? Rachunek, bool MechanizmPodzielonejPlatnosci,
    bool MetodaKasowa, bool OdwrotneObciazenie, string? PodstawaZwolnienia, string? PrzyczynaKorekty, IReadOnlyList<KorygowanaZKsef> Korygowane, string? Uwagi,
    IReadOnlyList<UwagaOdczytuFa> UwagiOdczytu)
{
    /// <summary>Dzień zapłaty całości podany przez sprzedawcę i kod formy płatności ze struktury (TFormaPlatnosci).</summary>
    public DateOnly? DataZaplaty { get; init; }

    public string? FormaPlatnosci { get; init; }

    public bool CzyKorekta => Rodzaj?.StartsWith("KOR", StringComparison.Ordinal) == true;

    /// <summary>
    /// Dane szkicu dokumentu zakupu. Pozycje pochodzą z wierszy faktury, jeśli zgadzają się z jej sumami (podatek stawki rozdzielony na wiersze co do grosza);
    /// w pozostałych przypadkach — korekta, zaliczka, faktura końcowa, rozbieżność — powstaje po jednej pozycji na stawkę. Kategorię kosztu wybiera użytkownik.
    /// </summary>
    public Result<DokumentZakupuDane> DoZakupu(string? kategoria, string? numerKsef, DateOnly? dataWplywu)
    {
        if (DataWystawienia is not { } wystawiona)
        {
            return Error.Validation("ksef.brak_daty_wystawienia", "Plik nie zawiera poprawnej daty wystawienia (P_1).");
        }

        var pozycje = Rodzaj is "VAT" or "UPR" && ZWierszy(kategoria) is { } zWierszy ? zWierszy : ZSum(kategoria);
        // Zapłata z dniem późniejszym niż otrzymanie pliku nie mogła się jeszcze wydarzyć — wpisze ją użytkownik.
        var zaplacono = CzyKorekta || DataZaplaty > dataWplywu ? null : DataZaplaty;
        var korygowana = Korygowane.Count == 1 ? Korygowane[0] : null;
        return new DokumentZakupuDane(
            Numer, wystawiona, DataSprzedazy, dataWplywu, TerminPlatnosci, null, StronaFakturyDto.Z(Sprzedawca), pozycje, numerKsef, Waluta, Uwagi: Uwagi,
            Korekta: CzyKorekta ? new KorektaZakupuDane(null, korygowana?.Numer, korygowana?.DataWystawienia, null, PrzyczynaKorekty) : null,
            MechanizmPodzielonejPlatnosci: MechanizmPodzielonejPlatnosci, SprzedawcaKasowy: MetodaKasowa, ZaplaconoDnia: zaplacono,
            FormaZaplaty: zaplacono is null ? null : FormaPlatnosci switch { "1" => "gotowka", "2" => "karta", "6" => "przelew", _ => null });
    }

    private List<PozycjaZakupuDane>? ZWierszy(string? kategoria)
    {
        if (Wiersze.Count is 0 or > DokumentZakupu.MaksymalnaLiczbaPozycji || Wiersze.Any(w => w.StanPrzed || w.Netto is null || w.Vat is null))
        {
            return null;
        }

        var wynik = new List<PozycjaZakupuDane>(Wiersze.Count);
        foreach (var grupa in Wiersze.GroupBy(w => w.KodStawki))
        {
            var suma = Sumy.Where(s => s.Stawka is not null && s.Stawka == grupa.First().Stawka).ToList();
            if (suma.Count != 1 || Math.Abs(grupa.Sum(w => w.Netto!.Value) - suma[0].Netto) > DopuszczalnaRoznica(grupa.Count()))
            {
                return null;
            }
        }

        foreach (var suma in Sumy)
        {
            var wiersze = Wiersze.Where(w => w.Stawka == suma.Stawka).ToList();
            if (wiersze.Count == 0)
            {
                return null;
            }

            // Różnice groszowe zaokrągleń trafiają do największej pozycji — suma dokumentu ma być równa kwotom z faktury.
            var najwieksza = wiersze.MaxBy(w => Math.Abs(w.Netto!.Value))!;
            wynik.AddRange(wiersze.Select(w => new PozycjaZakupuDane(
                Skroc(w.Nazwa, DokumentZakupu.MaksymalnaDlugoscOpisu), kategoria,
                w.Netto!.Value + (ReferenceEquals(w, najwieksza) ? suma.Netto - wiersze.Sum(x => x.Netto!.Value) : 0m), w.Stawka,
                w.Vat!.Value + (ReferenceEquals(w, najwieksza) ? suma.Vat - wiersze.Sum(x => x.Vat!.Value) : 0m),
                Ilosc: w.Ilosc, Jednostka: Skroc(w.Jednostka, DokumentZakupu.MaksymalnaDlugoscJednostki), CenaJednostkowa: w.CenaJednostkowa)));
        }

        return wynik.Count == Wiersze.Count ? wynik : null;
    }

    private List<PozycjaZakupuDane> ZSum(string? kategoria)
    {
        var opis = Skroc(string.Join("; ", Wiersze.Where(w => !w.StanPrzed).Select(w => w.Nazwa).OfType<string>().Distinct(StringComparer.Ordinal)), DokumentZakupu.MaksymalnaDlugoscOpisu);
        return [.. Sumy.Select(s => new PozycjaZakupuDane(string.IsNullOrEmpty(opis) ? Numer : opis, kategoria, s.Netto, s.Stawka, s.Vat))];
    }

    private static decimal DopuszczalnaRoznica(int wierszy) => 0.01m * wierszy;

    private static string? Skroc(string? s, int maks) => s is null || s.Length <= maks ? s : s[..(maks - 1)] + "…";
}

/// <summary>
/// Odczyt faktury ze struktury FA (dowolna wersja — elementy rozpoznawane po nazwie). Treść, której program nie przenosi, trafia do uwag; plik źródłowy i tak trzeba
/// zachować w całości.
/// </summary>
public static class OdczytFa
{
    private const int MaksymalnaLiczbaUwag = 50;

    /// <summary>Pola techniczne i znaczniki braku, o których nie warto informować użytkownika.</summary>
    private static readonly HashSet<string> Pomijane = new(StringComparer.Ordinal)
    {
        "KodFormularza", "WariantFormularza", "DataWytworzeniaFa", "SystemInfo", "PrefiksPodatnika", "IDNabywcy", "UU_ID", "UU_IDZ", "P_19N", "P_22N", "P_PMarzyN",
        "NrKSeF", "NrKSeFN", "BrakID", "P_19",
    };

    /// <summary>Znaczniki tak/nie (1/2), dla których „nie” jest stanem zwykłym.</summary>
    private static readonly HashSet<string> Znaczniki = new(StringComparer.Ordinal) { "JST", "GV", "P_17", "P_23" };

    public static bool CzyFaktura(XDocument dokument)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        return dokument.Root is { Name.LocalName: "Faktura" } r && r.Elements().Any(e => e.Name.LocalName == "Fa");
    }

    public static FakturaZKsef Odczytaj(XDocument dokument, RegulaFa regula)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        ArgumentNullException.ThrowIfNull(regula);
        if (!CzyFaktura(dokument))
        {
            throw new ArgumentException("Dokument nie ma struktury FA.", nameof(dokument));
        }

        var c = new Czytnik(dokument.Root!);
        var fa = c.Element("Fa")!;
        var adnotacje = fa.Element("Adnotacje");
        var platnosc = fa.Element("Platnosc");
        var faktura = new FakturaZKsef(
            c.Element("Naglowek")?.Wezel.Elements().FirstOrDefault(e => e.Name.LocalName == "KodFormularza")?.Attribute("kodSystemowy")?.Value,
            fa.Tekst("RodzajFaktury"),
            fa.Tekst("P_2"),
            fa.Data("P_1"),
            fa.Data("P_6") ?? fa.Element("OkresFa")?.Data("P_6_Do"),
            fa.Tekst("KodWaluty") ?? Faktura.WalutaKrajowa,
            Strona(c.Element("Podmiot1")),
            Strona(c.Element("Podmiot2")),
            [.. fa.Elementy("FaWiersz").Select(w => Wiersz(w, regula))],
            Sumy(fa, regula),
            fa.Kwota("P_15"),
            platnosc?.Elementy("TerminPlatnosci").Select(t => t.Data("Termin")).OfType<DateOnly>().Order().Cast<DateOnly?>().FirstOrDefault(),
            platnosc?.Element("RachunekBankowy")?.Tekst("NrRB") ?? platnosc?.Element("RachunekBankowyFaktora")?.Tekst("NrRB"),
            adnotacje?.Tekst("P_18A") == "1",
            adnotacje?.Tekst("P_16") == "1",
            adnotacje?.Tekst("P_18") == "1",
            adnotacje?.Element("Zwolnienie") is { } z ? z.Tekst("P_19A") ?? z.Tekst("P_19B") ?? z.Tekst("P_19C") : null,
            fa.Tekst("PrzyczynaKorekty"),
            [.. fa.Elementy("DaneFaKorygowanej").Select(k => new KorygowanaZKsef(k.Tekst("NrFaKorygowanej"), k.Data("DataWystFaKorygowanej"), k.Tekst("NrKSeFFaKorygowanej")))],
            c.Element("Stopka")?.Element("Informacje")?.Tekst("StopkaFaktury"),
            [])
        {
            DataZaplaty = platnosc?.Tekst("Zaplacono") == "1" ? platnosc.Data("DataZaplaty") : null,
            FormaPlatnosci = platnosc?.Tekst("FormaPlatnosci"),
        };
        return faktura with { UwagiOdczytu = [.. UwagiDoDanych(faktura).Concat(c.Nieodczytane().Select(Nieprzeniesione)).Take(MaksymalnaLiczbaUwag)] };
    }

    private static UwagaOdczytuFa Nieprzeniesione(string sciezka) => new("nieprzeniesione", new Dictionary<string, object?> { ["element"] = sciezka });

    private static IEnumerable<UwagaOdczytuFa> UwagiDoDanych(FakturaZKsef f)
    {
        (string Pole, bool Brak)[] wymagane = [("P_2", f.Numer is null), ("P_1", f.DataWystawienia is null), ("P_15", f.BruttoRazem is null), ("Podmiot1", f.Sprzedawca is null)];
        foreach (var (pole, _) in wymagane.Where(p => p.Brak))
        {
            yield return new("brak_pola", new Dictionary<string, object?> { ["pole"] = pole });
        }

        foreach (var kod in f.Wiersze.Where(w => w.Stawka is null && w.KodStawki is not null).Select(w => w.KodStawki!).Distinct(StringComparer.Ordinal))
        {
            yield return new("nieznana_stawka", new Dictionary<string, object?> { ["stawka"] = kod });
        }

        foreach (var suma in f.Sumy.Where(s => s.Stawka is null))
        {
            yield return new("nieznana_suma", new Dictionary<string, object?> { ["pole"] = suma.Pole });
        }

        // Faktura uproszczona może nie mieć sum (art. 106e ust. 5 pkt 3) — wtedy tylko to stwierdzamy.
        if (f.Sumy.Count == 0 && f.BruttoRazem is not (null or 0m))
        {
            yield return new("brak_sum");
        }
        else if (f.BruttoRazem is { } brutto && f.Sumy.Sum(s => s.Netto + s.Vat) is var razem && Math.Abs(razem - brutto) > 0.01m * Math.Max(1, f.Sumy.Count))
        {
            yield return new("suma_rozbiezna", new Dictionary<string, object?> { ["suma"] = razem, ["naleznosc"] = brutto });
        }
    }

    private static StronaFaktury? Strona(Czytnik? podmiot)
    {
        if (podmiot?.Element("DaneIdentyfikacyjne") is not { } dane)
        {
            return null;
        }

        var adres = podmiot.Element("Adres");
        var ue = dane.Tekst("NrVatUE") is { } nr ? dane.Tekst("KodUE") + nr : null;
        return new StronaFaktury(
            dane.Tekst("Nazwa") ?? string.Empty, dane.Tekst("NIP") ?? ue ?? dane.Tekst("NrID"), adres?.Tekst("KodKraju") ?? dane.Tekst("KodKraju") ?? "PL",
            adres?.Tekst("AdresL1") ?? string.Empty, adres?.Tekst("AdresL2"));
    }

    private static WierszZKsef Wiersz(Czytnik w, RegulaFa regula)
    {
        var kod = w.Tekst("P_12");
        var stawka = regula.Stawki.FirstOrDefault(s => s.Kod == kod)?.Stawka;
        var (netto, brutto, vat) = (w.Kwota("P_11"), w.Kwota("P_11A"), w.Kwota("P_11Vat"));
        decimal? procent = stawka is null ? null : Faktura.ProcentStawki(stawka) ?? 0m;
        vat ??= procent is not { } p ? null
            : netto is { } n ? decimal.Round(n * p / 100m, 2, MidpointRounding.AwayFromZero)
            : brutto is { } b ? decimal.Round(b * p / (100m + p), 2, MidpointRounding.AwayFromZero)
            : null;
        return new WierszZKsef(
            (int?)w.Kwota("NrWierszaFa"), w.Tekst("P_7"), w.Tekst("P_8A"), w.Kwota("P_8B"), w.Kwota("P_9A") ?? w.Kwota("P_9B"), kod, stawka,
            netto ?? brutto - vat, vat, brutto ?? netto + vat, w.Tekst("StanPrzed") == "1");
    }

    private static List<SumaZKsef> Sumy(Czytnik fa, RegulaFa regula)
    {
        var wynik = new List<SumaZKsef>();
        foreach (var pole in fa.Wezel.Elements().Select(e => e.Name.LocalName).Where(n => n.StartsWith("P_13_", StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).ToList())
        {
            if (fa.Kwota(pole) is { } netto)
            {
                var podatek = "P_14_" + pole["P_13_".Length..];
                wynik.Add(new SumaZKsef(pole, regula.Stawki.FirstOrDefault(s => s.Podstawa == pole)?.Stawka, netto, fa.Kwota(podatek) ?? 0m));
                _ = fa.Kwota(podatek + "W");
            }
        }

        return wynik;
    }

    /// <summary>Odczyt po nazwach lokalnych z zapamiętaniem przeczytanych elementów — reszta trafia do uwag.</summary>
    private sealed class Czytnik(XElement wezel, HashSet<XElement>? odczytane = null)
    {
        private readonly HashSet<XElement> _odczytane = odczytane ?? [];

        public XElement Wezel => wezel;

        public Czytnik? Element(string nazwa) => Znajdz(nazwa) is { } e ? new Czytnik(e, _odczytane) : null;

        public IEnumerable<Czytnik> Elementy(string nazwa) => wezel.Elements().Where(e => e.Name.LocalName == nazwa).Select(e => new Czytnik(e, _odczytane));

        public string? Tekst(string nazwa)
        {
            if (Znajdz(nazwa) is not { } e)
            {
                return null;
            }

            _odczytane.Add(e);
            return e.Value.Trim() is { Length: > 0 } t ? t : null;
        }

        public DateOnly? Data(string nazwa) =>
            Tekst(nazwa) is { Length: >= 10 } t && DateOnly.TryParseExact(t[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

        public decimal? Kwota(string nazwa) =>
            decimal.TryParse(Tekst(nazwa), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var k)
                && Math.Abs(k) <= 1_000_000_000_000_000_000m
                ? k
                : null;

        /// <summary>Najwyżej położone elementy, z których nie odczytano żadnej wartości, jako ścieżki od elementu głównego (bez powtórzeń).</summary>
        public IEnumerable<string> Nieodczytane() => Zbierz(wezel, string.Empty).Distinct(StringComparer.Ordinal);

        private IEnumerable<string> Zbierz(XElement e, string sciezka)
        {
            foreach (var dziecko in e.Elements())
            {
                var nazwa = dziecko.Name.LocalName;
                if (_odczytane.Contains(dziecko) || Nieistotny(dziecko))
                {
                    continue;
                }

                if (!dziecko.HasElements || !dziecko.Descendants().Any(_odczytane.Contains))
                {
                    if (!dziecko.HasElements || !dziecko.Descendants().Where(d => !d.HasElements).All(Nieistotny))
                    {
                        yield return sciezka + nazwa;
                    }
                }
                else
                {
                    foreach (var s in Zbierz(dziecko, sciezka + nazwa + "/"))
                    {
                        yield return s;
                    }
                }
            }
        }

        private static bool Nieistotny(XElement e) =>
            Pomijane.Contains(e.Name.LocalName) || (Znaczniki.Contains(e.Name.LocalName) && e.Value.Trim() == "2") || (!e.HasElements && string.IsNullOrWhiteSpace(e.Value));

        private XElement? Znajdz(string nazwa) => wezel.Elements().FirstOrDefault(e => e.Name.LocalName == nazwa);
    }
}
