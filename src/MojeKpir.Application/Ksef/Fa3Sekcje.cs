using System.Globalization;
using System.Xml.Linq;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Ksef;

internal sealed class SekcjaFaNaglowek : ISekcjaFa
{
    private const string NazwaSystemu = "MojeKPiR";

    public bool WElemencieFa => false;

    public int Kolejnosc => 10;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        var r = k.Regula;
        yield return new XElement(
            k.Ns + "Naglowek",
            new XElement(k.Ns + "KodFormularza", new XAttribute("kodSystemowy", r.KodSystemowy), new XAttribute("wersjaSchemy", r.WersjaSchemy), r.KodFormularza),
            k.Pole("WariantFormularza", r.Wariant),
            // Chwila wystawienia, a nie generowania — ten sam dokument daje te same bajty.
            k.Pole("DataWytworzeniaFa", (k.Faktura.WystawionoO ?? k.Faktura.UtworzonoO).UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
            k.Pole("SystemInfo", NazwaSystemu));
    }
}

internal sealed class SekcjaFaStrony : ISekcjaFa
{
    public bool WElemencieFa => false;

    public int Kolejnosc => 20;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        if (k.Faktura.Sprzedawca is { } s)
        {
            yield return new XElement(
                k.Ns + "Podmiot1",
                k.StawkiFaktury.Any(x => x.PrefiksPodatnika) ? k.Pole("PrefiksPodatnika", "PL") : null,
                new XElement(k.Ns + "DaneIdentyfikacyjne", k.Pole("NIP", IdentyfikatorFa.Nip(s) ?? string.Empty), k.Tekst("Nazwa", s.Nazwa, 512)),
                Adres(k, s));
        }

        if (k.Faktura.Nabywca is { } n)
        {
            yield return new XElement(
                k.Ns + "Podmiot2",
                DaneNabywcy(k, n),
                Adres(k, n),
                SekcjaFaKorekta.NabywcaZmieniony(k.Faktura) ? k.Pole("IDNabywcy", SekcjaFaKorekta.KluczNabywcy) : null,
                // Jednostka podrzędna samorządu i członek grupy VAT wymagają Podmiot3 — program ich nie prowadzi (BACKLOG O-06a).
                k.Pole("JST", 2),
                k.Pole("GV", 2));
        }
    }

    internal static XElement DaneNabywcy(KontekstFa k, StronaFaktury n)
    {
        IEnumerable<XElement> identyfikator = IdentyfikatorFa.Nip(n) is { } nip ? [k.Pole("NIP", nip)]
            : IdentyfikatorFa.VatUe(n) is { } ue ? [k.Pole("KodUE", ue.Prefiks), k.Pole("NrVatUE", ue.Value[2..])]
            : [k.Pole("BrakID", 1)];
        return new XElement(k.Ns + "DaneIdentyfikacyjne", identyfikator, k.Tekst("Nazwa", n.Nazwa, 512));
    }

    internal static XElement? Adres(KontekstFa k, StronaFaktury s) => k.Tekst("AdresL1", s.AdresL1, 512) is { } linia1
        ? new XElement(k.Ns + "Adres", k.Pole("KodKraju", s.KodKraju), linia1, k.Tekst("AdresL2", s.AdresL2, 512))
        : null;
}

internal sealed class SekcjaFaPodstawowa : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 10;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        var f = k.Faktura;
        yield return k.Pole("KodWaluty", f.Waluta);
        yield return k.Data("P_1", f.DataWystawienia);
        yield return k.Tekst("P_2", f.Numer);
        yield return f.DataSprzedazy is { } s && s != f.DataWystawienia ? k.Data("P_6", s) : null;
    }
}

/// <summary>Sumy per stawka (na korekcie — różnica), podatek przeliczony na złote i kwota należności.</summary>
internal sealed class SekcjaFaKwoty : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 20;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        var f = k.Faktura;
        var pln = f.Waluta == Faktura.WalutaKrajowa ? null : f.PodsumowaniePln;
        foreach (var stawka in k.Regula.Stawki)
        {
            if (f.Podsumowanie.FirstOrDefault(s => s.StawkaVat == stawka.Stawka) is not { } suma)
            {
                continue;
            }

            yield return k.Kwota(stawka.Podstawa, suma.Netto);
            if (stawka.Podatek is { } podatek)
            {
                yield return k.Kwota(podatek, suma.Vat);
                yield return pln?.FirstOrDefault(s => s.StawkaVat == stawka.Stawka) is { } zl ? k.Kwota(podatek + "W", zl.Vat) : null;
            }
        }

        yield return k.Kwota("P_15", f.BruttoRazem);
        yield return f is { Rodzaj: RodzajFaktury.Zaliczkowa, Kurs: { } kurs } ? k.Liczba("KursWalutyZ", kurs.Kurs) : null;
    }
}

