using MojeKpir.Domain.Pojazdy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.UnitTests.Pojazdy;

/// <summary>Etap 10b (ADR-091): sposób używania, ewidencja przebiegu i rozliczenie wydatków na pojazd.</summary>
public sealed class PojazdTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 6, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzis = new(2026, 6, 15);

    private static readonly RegulyPojazdow Reguly = new(
        [new("osobowy", true, true, "x"), new("inny_do_3_5t", false, true, "x"), new("powyzej_3_5t", false, false, "x")],
        [
            new("firmowy", "x", SrodekTrwaly: true), new("leasing", "x"), new("najem", "x"), new("najem_krotki", "x", WartoscOplatyZUbezpieczenia: true),
            new("prywatny", "x", ProcentKup: 20m),
        ],
        [
            new("eksploatacja", "x", WgUzytkowania: true), new("oc", "x"), new("ac", "x", Limit: LimitWydatku.Ubezpieczenie),
            new("rata", "x", Limit: LimitWydatku.Oplata, Tytuly: ["leasing"]), new("czynsz", "x", Limit: LimitWydatku.Oplata, Tytuly: ["najem", "najem_krotki"]),
        ],
        [new("ewidencja", "x", WymagaEwidencji: true, WymagaVat26: true, Vat100: true, Kup100: true), new("bez_vat", "x", Kup100: true)],
        [new("elektryczny", 225_000m, "x", ["elektryczny"]), new("niska", 150_000m, "x", EmisjaPonizej: 50), new("pozostale", 100_000m, "x")],
        new ZasadyPojazdow(50m, 75m, 150_000m, 25, ["741"]));

    private static DanePojazdu Dane(
        string rodzaj = "osobowy", string tytul = "firmowy", string naped = "spalinowy_hybrydowy", int? emisja = 120, decimal? wartosc = null, decimal? polisa = null, string numer = "wa 12-345") =>
        new(numer, "Skoda", "Octavia", rodzaj, tytul, naped, emisja, new DateOnly(2026, 1, 1), wartosc, polisa);

    private static Pojazd Nowy(DanePojazdu? dane = null) => Pojazd.Utworz(new PojazdId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), dane ?? Dane(), Reguly, Teraz).Value;

    private static Pojazd ZEwidencja(DateOnly od, int licznik = 1000)
    {
        var p = Nowy();
        p.UstawSposob(new DaneSposobuUzytkowania(od, SposobUzytkowania.Wylaczny, "ewidencja", licznik), Reguly, [], Teraz).IsSuccess.ShouldBeTrue();
        return p;
    }

    private static Przejazd Wpis(Pojazd p, DateOnly data, int km) =>
        Przejazd.Utworz(new PrzejazdId(Guid.CreateVersion7()), p, new DanePrzejazdu(data, "Klient", "Warszawa – Radom", km, "Jan Nowak"), Teraz).Value;

    private static RozliczenieWydatkuPojazdu Rozlicz(Pojazd p, string wydatek, DateOnly? dzien = null, DateOnly? dzis = null) =>
        RozliczaniePojazdu.Rozlicz(p, wydatek, dzien ?? Dzis, dzis ?? Dzis, Reguly).Value;

    [Fact]
    public void Numer_jest_normalizowany_a_bledne_dane_wskazuja_pola()
    {
        Nowy().NumerRejestracyjny.ShouldBe("WA12345");
        var blad = Pojazd.Utworz(
            new PojazdId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()),
            new DanePojazdu("", null, " ", "rower", "brak", "para", -1, new DateOnly(2026, 1, 1), 0m, 1.001m, null, new string('x', 1001)), Reguly, Teraz).Error;
        blad.Code.ShouldBe("pojazd.niepoprawny");
        blad.Details!.Keys.Order(StringComparer.Ordinal).ShouldBe(
            ["emisjaCo2", "marka", "model", "naped", "numerRejestracyjny", "rodzaj", "tytul", "uwagi", "wartosc", "wartoscUbezpieczenia"]);
        Nowy().Zmien(Dane(tytul: "leasing") with { SrodekTrwalyId = Guid.CreateVersion7() }, Reguly).Error.Details!.ShouldContainKey("srodekTrwalyId");
    }

    [Theory]
    [InlineData("osobowy", "firmowy", "eksploatacja", 50, 75)]
    [InlineData("osobowy", "firmowy", "oc", 50, 100)]
    [InlineData("osobowy", "prywatny", "eksploatacja", 50, 20)]
    [InlineData("osobowy", "prywatny", "oc", 50, 20)]
    [InlineData("inny_do_3_5t", "firmowy", "eksploatacja", 50, 100)]
    [InlineData("powyzej_3_5t", "firmowy", "eksploatacja", 100, 100)]
    public void Uzywanie_mieszane_ogranicza_vat_i_koszt(string rodzaj, string tytul, string wydatek, int vat, int kup)
    {
        var r = Rozlicz(Nowy(Dane(rodzaj, tytul)), wydatek);
        (r.ProcentVat, r.ProcentKup, r.Limit).ShouldBe((vat, kup, null));
    }

    [Theory]
    [InlineData("spalinowy_hybrydowy", 120, 200_000, 100_000)]
    [InlineData("spalinowy_hybrydowy", 49, 200_000, 150_000)]
    [InlineData("spalinowy_hybrydowy", 50, 200_000, 100_000)]
    [InlineData("elektryczny", 0, 300_000, 225_000)]
    [InlineData("spalinowy_hybrydowy", 120, 100_000, null)]
    public void Oplata_leasingu_podlega_limitowi_wg_napedu_i_emisji(string naped, int emisja, int wartosc, int? limit)
    {
        var r = Rozlicz(Nowy(Dane(tytul: "leasing", naped: naped, emisja: emisja, wartosc: wartosc)), "rata");
        r.Limit.ShouldBe(limit);
        r.Wartosc.ShouldBe(limit is null ? null : wartosc);
        r.ProcentKup.ShouldBe(100m);
    }

    [Fact]
    public void Brak_danych_do_limitu_jest_bledem_albo_ostrzezeniem()
    {
        var leasing = Nowy(Dane(tytul: "leasing", emisja: null));
        RozliczaniePojazdu.Rozlicz(leasing, "rata", Dzis, Dzis, Reguly).Error.Code.ShouldBe("pojazd.brak_wartosci");
        RozliczaniePojazdu.Rozlicz(leasing, "ac", Dzis, Dzis, Reguly).Error.Code.ShouldBe("pojazd.brak_wartosci_polisy");
        RozliczaniePojazdu.Rozlicz(Nowy(), "rata", Dzis, Dzis, Reguly).Error.Code.ShouldBe("pojazd.wydatek_niedostepny");
        RozliczaniePojazdu.Rozlicz(Nowy(Dane(tytul: "najem_krotki")), "czynsz", Dzis, Dzis, Reguly).Error.Code.ShouldBe("pojazd.brak_wartosci_polisy");
        Rozlicz(Nowy(Dane(tytul: "leasing", emisja: null, wartosc: 120_000m)), "rata").Ostrzezenia.ShouldBe([RozliczaniePojazdu.OstrzezenieBrakEmisji]);
        var ac = Rozlicz(Nowy(Dane(polisa: 200_000m)), "ac");
        (ac.Limit, ac.Wartosc).ShouldBe((150_000m, 200_000m));
    }

    [Fact]
    public void Vat26_w_terminie_daje_pelne_odliczenie_a_po_terminie_od_miesiaca_zlozenia()
    {
        var p = ZEwidencja(new DateOnly(2026, 3, 10));
        var marzec = new DateOnly(2026, 3, 20);
        RozliczaniePojazdu.TerminVat26(p.Okresy[0], Reguly).ShouldBe(new DateOnly(2026, 4, 25));
        var przed = Rozlicz(p, "eksploatacja", marzec, marzec);
        (przed.ProcentVat, przed.ProcentKup).ShouldBe((100m, 100m));
        przed.Ostrzezenia.ShouldBe([RozliczaniePojazdu.OstrzezenieVat26DoZlozenia]);
        var po = Rozlicz(p, "eksploatacja", marzec);
        po.ProcentVat.ShouldBe(50m);
        po.Ostrzezenia.ShouldContain(RozliczaniePojazdu.OstrzezenieBrakVat26);

        p.ZapiszVat26(new DateOnly(2026, 6, 10), Reguly, Dzis).IsSuccess.ShouldBeTrue();
        Rozlicz(p, "eksploatacja", new DateOnly(2026, 6, 1)).ProcentVat.ShouldBe(100m);
        var wczesniej = Rozlicz(p, "eksploatacja", new DateOnly(2026, 5, 31));
        wczesniej.ProcentVat.ShouldBe(50m);
        wczesniej.Ostrzezenia.ShouldContain(RozliczaniePojazdu.OstrzezenieVat26PoTerminie);
        p.ZapiszVat26(new DateOnly(2026, 4, 25), Reguly, Dzis).IsSuccess.ShouldBeTrue();
        Rozlicz(p, "eksploatacja", marzec).ProcentVat.ShouldBe(100m);
        p.ZapiszVat26(Dzis.AddDays(1), Reguly, Dzis).Error.Code.ShouldBe("pojazd.vat26_data");
        Nowy().ZapiszVat26(Dzis, Reguly, Dzis).Error.Code.ShouldBe("pojazd.vat26_nie_dotyczy");
    }

    [Fact]
    public void Miesiace_zamyka_sie_po_kolei_a_licznik_musi_sie_zgadzac()
    {
        var p = ZEwidencja(new DateOnly(2026, 4, 10));
        Przejazd[] wpisy = [Wpis(p, new DateOnly(2026, 4, 12), 100), Wpis(p, new DateOnly(2026, 4, 20), 50), Wpis(p, new DateOnly(2026, 5, 4), 30)];
        p.ZamknijMiesiac(2026, 5, 1180, wpisy, Teraz, Dzis).Error.Code.ShouldBe("pojazd.kolejnosc_zamykania");
        p.ZamknijMiesiac(2026, 4, 1160, wpisy, Teraz, Dzis).Error.Code.ShouldBe("pojazd.licznik_niezgodny");
        p.ZamknijMiesiac(2026, 4, 1150, wpisy, Teraz, Dzis).IsSuccess.ShouldBeTrue();
        p.ZamknijMiesiac(2026, 5, 1180, wpisy, Teraz, Dzis).IsSuccess.ShouldBeTrue();
        p.Zamkniecia[1].ShouldBe(new ZamkniecieEwidencji(new DateOnly(2026, 5, 1), new DateOnly(2026, 5, 31), 1150, 1180, 3, 1, Teraz));
        p.ZamknijMiesiac(2026, 6, 1180, wpisy, Teraz, Dzis).Error.Code.ShouldBe("pojazd.miesiac_trwa");
        p.MoznaZmienicWpis(new DateOnly(2026, 5, 31)).Error.Code.ShouldBe("pojazd.ewidencja_zamknieta");
        wpisy[2].Zmien(p, new DanePrzejazdu(new DateOnly(2026, 6, 2), "x", "y", 1, "z")).Error.Code.ShouldBe("pojazd.ewidencja_zamknieta");

        p.OtworzOstatni(" ").Error.Code.ShouldBe("pojazd.powod");
        p.OtworzOstatni("pomyłka").IsSuccess.ShouldBeTrue();
        p.EwidencjaZamknietaDo.ShouldBe(new DateOnly(2026, 4, 30));
        p.MoznaZmienicWpis(new DateOnly(2026, 5, 4)).IsSuccess.ShouldBeTrue();
        p.OznaczUsuniecie(false).Error.Code.ShouldBe("pojazd.uzyty");
    }

    [Fact]
    public void Zmiana_na_mieszane_i_wycofanie_zamykaja_ewidencje()
    {
        var p = ZEwidencja(new DateOnly(2026, 6, 1));
        Przejazd[] wpisy = [Wpis(p, new DateOnly(2026, 6, 5), 40)];
        var mieszany = new DaneSposobuUzytkowania(new DateOnly(2026, 6, 10), SposobUzytkowania.Mieszany);
        p.UstawSposob(mieszany, Reguly, wpisy, Teraz).Error.Details!.ShouldContainKey("licznik");
        p.UstawSposob(mieszany with { Od = new DateOnly(2026, 6, 4), Licznik = 1000 }, Reguly, wpisy, Teraz).Error.Code.ShouldBe("pojazd.wpisy_po_dniu");
        p.UstawSposob(mieszany with { Licznik = 1040 }, Reguly, wpisy, Teraz).IsSuccess.ShouldBeTrue();
        p.Zamkniecia.ShouldHaveSingleItem().Do.ShouldBe(new DateOnly(2026, 6, 9));
        p.BiezacaEwidencja.ShouldBeNull();
        Rozlicz(p, "eksploatacja", new DateOnly(2026, 6, 12)).ProcentKup.ShouldBe(75m);

        var w = ZEwidencja(new DateOnly(2026, 6, 1));
        w.Wycofaj(new DateOnly(2026, 6, 14), null, [], Teraz).Error.Code.ShouldBe("pojazd.wycofanie_niepoprawne");
        w.Wycofaj(new DateOnly(2026, 6, 14), 1000, [], Teraz).IsSuccess.ShouldBeTrue();
        (w.Uzywany, w.EwidencjaZamknietaDo).ShouldBe((false, new DateOnly(2026, 6, 14)));
        w.Wycofaj(new DateOnly(2026, 6, 14), 1000, [], Teraz).Error.Code.ShouldBe("pojazd.wycofany");
        Rozlicz(w, "eksploatacja", Dzis).Ostrzezenia.ShouldContain(RozliczaniePojazdu.OstrzezenieSprzedany);
        w.Przywroc().IsSuccess.ShouldBeTrue();
        w.Przywroc().Error.Code.ShouldBe("pojazd.uzywany");
        w.OtworzOstatni("pomyłka").IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Wpis_wymaga_danych_z_ustawy_a_udostepnienie_stanow_licznika()
    {
        var p = ZEwidencja(new DateOnly(2026, 6, 1));
        Error Blad(DanePrzejazdu d) => Przejazd.Utworz(new PrzejazdId(Guid.CreateVersion7()), p, d, Teraz).Error;
        var data = new DateOnly(2026, 6, 5);
        Blad(new DanePrzejazdu(data, null, null, null, null)).Details!.Keys.Order(StringComparer.Ordinal).ShouldBe(["cel", "kierowca", "km", "trasa"]);
        Blad(new DanePrzejazdu(data, "x", null, null, "y", true, 1100, 1050)).Details!.Keys.ShouldBe(["licznikZwrotu"]);
        Blad(new DanePrzejazdu(new DateOnly(2026, 5, 31), "x", "y", 1, "z")).Code.ShouldBe("przejazd.niepoprawny");
        Przejazd.Utworz(new PrzejazdId(Guid.CreateVersion7()), p, new DanePrzejazdu(data, "x", null, null, "y", true, 1000, 1050), Teraz).Value.Km.ShouldBe(50);
        Przejazd.Utworz(new PrzejazdId(Guid.CreateVersion7()), Nowy(), new DanePrzejazdu(data, "x", "y", 1, "z"), Teraz).Error.Code.ShouldBe("pojazd.bez_ewidencji");
    }
}
