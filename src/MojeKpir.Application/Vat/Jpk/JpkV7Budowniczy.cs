using System.Globalization;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Jpk;

/// <summary>Dane deklaracji: kwoty zatwierdzonego rozliczenia, kwartał (tylko JPK_V7K) i uzasadnienie korekty.</summary>
public sealed record DeklaracjaV7(KwotyRozliczeniaVat Kwoty, int? Kwartal, string? UzasadnienieKorekty);

/// <summary><paramref name="Zapisy"/> — ewidencja jednego miesiąca; <c>null</c> — plik bez części ewidencyjnej. <paramref name="Deklaracja"/> — <c>null</c>, gdy plik jej nie zawiera.</summary>
public sealed record WejscieJpkV7(
    RegulaJpkV7 Regula, RodzajOkresu Rozliczanie, DateOnly Miesiac, byte CelZlozenia, string Nip, string Email, string? Telefon, PodatnikJpk Podatnik,
    IReadOnlyList<ZapisVat>? Zapisy, DeklaracjaV7? Deklaracja, DateTimeOffset Teraz);

/// <summary>Czysty budowniczy XML struktur JPK_V7M (3) i JPK_V7K (3); wszystkie oznaczenia, mapowania i identyfikatory pochodzą z reguły <c>vat.jpk_v7</c>.</summary>
public static class JpkV7Budowniczy
{
    public const string PrzestrzenTypow = "http://crd.gov.pl/xml/schematy/dziedzinowe/mf/2022/09/13/eD/DefinicjeTypy/";

    private const string NazwaSystemu = "MojeKPiR";
    private const string Brak = "BRAK";
    private static readonly XNamespace Etd = PrzestrzenTypow;

    public static Result<WynikGeneracjiJpk> Zbuduj(WejscieJpkV7 w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var pola = w.Regula.Stawki.ToDictionary(s => s.Stawka, StringComparer.Ordinal);
        var stawki = (w.Zapisy ?? []).Where(z => z.Rejestr == RejestrVat.Sprzedaz).SelectMany(z => z.Stawki).Select(s => s.Stawka)
            .Concat(w.Deklaracja?.Kwoty.Stawki.Select(s => s.Stawka) ?? []);
        if (stawki.FirstOrDefault(s => !pola.ContainsKey(s)) is { } nieznana)
        {
            return Error.BusinessRule("vat.jpk_brak_mapowania", $"Stawka „{nieznana}” nie ma przypisanego pola w strukturze JPK_V7.").WithArgs(("stawka", nieznana));
        }

        var odmiana = w.Rozliczanie == RodzajOkresu.Miesiac ? w.Regula.Miesieczny : w.Regula.Kwartalny;
        XNamespace ns = odmiana.PrzestrzenNazw;
        var korzen = new XElement(ns + "JPK", new XAttribute(XNamespace.Xmlns + "etd", PrzestrzenTypow), Naglowek(ns, w, odmiana), Podmiot(ns, w));
        if (w.Deklaracja is { } deklaracja)
        {
            var element = Deklaracja(ns, w.Regula, odmiana, deklaracja, pola);
            if (element.IsFailure)
            {
                return element.Error;
            }

            korzen.Add(element.Value);
        }

        var sprzedaz = (w.Zapisy ?? []).Where(z => z.Rejestr == RejestrVat.Sprzedaz).ToList();
        var zakupy = (w.Zapisy ?? []).Where(z => z.Rejestr == RejestrVat.Zakup).ToList();
        if (w.Zapisy is not null)
        {
            korzen.Add(new XElement(
                ns + "Ewidencja",
                sprzedaz.Select((z, i) => Sprzedaz(ns, w.Regula, z, i + 1, pola)),
                new XElement(
                    ns + "SprzedazCtrl", new XElement(ns + "LiczbaWierszySprzedazy", Liczba(sprzedaz.Count)),
                    new XElement(ns + "PodatekNalezny", Grosze(sprzedaz.Sum(z => z.VatRazem)))),
                zakupy.Select((z, i) => Zakup(ns, w.Regula, z, i + 1)),
                new XElement(
                    ns + "ZakupCtrl", new XElement(ns + "LiczbaWierszyZakupow", Liczba(zakupy.Count)),
                    new XElement(ns + "PodatekNaliczony", Grosze(zakupy.Sum(z => z.KwotaPodatku))))));
        }

        var tresc = new XDeclaration("1.0", "UTF-8", null) + "\n" + korzen;
        return new WynikGeneracjiJpk(odmiana.KodSystemowy, tresc.ReplaceLineEndings("\n"), sprzedaz.Count + zakupy.Count, sprzedaz.Sum(z => z.NettoRazem), []);
    }