internal sealed class SekcjaFaAdnotacje : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 30;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        var f = k.Faktura;
        XElement Znacznik(string pole, bool tak) => k.Pole(pole, tak ? 1 : 2);
        yield return new XElement(
            k.Ns + "Adnotacje",
            Znacznik("P_16", k.MetodaKasowa),
            Znacznik("P_17", false),
            Znacznik("P_18", k.StawkiFaktury.Any(s => s.OdwrotneObciazenie)),
            Znacznik("P_18A", f.MechanizmPodzielonejPlatnosci),
            new XElement(k.Ns + "Zwolnienie", Zwolnienie(k)),
            new XElement(k.Ns + "NoweSrodkiTransportu", k.Pole("P_22N", 1)),
            Znacznik("P_23", false),
            new XElement(k.Ns + "PMarzy", k.Pole("P_PMarzyN", 1)));
    }

    private static IEnumerable<XElement?> Zwolnienie(KontekstFa k) =>
        k.StawkiFaktury.Any(s => s.Zwolnienie) && k.Faktura.PodstawaZwolnieniaKod is { } kod && k.Regula.PodstawyZwolnien.TryGetValue(kod, out var pole)
            ? [k.Pole("P_19", 1), k.Tekst(pole, k.Faktura.PodstawaZwolnienia)]
            : [k.Pole("P_19N", 1)];
}

internal sealed class SekcjaFaRodzaj : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 40;

    public IEnumerable<XElement?> Buduj(KontekstFa k) => [k.Pole("RodzajFaktury", Rodzaj(k.Faktura))];

    private static string Rodzaj(Faktura f) => (f.Rodzaj, f.Korekta) switch
    {
        (RodzajFaktury.Podstawowa, null) => "VAT",
        (RodzajFaktury.Podstawowa, _) => "KOR",
        (RodzajFaktury.Zaliczkowa, null) => "ZAL",
        (RodzajFaktury.Zaliczkowa, _) => "KOR_ZAL",
        (RodzajFaktury.Koncowa, null) => "ROZ",
        (RodzajFaktury.Koncowa, _) => "KOR_ROZ",
        _ => throw new InvalidOperationException("Dokument nie jest fakturą."),
    };
}

internal sealed class SekcjaFaKorekta : ISekcjaFa
{
    /// <summary>Klucz łączący dane nabywcy przed korektą i po niej — faktura ma jednego nabywcę.</summary>
    internal const string KluczNabywcy = "0001";

    public bool WElemencieFa => true;

    public int Kolejnosc => 50;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        var f = k.Faktura;
        if (f.Korekta is not { } o)
        {
            yield break;
        }

        yield return k.Tekst("PrzyczynaKorekty", o.Przyczyna?.Opis ?? k.PrzyczynaKorekty);
        yield return TypKorekty(f) is { } typ ? k.Pole("TypKorekty", typ) : null;
        yield return new XElement(
            k.Ns + "DaneFaKorygowanej",
            k.Data("DataWystFaKorygowanej", o.KorygowanaDataWystawienia),
            k.Tekst("NrFaKorygowanej", o.KorygowanyNumer),
            (o.KorygowanyNumerKsef ?? k.NumerKsef(o.KorygowanyNumer)) is { } ksef ? (object)new[] { k.Pole("NrKSeF", 1), k.Pole("NrKSeFFaKorygowanej", ksef) } : k.Pole("NrKSeFN", 1));
        yield return NabywcaZmieniony(f)
            ? new XElement(k.Ns + "Podmiot2K", SekcjaFaStrony.DaneNabywcy(k, o.NabywcaPrzed!), SekcjaFaStrony.Adres(k, o.NabywcaPrzed!), k.Pole("IDNabywcy", KluczNabywcy))
            : null;
        yield return f.Rodzaj is RodzajFaktury.Zaliczkowa or RodzajFaktury.Koncowa ? k.Kwota("P_15ZK", o.PodsumowaniePrzed.Sum(s => s.Brutto)) : null;
    }

    internal static bool NabywcaZmieniony(Faktura f) => f.Korekta?.NabywcaPrzed is { } przed && f.Nabywca is { } po && przed != po;

    /// <summary>
    /// Okres skutku w VAT sprzedawcy: zmniejszenie podatku — okres wystawienia korekty (art. 29a ust. 13 i 14), zwiększenie — okres przyczyny (ust. 17), czyli okres
    /// faktury pierwotnej albo inny. Bez zmiany podatku pole (nieobowiązkowe) pomijamy.
    /// </summary>
    private static int? TypKorekty(Faktura f) => f.VatRazem switch
    {
        < 0m => 2,
        > 0m when f.Korekta!.Przyczyna is { } p => p.Charakter == CharakterPrzyczynyKorekty.Pierwotna ? 1 : 3,
        _ => null,
    };
}

