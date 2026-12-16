using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Kpir;

/// <summary>Spis z natury (§ 20–22 rozporządzenia, ADR-066) i dochód roczny wg objaśnień 21–24 (przykład liczbowy z objaśnienia 24).</summary>
public sealed class SpisZNaturyTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzis = new(2026, 3, 10);
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    private static readonly IReadOnlyList<PrzyczynaSpisuZNatury> Przyczyny =
        [new("poczatek_roku", "§ 20 ust. 1 i 2"), new("koniec_roku", "§ 20 ust. 1"), new("rozpoczecie_dzialalnosci", "§ 20 ust. 1")];

    private static readonly IReadOnlyList<MetodaWycenySpisu> Metody =
    [
        new("cena_zakupu_lub_nabycia", "§ 22 ust. 1", StosujWskaznikKosztowUbocznych: true),
        new("cena_rynkowa_nizsza", "§ 22 ust. 1 i 8", WymagaCenyZakupu: true),
        new("koszt_produkcji_niezakonczonej", "§ 22 ust. 3", WymagaKosztuMaterialow: true),
    ];

    private static DanePozycjiSpisu Towar(decimal ilosc = 10m, decimal cena = 12.50m) =>
        new("Śruba M8", "szt.", ilosc, cena, MetodaWyceny: "cena_zakupu_lub_nabycia");

    private static DaneSpisuZNatury Dane(params DanePozycjiSpisu[] pozycje) =>
        new("koniec_roku", new DateOnly(2026, 2, 28), "Jan Kowalski", pozycje);

    private static SpisZNatury Utworz(DaneSpisuZNatury dane) =>
        SpisZNatury.Utworz(new SpisZNaturyId(Guid.CreateVersion7()), Tenant, dane, Przyczyny, Metody, Teraz).Value;

    [Fact]
    public void Wycenia_pozycje_i_liczy_wartosc_z_pomniejszeniami()
    {
        var spis = Utworz(Dane(Towar(), Towar(3m, 100.01m)) with { PomniejszenieArt22p = 25m, PomniejszenieNieuregulowane = 10.30m });

        spis.Pozycje.Select(p => p.Wartosc).ShouldBe([125.00m, 300.03m]);
        spis.WartoscPozycji.ShouldBe(425.03m);
        spis.WartoscSpisu.ShouldBe(389.73m);
        spis.Status.ShouldBe(StatusSpisuZNatury.Roboczy);
        spis.OstatniaPozycja.ShouldBe(2);
    }

    [Fact]
    public void Wskaznik_kosztow_ubocznych_podwyzsza_tylko_metody_z_flaga()
    {
        var spis = Utworz(Dane(Towar(10m, 100m), new("Kabel", "m", 5m, 10m, MetodaWyceny: "cena_rynkowa_nizsza", CenaZakupu: 12m)) with { WskaznikKosztowUbocznychProc = 3.50m });

        spis.Pozycje[0].CenaWyceny.ShouldBe(103.50m);
        spis.Pozycje[0].Wartosc.ShouldBe(1035.00m);
        spis.Pozycje[1].CenaWyceny.ShouldBe(10m);
        spis.Pozycje[1].CenaZakupu.ShouldBe(12m);
    }

    [Fact]
    public void Towar_obcy_jest_tylko_ilosciowy_i_wymaga_wlasciciela()
    {
        var spis = Utworz(Dane(Towar(), new DanePozycjiSpisu("Palety klienta", "szt.", 4m, null, Obcy: true, Wlasciciel: "ABC Sp. z o.o.")));

        spis.Pozycje[1].Obcy.ShouldBeTrue();
        spis.Pozycje[1].Wartosc.ShouldBe(0m);
        spis.Pozycje[1].Wlasciciel.ShouldBe("ABC Sp. z o.o.");
        spis.WartoscSpisu.ShouldBe(125m);

        var bez = SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(new DanePozycjiSpisu("Palety", "szt.", 4m, null, Obcy: true)), Przyczyny, Metody, Teraz);
        bez.IsFailure.ShouldBeTrue();
        bez.Error.Details!.Keys.ShouldContain("pozycje[0].wlasciciel");

        var zCena = SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(new DanePozycjiSpisu("Palety", "szt.", 4m, 5m, Obcy: true, Wlasciciel: "X")), Przyczyny, Metody, Teraz);
        zCena.Error.Details!.Keys.ShouldContain("pozycje[0].obcy");
    }

    [Fact]
    public void Wycena_nizsza_wymaga_ceny_zakupu_i_niskiej_ceny_rynkowej_a_produkcja_niezakonczona_kosztu_materialow()
    {
        var bezZakupu = SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(new DanePozycjiSpisu("Kabel", "m", 1m, 5m, MetodaWyceny: "cena_rynkowa_nizsza")), Przyczyny, Metody, Teraz);
        bezZakupu.Error.Details!.Keys.ShouldContain("pozycje[0].cenaZakupu");

        var nieNizsza = SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(new DanePozycjiSpisu("Kabel", "m", 1m, 5m, MetodaWyceny: "cena_rynkowa_nizsza", CenaZakupu: 5m)), Przyczyny, Metody, Teraz);
        nieNizsza.Error.Details!.Keys.ShouldContain("pozycje[0].cena");

        var bezMaterialow = SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(new DanePozycjiSpisu("Montaż", "szt.", 1m, 100m, MetodaWyceny: "koszt_produkcji_niezakonczonej")), Przyczyny, Metody, Teraz);
        bezMaterialow.Error.Details!.Keys.ShouldContain("pozycje[0].kosztMaterialow");

        var zaNiska = SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(new DanePozycjiSpisu("Montaż", "szt.", 1m, 100m, MetodaWyceny: "koszt_produkcji_niezakonczonej", KosztMaterialow: 150m)), Przyczyny, Metody, Teraz);
        zaNiska.Error.Details!.Keys.ShouldContain("pozycje[0].cena");

        SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(new DanePozycjiSpisu("Montaż", "szt.", 1m, 200m, MetodaWyceny: "koszt_produkcji_niezakonczonej", KosztMaterialow: 150m)), Przyczyny, Metody, Teraz)
            .IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Walidacja_przyczyny_metody_ilosci_i_pomniejszen()
    {
        var zle = SpisZNatury.Utworz(
            new(Guid.CreateVersion7()), Tenant,
            new("nieznana", new DateOnly(2026, 2, 28), " ", [new("", "", 0m, -1m, MetodaWyceny: "x")], PomniejszenieArt22p: 1000m),
            Przyczyny, Metody, Teraz);

        zle.IsFailure.ShouldBeTrue();
        zle.Error.Code.ShouldBe("kpir.spis_niepoprawny");
        var pola = zle.Error.Details!.Keys.ToList();
        pola.ShouldContain("przyczyna");
        pola.ShouldContain("wlasciciel");
        pola.ShouldContain("pozycje[0].opis");
        pola.ShouldContain("pozycje[0].jednostkaMiary");
        pola.ShouldContain("pozycje[0].ilosc");
        pola.ShouldContain("pozycje[0].metodaWyceny");
        pola.ShouldContain("pozycje[0].cena");
        pola.ShouldContain("pomniejszenieArt22p");

        var ulamek = SpisZNatury.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(Towar(1.0005m)), Przyczyny, Metody, Teraz);
        ulamek.Error.Details!.Keys.ShouldContain("pozycje[0].ilosc");
    }

    [Fact]
    public void Pusty_spis_jest_dozwolony_i_ma_wartosc_zero()
    {
        var spis = Utworz(Dane());

        spis.WartoscSpisu.ShouldBe(0m);
        spis.OstatniaPozycja.ShouldBe(0);
    }

    [Fact]
    public void Zatwierdzenie_wymaga_wyceny_w_terminie_14_dni_i_blokuje_zmiany()
    {
        var spis = Utworz(Dane(Towar()));

        spis.Zatwierdz(new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 15), 14, Dzis.AddDays(30), Teraz).Error.Code.ShouldBe("kpir.spis_termin_wyceny");
        spis.Zatwierdz(new DateOnly(2026, 2, 27), new DateOnly(2026, 2, 27), 14, Dzis, Teraz).Error.Code.ShouldBe("kpir.spis_daty");
        spis.Zatwierdz(new DateOnly(2026, 3, 11), new DateOnly(2026, 3, 11), 14, Dzis, Teraz).Error.Code.ShouldBe("kpir.spis_daty");
        spis.Status.ShouldBe(StatusSpisuZNatury.Roboczy);

        spis.Zatwierdz(new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 10), 14, Dzis, Teraz).IsSuccess.ShouldBeTrue();
        spis.Status.ShouldBe(StatusSpisuZNatury.Zatwierdzony);
        spis.Zmien(Dane(Towar(1m)), Przyczyny, Metody).Error.Code.ShouldBe("kpir.spis_zatwierdzony");
        spis.MoznaUsunac().Error.Code.ShouldBe("kpir.spis_zatwierdzony");
        spis.Zatwierdz(new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 10), 14, Dzis, Teraz).Error.Code.ShouldBe("kpir.spis_zatwierdzony");
    }

    [Fact]
    public void Otwarcie_jest_mozliwe_tylko_przed_wpisaniem_do_ksiegi()
    {
        var spis = Utworz(Dane(Towar()));
        spis.Otworz().Error.Code.ShouldBe("kpir.spis_roboczy");
        spis.PowiazZWpisem(Guid.CreateVersion7()).Error.Code.ShouldBe("kpir.spis_niezatwierdzony");

        spis.Zatwierdz(new DateOnly(2026, 2, 28), new DateOnly(2026, 2, 28), 14, Dzis, Teraz).IsSuccess.ShouldBeTrue();
        spis.PowiazZWpisem(Guid.CreateVersion7()).IsSuccess.ShouldBeTrue();
        spis.Otworz().Error.Code.ShouldBe("kpir.spis_wpisany");

        spis.ZwolnijWpis();
        spis.Otworz().IsSuccess.ShouldBeTrue();
        spis.Status.ShouldBe(StatusSpisuZNatury.Roboczy);
        spis.DataZakonczenia.ShouldBeNull();
        spis.Zmien(Dane(Towar(1m)), Przyczyny, Metody).IsSuccess.ShouldBeTrue();
    }

    /// <summary>Przykład z objaśnienia 24 do wzoru księgi (Dz.U. 2025 poz. 1299, załącznik; ten sam w Dz.U. 2019 poz. 2544): dochód 70 335,74 zł.</summary>
    [Fact]
    public void Dochod_roczny_zgodny_z_przykladem_z_objasnienia_24()
    {
        var wynik = RozliczenieRoczne.ObliczDochod(
            przychod: 455_600.75m, remanentPoczatkowy: 58_678.28m, zakupTowarow: 289_288.56m, kosztyUboczne: 10_320.40m,
            remanentKoncowy: 46_524.32m, wydatki: 78_328.09m, wynagrodzeniaWNaturze: 4_826.00m);

        wynik.KosztyUzyskaniaPrzychodu.ShouldBe(385_265.01m);
        wynik.Dochod.ShouldBe(70_335.74m);
    }

    [Fact]
    public void Strata_jest_wartoscia_ujemna_a_wynik_zaokraglany_do_groszy()
    {
        RozliczenieRoczne.ObliczDochod(1000m, 0m, 0m, 0m, 0m, 1500.555m, 0m).Dochod.ShouldBe(-500.56m);
    }

    [Fact]
    public void Wskaznik_kosztow_ubocznych_wg_objasnienia_21()
    {
        // 10 320,40 × 100 / 289 288,56 = 3,5676… %
        RozliczenieRoczne.WskaznikKosztowUbocznych(10_320.40m, 289_288.56m).ShouldBe(3.57m);
        RozliczenieRoczne.WskaznikKosztowUbocznych(100m, 0m).ShouldBeNull();
        RozliczenieRoczne.WskaznikKosztowUbocznych(0m, 500m).ShouldBe(0m);
    }

    [Fact]
    public void Regula_rozliczenia_roku_jest_walidowana_wzorem_i_slownikiem()
    {
        var regula = new RozliczenieRoczneKpir(
            "przychod_razem", "zakup_towarow", "koszty_uboczne", "wydatki_razem",
            [new("koniec_roku", -1), new("poczatek_roku", 0)], [new("koniec_roku", 0)]);

        regula.Waliduj(WpisKpirTests.Wzor2026, Przyczyny).IsSuccess.ShouldBeTrue();
        (regula with { PoleWydatkow = "nie_ma" }).Waliduj(WpisKpirTests.Wzor2026, Przyczyny).IsFailure.ShouldBeTrue();
        (regula with { PolePrzychodu = "opis_zdarzenia" }).Waliduj(WpisKpirTests.Wzor2026, Przyczyny).IsFailure.ShouldBeTrue();
        (regula with { RemanentKoncowy = [new("inna", 0)] }).Waliduj(WpisKpirTests.Wzor2026, Przyczyny).IsFailure.ShouldBeTrue();
        (regula with { RemanentPoczatkowy = [] }).Waliduj(WpisKpirTests.Wzor2026, Przyczyny).IsFailure.ShouldBeTrue();
    }
}