    private static XElement Naglowek(XNamespace ns, WejscieJpkV7 w, OdmianaJpkV7 odmiana) => new(
        ns + "Naglowek",
        new XElement(ns + "KodFormularza", new XAttribute("kodSystemowy", odmiana.KodSystemowy), new XAttribute("wersjaSchemy", w.Regula.WersjaSchemy), w.Regula.KodFormularza),
        new XElement(ns + "WariantFormularza", Liczba(w.Regula.Wariant)),
        new XElement(ns + "DataWytworzeniaJPK", w.Teraz.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
        new XElement(ns + "NazwaSystemu", NazwaSystemu),
        new XElement(ns + "CelZlozenia", new XAttribute("poz", "P_7"), Liczba(w.CelZlozenia)),
        new XElement(ns + "KodUrzedu", w.Podatnik.KodUrzedu),
        new XElement(ns + "Rok", Liczba(w.Miesiac.Year)),
        new XElement(ns + "Miesiac", Liczba(w.Miesiac.Month)));

    private static XElement Podmiot(XNamespace ns, WejscieJpkV7 w) => new(
        ns + "Podmiot1",
        new XAttribute("rola", "Podatnik"),
        new XElement(
            ns + "OsobaFizyczna",
            new XElement(Etd + "NIP", w.Nip),
            new XElement(Etd + "ImiePierwsze", w.Podatnik.ImiePierwsze),
            new XElement(Etd + "Nazwisko", w.Podatnik.Nazwisko),
            new XElement(Etd + "DataUrodzenia", Data(w.Podatnik.DataUrodzenia)),
            new XElement(ns + "Email", w.Email),
            w.Telefon is null ? null : new XElement(ns + "Telefon", w.Telefon)));

    private static Result<XElement> Deklaracja(XNamespace ns, RegulaJpkV7 regula, OdmianaJpkV7 odmiana, DeklaracjaV7 d, Dictionary<string, StawkaJpkV7> pola)
    {
        var k = d.Kwoty;
        var kwoty = new SortedDictionary<int, decimal>();
        foreach (var s in k.Stawki)
        {
            Dodaj(kwoty, pola[s.Stawka], s.Podstawa, s.Podatek);
        }

        var p = new List<XElement>(kwoty.Select(x => P(ns, $"P_{x.Key}", x.Value)))
        {
            P(ns, "P_37", k.Stawki.Sum(s => s.Podstawa)),
            P(ns, "P_38", k.VatNalezny),
        };
        void Opcjonalnie(string pole, decimal kwota)
        {
            if (kwota != 0m)
            {
                p.Add(P(ns, pole, kwota));
            }
        }

        Opcjonalnie("P_39", k.ZPrzeniesienia);
        var zakupy = k.Zakupy ?? new ZakupyRozliczeniaVat(0m, 0m, 0m, k.VatNaliczony);
        if (zakupy.NettoSrodkiTrwale != 0m || zakupy.VatSrodkiTrwale != 0m)
        {
            p.Add(P(ns, "P_40", zakupy.NettoSrodkiTrwale));
            p.Add(P(ns, "P_41", zakupy.VatSrodkiTrwale));
        }

        if (zakupy.NettoPozostale != 0m || zakupy.VatPozostale != 0m)
        {
            p.Add(P(ns, "P_42", zakupy.NettoPozostale));
            p.Add(P(ns, "P_43", zakupy.VatPozostale));
        }

        Opcjonalnie("P_44", zakupy.KorektaSrodkiTrwale);
        Opcjonalnie("P_45", zakupy.KorektaPozostale);
        Opcjonalnie("P_48", k.VatNaliczony + k.ZPrzeniesienia);
        p.Add(P(ns, "P_51", k.DoWplaty));
        Opcjonalnie("P_53", k.Nadwyzka);
        if (k.DoZwrotu > 0m)
        {
            if (k.TerminZwrotu is null || !regula.TerminyZwrotu.TryGetValue(k.TerminZwrotu, out var poleTerminu))
            {
                return Error.BusinessRule("vat.jpk_brak_terminu", "Termin zwrotu nie ma przypisanego pola w strukturze JPK_V7.").WithArgs(("termin", k.TerminZwrotu ?? "—"));
            }

            p.Add(P(ns, "P_54", k.DoZwrotu));
            p.Add(P(ns, poleTerminu, 1m));
        }

        Opcjonalnie("P_62", k.DoPrzeniesienia);
        if (!string.IsNullOrWhiteSpace(d.UzasadnienieKorekty))
        {
            p.Add(new XElement(ns + "P_ORDZU", Tekst(d.UzasadnienieKorekty)));
        }

        return new XElement(
            ns + "Deklaracja",
            new XElement(
                ns + "Naglowek",
                new XElement(
                    ns + "KodFormularzaDekl", new XAttribute("kodSystemowy", odmiana.KodSystemowyDeklaracji), new XAttribute("kodPodatku", "VAT"),
                    new XAttribute("rodzajZobowiazania", "Z"), new XAttribute("wersjaSchemy", regula.WersjaSchemy), odmiana.KodDeklaracji),
                new XElement(ns + "WariantFormularzaDekl", Liczba(odmiana.WariantDeklaracji)),
                d.Kwartal is { } q ? new XElement(ns + "Kwartal", Liczba(q)) : null),
            new XElement(ns + "PozycjeSzczegolowe", p),
            new XElement(ns + "Pouczenia", "1"));
    }

    private static XElement Sprzedaz(XNamespace ns, RegulaJpkV7 regula, ZapisVat z, int lp, Dictionary<string, StawkaJpkV7> pola)
    {
        var kwoty = new SortedDictionary<int, decimal>();
        foreach (var s in z.Stawki)
        {
            Dodaj(kwoty, pola[s.Stawka], s.Netto, s.Vat);
        }

        return new XElement(
            ns + "SprzedazWiersz",
            new XElement(ns + "LpSprzedazy", Liczba(lp)),
            Kontrahent(ns, z, "NrKontrahenta", "NazwaKontrahenta"),
            new XElement(ns + "DowodSprzedazy", Tekst(z.Numer)),
            new XElement(ns + "DataWystawienia", Data(z.DataWystawienia)),
            z.DataOperacji is { } sprzedaz && sprzedaz != z.DataWystawienia ? new XElement(ns + "DataSprzedazy", Data(sprzedaz)) : null,
            Dowod(ns, regula, z),
            z.Oznaczenia.TypDokumentu is { } typ ? new XElement(ns + "TypDokumentu", typ) : null,
            regula.Kody.Where(z.Oznaczenia.Kody.Contains).Select(kod => new XElement(ns + kod, "1")),
            kwoty.Select(x => new XElement(ns + $"K_{x.Key}", Grosze(x.Value))));
    }

    private static XElement Zakup(XNamespace ns, RegulaJpkV7 regula, ZapisVat z, int lp)
    {
        IEnumerable<XElement> Para(bool srodkiTrwale, string netto, string podatek)
        {
            var s = z.Stawki.Where(x => x.SrodkiTrwale == srodkiTrwale && !x.Korekta).ToList();
            return s.Count == 0 ? [] : [new XElement(ns + netto, Grosze(s.Sum(x => x.Netto))), new XElement(ns + podatek, Grosze(s.Sum(x => x.Odliczenie)))];
        }

        XElement? Korekta(bool srodkiTrwale, string pole)
        {
            var s = z.Stawki.Where(x => x.SrodkiTrwale == srodkiTrwale && x.Korekta).ToList();
            return s.Count == 0 ? null : new XElement(ns + pole, Grosze(s.Sum(x => x.Odliczenie)));
        }

        return new XElement(
            ns + "ZakupWiersz",
            new XElement(ns + "LpZakupu", Liczba(lp)),
            Kontrahent(ns, z, "NrDostawcy", "NazwaDostawcy"),
            new XElement(ns + "DowodZakupu", Tekst(z.Numer)),
            new XElement(ns + "DataZakupu", Data(z.DataWystawienia)),
            z.DataOperacji is { } wplyw && wplyw != z.DataWystawienia ? new XElement(ns + "DataWplywu", Data(wplyw)) : null,
            Dowod(ns, regula, z),
            z.Oznaczenia.TypDokumentu is { } typ ? new XElement(ns + "DokumentZakupu", typ) : null,
            Para(true, "K_40", "K_41"),
            Para(false, "K_42", "K_43"),
            Korekta(true, "K_44"),
            Korekta(false, "K_45"));
    }

    /// <summary>Kod kraju tylko razem z numerem; brak numeru lub nazwy — „BRAK” (broszura, tab. 5 i 10).</summary>
    private static IEnumerable<XElement> Kontrahent(XNamespace ns, ZapisVat z, string numer, string nazwa)
    {
        var nip = string.IsNullOrWhiteSpace(z.Kontrahent?.Nip) ? null : z.Kontrahent.Nip.Trim();
        var kraj = z.Kontrahent?.KodKraju;
        if (NumerVatUe.Create(nip) is { IsSuccess: true, Value: var ue })
        {
            // Numer VAT-UE zawiera kod kraju nadania; w pliku kod i numer są w osobnych polach.
            (kraj, nip) = (ue.Prefiks, ue.Value[2..]);
        }

        if (nip is not null)
        {
            yield return new XElement(ns + "KodKrajuNadaniaTIN", kraj);
        }

        yield return new XElement(ns + numer, nip ?? Brak);
        yield return new XElement(ns + nazwa, string.IsNullOrWhiteSpace(z.Kontrahent?.Nazwa) ? Brak : Tekst(z.Kontrahent.Nazwa));
    }

    private static XElement Dowod(XNamespace ns, RegulaJpkV7 regula, ZapisVat z) =>
        z.NumerKsef is { } ksef ? new XElement(ns + "NrKSeF", ksef) : new XElement(ns + (z.Oznaczenia.Dowod ?? regula.DowodDomyslny), "1");

    private static void Dodaj(SortedDictionary<int, decimal> kwoty, StawkaJpkV7 pole, decimal netto, decimal podatek)
    {
        kwoty[pole.Netto] = kwoty.GetValueOrDefault(pole.Netto) + netto;
        if (pole.WTym is { } w)
        {
            kwoty[w] = kwoty.GetValueOrDefault(w) + netto;
        }

        if (pole.Podatek is { } p)
        {
            kwoty[p] = kwoty.GetValueOrDefault(p) + podatek;
        }
    }

    private static XElement P(XNamespace ns, string pole, decimal kwota) => new(ns + pole, kwota.ToString("0", CultureInfo.InvariantCulture));

    private static string Grosze(decimal kwota) => kwota.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Liczba(int liczba) => liczba.ToString(CultureInfo.InvariantCulture);

    private static string Data(DateOnly data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Znaki niedozwolone w XML 1.0 zatrzymałyby zapis pliku — zastępuje je spacja; typ znakowy schematu nie dopuszcza też nadmiarowych odstępów.</summary>
    private static string Tekst(string tekst) =>
        string.Join(' ', new string([.. tekst.Select(c => char.IsControl(c) || !System.Xml.XmlConvert.IsXmlChar(c) && !char.IsSurrogate(c) ? ' ' : c)]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