/// <summary>Wcześniejsze zaliczki na fakturze końcowej i na zaliczce, która domyka zapłatę (art. 106f ust. 3 i 4).</summary>
internal sealed class SekcjaFaZaliczki : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 60;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        var f = k.Faktura;
        if (f.Zamowienie is not { } z || (f.Rodzaj != RodzajFaktury.Koncowa && !Domyka(f, z)))
        {
            return [];
        }

        return z.Zaliczki.Select(p => new XElement(
            k.Ns + "FakturaZaliczkowa",
            (p.NumerKsef ?? k.NumerKsef(p.Numer)) is { } ksef ? k.Pole("NrKSeFFaZaliczkowej", ksef) : new[] { k.Pole("NrKSeFZN", 1), k.Tekst("NrFaZaliczkowej", p.Numer) }));
    }

    private static bool Domyka(Faktura f, DaneZamowienia z) =>
        z.Zaliczki.Sum(p => p.Podsumowanie.Sum(s => s.Brutto)) + f.PodsumowaniePo.Sum(s => s.Brutto) >= z.Wartosc.Sum(s => s.Brutto);
}

/// <summary>Pozycje faktury; na korekcie stan przed i po jako osobne wiersze. Zaliczka ma pozycje w elemencie <c>Zamowienie</c>.</summary>
internal sealed class SekcjaFaWiersze : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 70;

    public IEnumerable<XElement?> Buduj(KontekstFa k) =>
        k.Faktura.Rodzaj == RodzajFaktury.Zaliczkowa ? [] : Stany(k.Faktura, tylkoZmienione: k.Faktura.Rodzaj == RodzajFaktury.Podstawowa).Select(w => Wiersz(k, w.Pozycja, w.Przed));

    /// <summary>Pary wierszy przed i po korekcie; dla faktury bez korekty — jej pozycje.</summary>
    internal static IEnumerable<(PozycjaFaktury Pozycja, bool Przed)> Stany(Faktura f, bool tylkoZmienione)
    {
        if (f.Korekta is not { } o)
        {
            return f.Pozycje.Select(p => (p, false));
        }

        var przed = o.PozycjePrzed.Select(p => (Pozycja: p, Przed: true));
        var po = f.Pozycje.Select(p => (Pozycja: p, Przed: false));
        return przed.Concat(po).GroupBy(p => p.Pozycja.Lp).OrderBy(g => g.Key)
            .Where(g => !tylkoZmienione || g.Count() == 1 || BezKatalogu(g.First().Pozycja) != BezKatalogu(g.Last().Pozycja))
            .SelectMany(g => g);
    }

    /// <summary>Powiązanie z katalogiem nie trafia do pliku, więc jego zmiana nie tworzy wiersza korekty.</summary>
    private static PozycjaFaktury BezKatalogu(PozycjaFaktury p) => p with { PozycjaKataloguId = null };

    private static XElement Wiersz(KontekstFa k, PozycjaFaktury p, bool przed)
    {
        var brutto = k.Faktura.MetodaLiczenia == MetodaLiczeniaFaktury.OdBrutto;
        return new XElement(
            k.Ns + "FaWiersz",
            k.Pole("NrWierszaFa", p.Lp),
            k.Tekst("P_7", p.Nazwa, 512),
            k.Tekst("PKWiU", p.Pkwiu, 50),
            k.Tekst("P_8A", p.Jednostka),
            k.Liczba("P_8B", p.Ilosc),
            k.Liczba(brutto ? "P_9B" : "P_9A", p.CenaJednostkowa),
            k.Kwota(brutto ? "P_11A" : "P_11", p.Wartosc),
            p.KwotaVat is { } vat ? k.Kwota("P_11Vat", vat) : null,
            k.Regula.Stawka(p.StawkaVat) is { } s ? k.Pole("P_12", s.Kod) : null,
            k.Faktura.Kurs is { } kurs ? k.Liczba("KursWaluty", kurs.Kurs) : null,
            przed ? k.Pole("StanPrzed", 1) : null);
    }
}

