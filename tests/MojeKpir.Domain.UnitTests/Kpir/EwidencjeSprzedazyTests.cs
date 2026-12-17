using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Kpir;

/// <summary>Etap 07b-1 (ADR-070): zestawienie sprzedaży (§ 17), raporty fiskalne i korekty (§ 12), faktury kasowe (art. 24a ust. 1da) i metoda kasowa (art. 14c).</summary>
public sealed class EwidencjeSprzedazyTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    private static readonly IReadOnlyList<RodzajPozycjiEwidencjiSprzedazy> Rodzaje =
    [
        new("sprzedaz", "§ 17", RodzajEwidencjiSprzedazy.ZestawienieSprzedazy, SposobWpisuEwidencji.ZbiorczyMiesieczny, "przychod_sprzedaz"),
        new("dobowy", "§ 12 ust. 1", RodzajEwidencjiSprzedazy.KasaRejestrujaca, SposobWpisuEwidencji.KazdaPozycja, "przychod_sprzedaz", WymagaNumeru: true, Wyklucza: ["miesieczny"]),
        new("miesieczny", "§ 12 ust. 2", RodzajEwidencjiSprzedazy.KasaRejestrujaca, SposobWpisuEwidencji.KazdaPozycja, "przychod_sprzedaz", WymagaNumeru: true, NaKoniecMiesiaca: true,
            Wyklucza: ["dobowy"]),
        new("korekta", "§ 12 ust. 5", RodzajEwidencjiSprzedazy.KasaRejestrujaca, SposobWpisuEwidencji.KazdaPozycja, "przychod_sprzedaz", -1, WymagaNumeru: true,
            WymagaOznaczeniaRaportu: true, WymagaPrzyczyny: true),
    ];

    private static readonly RegulaMetodyKasowej Regula = new(2_000_000m, 2, 20, 2);

    private static MojeKpir.Domain.SharedKernel.Results.Result<EwidencjaSprzedazyKpir> Utworz(RodzajEwidencjiSprzedazy rodzaj, params DanePozycjiEwidencjiSprzedazy[] pozycje) =>
        EwidencjaSprzedazyKpir.Utworz(new EwidencjaSprzedazyId(Guid.CreateVersion7()), Tenant, new DaneEwidencjiSprzedazy(rodzaj, 2026, 2, pozycje), Rodzaje, Teraz);

    [Fact]
    public void Zestawienie_numeruje_pozycje_wg_daty_i_sumuje()
    {
        var e = Utworz(
            RodzajEwidencjiSprzedazy.ZestawienieSprzedazy,
            new("sprzedaz", new DateOnly(2026, 2, 3), 100.5m),
            new("sprzedaz", new DateOnly(2026, 2, 1), 20m)).Value;

        e.Pozycje.Select(p => (p.Lp, p.Data.Day, p.Kwota)).ShouldBe([(1, 1, 20.00m), (2, 3, 100.50m)]);
        e.Suma.ShouldBe(120.50m);
        e.KoniecMiesiaca.ShouldBe(new DateOnly(2026, 2, 28));
        e.Wpisana.ShouldBeFalse();
    }

    [Fact]
    public void Pozycje_spoza_miesiaca_rodzaju_lub_ze_zla_kwota_sa_odrzucane()
    {
        var wynik = Utworz(
            RodzajEwidencjiSprzedazy.ZestawienieSprzedazy,
            new("sprzedaz", new DateOnly(2026, 3, 1), 10m),
            new("dobowy", new DateOnly(2026, 2, 1), 10m, "R1"),
            new("sprzedaz", new DateOnly(2026, 2, 1), -5m),
            new("sprzedaz", new DateOnly(2026, 2, 1), 1.001m));

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.Keys.ShouldBe(["pozycje[0].data", "pozycje[1].rodzaj", "pozycje[2].kwota", "pozycje[3].kwota"], ignoreOrder: true);
    }

    [Fact]
    public void Korekta_raportu_ma_znak_minus_i_wymaga_danych_dowodu_wewnetrznego()
    {
        var e = Utworz(
            RodzajEwidencjiSprzedazy.KasaRejestrujaca,
            new("dobowy", new DateOnly(2026, 2, 2), 1000m, "R/2"),
            new("korekta", new DateOnly(2026, 2, 3), 150m, "DW/1", "R/2", "Zwrot towaru")).Value;

        e.Pozycje.Select(p => p.KwotaWKsiedze).ShouldBe([1000.00m, -150.00m]);
        e.Suma.ShouldBe(850.00m);

        var bezDanych = Utworz(RodzajEwidencjiSprzedazy.KasaRejestrujaca, new DanePozycjiEwidencjiSprzedazy("korekta", new DateOnly(2026, 2, 3), 150m));
        bezDanych.Error.Details!.Keys.ShouldBe(["pozycje[0].numer", "pozycje[0].oznaczenieRaportu", "pozycje[0].przyczyna"], ignoreOrder: true);
    }

    [Fact]
    public void Raport_miesieczny_na_koniec_miesiaca_i_nie_laczy_sie_z_dobowymi()
    {
        Utworz(RodzajEwidencjiSprzedazy.KasaRejestrujaca, new DanePozycjiEwidencjiSprzedazy("miesieczny", new DateOnly(2026, 2, 27), 10m, "M/2")).Error.Details!.Keys.ShouldContain("pozycje[0].data");
        Utworz(RodzajEwidencjiSprzedazy.KasaRejestrujaca, new DanePozycjiEwidencjiSprzedazy("miesieczny", new DateOnly(2026, 2, 28), 10m, "M/2")).IsSuccess.ShouldBeTrue();
        Utworz(
            RodzajEwidencjiSprzedazy.KasaRejestrujaca,
            new("miesieczny", new DateOnly(2026, 2, 28), 10m, "M/2"),
            new("dobowy", new DateOnly(2026, 2, 2), 10m, "R/1")).Error.Details!.Keys.ShouldContain("pozycje");
    }

    [Fact]
    public void Wpisana_ewidencja_jest_niezmienialna_az_do_zwolnienia_wpisow()
    {
        var e = Utworz(RodzajEwidencjiSprzedazy.ZestawienieSprzedazy, new DanePozycjiEwidencjiSprzedazy("sprzedaz", new DateOnly(2026, 2, 3), 10m)).Value;
        e.PowiazZWpisami([]).Error.Code.ShouldBe("kpir.ewidencja_pusta");
        e.PowiazZWpisami([Guid.CreateVersion7()]).IsSuccess.ShouldBeTrue();

        e.Zmien([], null, Rodzaje).Error.Code.ShouldBe("kpir.ewidencja_wpisana");
        e.MoznaUsunac().IsFailure.ShouldBeTrue();
        e.PowiazZWpisami([Guid.CreateVersion7()]).IsFailure.ShouldBeTrue();

        e.ZwolnijWpisy();
        e.Zmien([], "poprawka", Rodzaje).IsSuccess.ShouldBeTrue();
        e.Suma.ShouldBe(0m);
    }

    [Fact]
    public void Faktura_kasowa_liczy_uregulowanie_i_date_przychodu_najpozniej_po_dwoch_latach()
    {
        var f = FakturaKasowaKpir.Utworz(
            new FakturaKasowaId(Guid.CreateVersion7()), Tenant,
            new DaneFakturyKasowej(new DateOnly(2026, 1, 15), "FV/1/2026", "ABC sp. z o.o.", 1230m,
                [new(new DateOnly(2028, 3, 1), 230m), new(new DateOnly(2026, 2, 1), 1000m)]),
            Teraz).Value;

        f.Uregulowania.Select(u => u.Data).ShouldBe([new DateOnly(2026, 2, 1), new DateOnly(2028, 3, 1)]);
        f.Uregulowano.ShouldBe(1230.00m);
        f.DataUregulowania.ShouldBe(new DateOnly(2028, 3, 1));
        f.DataPrzychodu(f.Uregulowania[0], 2).ShouldBe(new DateOnly(2026, 2, 1));
        f.DataPrzychodu(f.Uregulowania[1], 2).ShouldBe(new DateOnly(2028, 1, 15));

        f.Zmien(new DaneFakturyKasowej(new DateOnly(2026, 1, 15), "FV/1/2026", null, 100m, [new(new DateOnly(2026, 2, 1), 40m)])).IsSuccess.ShouldBeTrue();
        f.DataUregulowania.ShouldBeNull();
        f.Pozostalo.ShouldBe(60.00m);

        var nadplata = f.Zmien(new DaneFakturyKasowej(new DateOnly(2026, 1, 15), " ", null, 100m, [new(new DateOnly(2026, 2, 1), 140m)]));
        nadplata.Error.Details!.Keys.ShouldBe(["numer", "uregulowania"], ignoreOrder: true);
    }

    [Fact]
    public void Metoda_kasowa_sprawdza_limit_i_termin_oswiadczenia_z_reguly()
    {
        MetodaKasowaKpir Nowa(DaneMetodyKasowej d) =>
            MetodaKasowaKpir.Utworz(new MetodaKasowaKpirId(Guid.CreateVersion7()), Tenant, 2026, d, Regula, Teraz).Value;

        Nowa(new(2_000_000m, new DateOnly(2026, 2, 20), false, null, null)).DataOswiadczenia.ShouldBe(new DateOnly(2026, 2, 20));
        Nowa(new(10m, null, true, null, null)).Kontynuacja.ShouldBeTrue();

        var id = new MetodaKasowaKpirId(Guid.CreateVersion7());
        MetodaKasowaKpir.Utworz(id, Tenant, 2026, new(2_000_000.01m, new DateOnly(2026, 2, 1), false, null, null), Regula, Teraz).Error.Code.ShouldBe("kpir.metoda_kasowa_limit");
        MetodaKasowaKpir.Utworz(id, Tenant, 2026, new(10m, new DateOnly(2026, 2, 21), false, null, null), Regula, Teraz).Error.Code.ShouldBe("kpir.metoda_kasowa_termin");
        MetodaKasowaKpir.Utworz(id, Tenant, 2026, new(10m, null, false, null, null), Regula, Teraz).Error.Code.ShouldBe("kpir.metoda_kasowa_niepoprawna");

        // Rozpoczęcie działalności w trakcie roku: do 20. dnia miesiąca następnego; w grudniu — do końca roku (art. 14c ust. 1 pkt 3).
        Regula.TerminOswiadczenia(2026, new DateOnly(2026, 5, 10)).ShouldBe(new DateOnly(2026, 6, 20));
        Regula.TerminOswiadczenia(2026, new DateOnly(2026, 12, 3)).ShouldBe(new DateOnly(2026, 12, 31));
        Nowa(new(0m, new DateOnly(2026, 6, 20), false, new DateOnly(2026, 5, 10), null)).RozpoczecieDzialalnosci.ShouldBe(new DateOnly(2026, 5, 10));
    }
}