internal sealed class SekcjaFaPlatnosc : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 80;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        // Zaliczka dokumentuje otrzymaną zapłatę, a korekta zmniejszająca — zwrot: rachunek i termin nie mają tam zastosowania.
        if (k.Faktura.Rodzaj == RodzajFaktury.Zaliczkowa || k.Faktura.BruttoRazem <= 0m)
        {
            yield break;
        }

        var platnosc = new XElement(
            k.Ns + "Platnosc",
            k.Faktura.TerminPlatnosci is { } t ? new XElement(k.Ns + "TerminPlatnosci", k.Data("Termin", t)) : null,
            k.Rachunek is { Numer.Length: >= 10 and <= 34 } r ? new XElement(k.Ns + "RachunekBankowy", k.Pole("NrRB", r.Numer), k.Tekst("NazwaBanku", r.Bank)) : null);
        yield return platnosc.HasElements ? platnosc : null;
    }
}

/// <summary>Zamówienie na fakturze zaliczkowej (art. 106f ust. 1 pkt 4): ceny i wartości netto z kwotą podatku pozycji.</summary>
internal sealed class SekcjaFaZamowienie : ISekcjaFa
{
    public bool WElemencieFa => true;

    public int Kolejnosc => 90;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        var f = k.Faktura;
        if (f is not { Rodzaj: RodzajFaktury.Zaliczkowa, Zamowienie: { } z })
        {
            yield break;
        }

        yield return new XElement(
            k.Ns + "Zamowienie",
            k.Kwota("WartoscZamowienia", z.Wartosc.Sum(s => s.Brutto)),
            SekcjaFaWiersze.Stany(f, tylkoZmienione: false).Select(w => Wiersz(k, w.Pozycja, w.Przed)));
    }

    private static XElement Wiersz(KontekstFa k, PozycjaFaktury p, bool przed)
    {
        var (netto, vat) = WartoscPozycji.NettoVat(p, k.Faktura.MetodaLiczenia);
        var cena = k.Faktura.MetodaLiczenia == MetodaLiczeniaFaktury.OdNetto
            ? p.CenaJednostkowa
            : decimal.Round(p.CenaJednostkowa * 100m / (100m + (Faktura.ProcentStawki(p.StawkaVat) ?? 0m)), 8, MidpointRounding.AwayFromZero);
        return new XElement(
            k.Ns + "ZamowienieWiersz",
            k.Pole("NrWierszaZam", p.Lp),
            k.Tekst("P_7Z", p.Nazwa, 512),
            k.Tekst("PKWiUZ", p.Pkwiu, 50),
            k.Tekst("P_8AZ", p.Jednostka),
            k.Liczba("P_8BZ", p.Ilosc),
            k.Liczba("P_9AZ", cena),
            k.Kwota("P_11NettoZ", netto),
            k.Kwota("P_11VatZ", vat),
            k.Regula.Stawka(p.StawkaVat) is { } s ? k.Pole("P_12Z", s.Kod) : null,
            przed ? k.Pole("StanPrzedZ", 1) : null);
    }
}

internal static class WartoscPozycji
{
    /// <summary>Wartość netto i podatek pojedynczej pozycji — kwota podatku z faktury, a gdy liczono ją od sumy stawki, wyliczona dla pozycji.</summary>
    public static (decimal Netto, decimal Vat) NettoVat(PozycjaFaktury p, MetodaLiczeniaFaktury metoda)
    {
        var procent = Faktura.ProcentStawki(p.StawkaVat) ?? 0m;
        var vat = p.KwotaVat ?? decimal.Round(
            metoda == MetodaLiczeniaFaktury.OdNetto ? p.Wartosc * procent / 100m : p.Wartosc * procent / (100m + procent), 2, MidpointRounding.AwayFromZero);
        return metoda == MetodaLiczeniaFaktury.OdNetto ? (p.Wartosc, vat) : (p.Wartosc - vat, vat);
    }
}

internal sealed class SekcjaFaStopka : ISekcjaFa
{
    public bool WElemencieFa => false;

    public int Kolejnosc => 200;

    public IEnumerable<XElement?> Buduj(KontekstFa k)
    {
        if (TekstFa.BezZakazanych(k.Faktura.Uwagi).Trim() is { Length: > 0 } uwagi)
        {
            yield return new XElement(k.Ns + "Stopka", new XElement(k.Ns + "Informacje", k.Pole("StopkaFaktury", uwagi)));
        }
    }
}
