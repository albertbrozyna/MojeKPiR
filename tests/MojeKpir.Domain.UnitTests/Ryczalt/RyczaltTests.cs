using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Ryczalt;

/// <summary>Ewidencja przychodów i ryczałt (ustawa Dz.U. 2025 poz. 843, art. 11, 12 i 21; ADR-038).</summary>
public sealed class RyczaltTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzis = new(2026, 12, 20);
    private static readonly StawkaRyczaltu[] Stawki = [new("12", 12m), new("8_5", 8.5m), new("8_5_12_5", 8.5m, 100_000m, 12.5m), new("3", 3m)];
    private static readonly RyczaltPit Zasady = new(Stawki, 50m, 8_517_200m);
    private static readonly ZasadyFakturyVat Vat = new(2, "OdSumyStawki", ["OdSumyStawki", "SumaPozycji"], ["zw"], 15000m, 15, 60);
    private static readonly StronaFaktury Strona = new("Firma", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");

    private static Dictionary<string, decimal> K(params (string Kod, decimal Kwota)[] kwoty) => kwoty.ToDictionary(k => k.Kod, k => k.Kwota);

    private static DaneWpisuEwidencji Dane(params (string Kod, decimal Kwota)[] kwoty) => new(new DateOnly(2026, 11, 5), "FV/1", K(kwoty));

    private static WpisEwidencji Wpis(params (string Kod, decimal Kwota)[] kwoty) => WpisEwidencji.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(kwoty), Stawki, Teraz).Value;

    private static Faktura Fv(MetodaLiczeniaFaktury metoda, params DanePozycjiFaktury[] pozycje) => Faktura.UtworzSzkic(
        new FakturaId(Guid.CreateVersion7()), Tenant, "FV", new DaneFaktury(Dzis, Dzis, Strona, Strona, null, metoda, MetodaSumowaniaVat.OdSumyStawki, pozycje), Vat, Teraz).Value;

    [Fact]
    public void Prog_stawki_dzieli_przychod_na_kolumny_takze_przy_minusie()
    {
        StopyRyczaltu.Kolumny(Stawki, K(("8_5_12_5", 90_000m)), K(("8_5_12_5", 30_000m), ("8_5", 5m))).ShouldBe(new Dictionary<string, decimal> { ["12_5"] = 20_000m, ["8_5"] = 10_005m }, true);
        StopyRyczaltu.Kolumny(Stawki, K(("8_5_12_5", 120_000m)), K(("8_5_12_5", -30_000m))).ShouldBe(new Dictionary<string, decimal> { ["12_5"] = -20_000m, ["8_5"] = -10_000m }, true);
        Should.Throw<ArgumentException>(() => StopyRyczaltu.Rozbij(Stawki, K(("99", 1m))));
    }

    [Fact]
    public void Wspolny_prog_dwoch_stawek_jest_niejasny_dopiero_po_przekroczeniu()
    {
        StawkaRyczaltu[] stawki = [.. Stawki, new("8_5_15", 8.5m, 100_000m, 15m)];
        StopyRyczaltu.Rozbij(stawki, K(("8_5_15", 120_000m))).ShouldBe(new Dictionary<decimal, decimal> { [15m] = 20_000m, [8.5m] = 100_000m }, true);
        StopyRyczaltu.NiejasnyProg(stawki, K(("8_5_15", 500_000m), ("8_5", 500_000m), ("8_5_12_5", 0m))).ShouldBeFalse();
        StopyRyczaltu.NiejasnyProg(stawki, K(("8_5_15", 40_000m), ("8_5_12_5", 60_000m))).ShouldBeFalse();
        StopyRyczaltu.NiejasnyProg(stawki, K(("8_5_15", 40_000m), ("8_5_12_5", 60_000.01m))).ShouldBeTrue();
    }

    [Fact]
    public void Ryczalt_dzieli_odliczenia_proporcjonalnie_i_zaokragla_do_zlotych()
    {
        var k = KwotyRyczaltu.Oblicz(new DaneRyczaltu(K(("12", 30_000m), ("8_5", 10_000m)), 1_000m, 2_000m, 2_001.01m, 0m), Zasady);
        (k.Przychod, k.Straty, k.SkladkiSpoleczne, k.Zdrowotna).ShouldBe((40_000m, 1_000m, 2_000m, 1_000.51m));
        k.Pozycje.Select(p => (p.Stopa, p.Odliczenia, p.Podstawa)).ShouldBe([(12m, 3_000.38m, 27_000m), (8.5m, 1_000.13m, 9_000m)]);
        k.Podatek.ShouldBe(4_005m); // 3240 + 765
        k.ShouldBe(KwotyRyczaltu.Oblicz(new DaneRyczaltu(K(("8_5", 10_000m), ("12", 30_000m)), 1_000m, 2_000m, 2_001.01m, 0m), Zasady));
    }

    [Fact]
    public void Odliczenia_przy_stawce_z_progiem_dziela_sie_wedlug_przychodow_z_obu_stop()
    {
        // 100 000 zł po 8,5% i 20 000 zł po 12,5%; odliczenie 12 000 zł w stosunku 5:1.
        var k = KwotyRyczaltu.Oblicz(new DaneRyczaltu(K(("8_5_12_5", 120_000m)), 0m, 12_000m, 0m, 0m), Zasady);
        k.Pozycje.Select(p => (p.Stopa, p.Przychod, p.Podstawa)).ShouldBe([(12.5m, 20_000m, 18_000m), (8.5m, 100_000m, 90_000m)]);
        k.Podatek.ShouldBe(9_900m);
    }

    [Fact]
    public void Odliczenia_nie_przekraczaja_przychodu_a_ujemna_stawka_nie_tworzy_podstawy()
    {
        var k = KwotyRyczaltu.Oblicz(new DaneRyczaltu(K(("12", 100.01m), ("3", -50m)), 90m, 500m, 100m, 0m), Zasady);
        (k.Przychod, k.Straty, k.SkladkiSpoleczne, k.Zdrowotna, k.Podstawa, k.Podatek).ShouldBe((50.01m, 90m, 10.01m, 0m, 0m, 0m));
        var los = new Random(16);
        for (var i = 0; i < 300; i++)
        {
            var dane = new DaneRyczaltu(K(("12", los.Next(0, 300_000) / 100m), ("8_5", los.Next(0, 300_000) / 100m), ("3", los.Next(0, 300) / 100m)), 0m, los.Next(0, 700_000) / 100m, 0m, 0m);
            var w = KwotyRyczaltu.Oblicz(dane, Zasady);
            w.Pozycje.Sum(p => p.Odliczenia).ShouldBe(Math.Min(dane.SkladkiSpoleczne, dane.Przychody.Values.Sum()));
            w.Pozycje.ShouldAllBe(p => p.Odliczenia >= 0m && p.Odliczenia <= p.Przychod);
        }
    }

    [Fact]
    public void Wpis_waliduje_dane_ksieguje_sie_raz_i_daje_sie_stornowac()
    {
        var zle = WpisEwidencji.Utworz(
            new(Guid.CreateVersion7()), Tenant, new DaneWpisuEwidencji(new DateOnly(1999, 1, 1), " ", K(("99", 1m), ("12", 1.001m)), true, KodKraju: "POL", IdentyfikatorKontrahenta: "1"), Stawki, Teraz);
        zle.Error.Details!.Keys.ShouldBe(["dataPrzychodu", "numerDowodu", "kodKraju", "identyfikatorKontrahenta", "kwoty.99", "kwoty.12"], ignoreOrder: true);
        WpisEwidencji.Utworz(new(Guid.CreateVersion7()), Tenant, Dane(("12", 0m)), Stawki, Teraz).Error.Details!.Keys.ShouldBe(["kwoty"]);

        var w = Wpis(("8_5_12_5", 150_000m));
        WpisEwidencji.Storno(new(Guid.CreateVersion7()), w, Dzis, "Pomyłka", Teraz).Error.Code.ShouldBe("ryczalt.wpis_roboczy");
        w.Zaksieguj(1, new DateOnly(2026, 11, 4), K(), Stawki, Teraz).Error.Code.ShouldBe("ryczalt.data_przyszla");
        w.Zaksieguj(1, Dzis, K(), Stawki, Teraz).IsSuccess.ShouldBeTrue();
        (w.Lp, w.DataWpisu, w.Razem, w.Kolumny["8_5"], w.Kolumny["12_5"]).ShouldBe((1, Dzis, 150_000m, 100_000m, 50_000m));
        w.Zmien(Dane(("12", 1m)), Stawki).Error.Code.ShouldBe("ryczalt.wpis_zaksiegowany");
        w.DomainEvents.OfType<WpisEwidencjiZaksiegowany>().ShouldHaveSingleItem();

        WpisEwidencji.Storno(new(Guid.CreateVersion7()), w, new DateOnly(2026, 11, 4), "x", Teraz).Error.Details!.Keys.ShouldBe(["data", "uzasadnienie"], ignoreOrder: true);
        var s = WpisEwidencji.Storno(new(Guid.CreateVersion7()), w, Dzis, "Pomyłka", Teraz).Value;
        s.Zaksieguj(2, Dzis, w.Kwoty, Stawki, Teraz).IsSuccess.ShouldBeTrue();
        (s.Razem, s.Kolumny["8_5"], s.Kolumny["12_5"], s.PowiazanyWpisId).ShouldBe((-150_000m, -100_000m, -50_000m, w.Id.Value));
        WpisEwidencji.Storno(new(Guid.CreateVersion7()), s, Dzis, "Pomyłka", Teraz).Error.Code.ShouldBe("ryczalt.storno_storna");
    }

    [Fact]
    public void Okres_zamyka_sie_i_otwiera_z_uzasadnieniem()
    {
        var o = OkresEwidencji.Utworz(new(Guid.CreateVersion7()), Tenant, 2026, 11, Teraz);
        o.Otworz("Poprawka", Teraz).Error.Code.ShouldBe("ryczalt.okres_otwarty");
        o.Zamknij(Teraz).IsSuccess.ShouldBeTrue();
        o.Zamknij(Teraz).Error.Code.ShouldBe("ryczalt.okres_juz_zamkniety");
        o.Otworz("abc", Teraz).Error.Details!.Keys.ShouldBe(["uzasadnienie"]);
        o.Otworz("Poprawka", Teraz).IsSuccess.ShouldBeTrue();
        o.Zamkniety.ShouldBeFalse();
    }

    [Fact]
    public void Zatwierdzenie_ryczaltu_tworzy_kolejne_wersje()
    {
        var okres = OkresPodatkowy.Miesieczny(2026, 11).Value;
        var kwoty = KwotyRyczaltu.Oblicz(new DaneRyczaltu(K(("12", 1_000m)), 0m, 0m, 0m, 0m), Zasady);
        var pierwsza = RyczaltOkresu.Zatwierdz(new(Guid.CreateVersion7()), Tenant, okres, null, kwoty, 20m, null, Teraz).Value;
        (pierwsza.Wersja, pierwsza.Kwota, pierwsza.Okres).ShouldBe((1, 100m, "2026-11"));
        RyczaltOkresu.Zatwierdz(new(Guid.CreateVersion7()), Tenant, okres, pierwsza, kwoty, 20m, "x", Teraz).Error.Code.ShouldBe("ryczalt.bez_zmian");
        RyczaltOkresu.Zatwierdz(new(Guid.CreateVersion7()), Tenant, okres, pierwsza, kwoty, 200m, null, Teraz).Error.Details!.Keys.ShouldBe(["uzasadnienie"]);
        var druga = RyczaltOkresu.Zatwierdz(new(Guid.CreateVersion7()), Tenant, okres, pierwsza, kwoty, 200m, "Korekta", Teraz).Value;
        (druga.Wersja, druga.Kwota).ShouldBe((2, 0m));
    }

    [Fact]
    public void Faktura_dzieli_sie_na_stawki_pozycji_i_zgadza_z_netto()
    {
        var f = Fv(MetodaLiczeniaFaktury.OdNetto, new("Usługa", "szt", 1, 100m, "23", null, "12"), new("Towar", "szt", 1, 50m, "23", null, "3"), new("Inna", "szt", 1, 10m, "8"));
        PodzialPrzychodu.Faktury(f, "8_5")!.ShouldBe(new Dictionary<string, decimal> { ["12"] = 100m, ["3"] = 50m, ["8_5"] = 10m }, true);
        PodzialPrzychodu.Faktury(f, null).ShouldBeNull();

        var brutto = Fv(MetodaLiczeniaFaktury.OdBrutto, new("A", "szt", 1, 10m, "23", null, "12"), new("B", "szt", 1, 10m, "23", null, "3"), new("C", "szt", 1, 10m, "23", null, "8_5"));
        PodzialPrzychodu.Faktury(brutto, null)!.Values.Sum().ShouldBe(brutto.NettoRazem);
    }

    [Fact]
    public void Korekta_ujmuje_roznice_i_zmiane_stawki_ryczaltu()
    {
        var f = Fv(MetodaLiczeniaFaktury.OdNetto, new("Usługa", "szt", 2, 100m, "23", null, "12"), new("Towar", "szt", 1, 50m, "23", null, "3"));
        f.Wystaw("FV/1", Vat, Teraz).IsSuccess.ShouldBeTrue();
        var k = Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", f, null, Dzis, Teraz).Value;
        k.Pozycje[0].StawkaRyczaltu.ShouldBe("12");
        k.Zmien(
            new DaneFaktury(Dzis, Dzis, Strona, Strona, null, MetodaLiczeniaFaktury.OdNetto, MetodaSumowaniaVat.OdSumyStawki,
                [new("Usługa", "szt", 1, 100m, "23", null, "12"), new("Towar", "szt", 1, 50m, "23", null, "8_5")], PrzyczynaKorekty: new("opust", CharakterPrzyczynyKorekty.Nastepcza, null)), Vat)
            .IsSuccess.ShouldBeTrue();
        PodzialPrzychodu.Faktury(k, null)!.ShouldBe(new Dictionary<string, decimal> { ["12"] = -100m, ["3"] = -50m, ["8_5"] = 50m }, true);
    }

    [Fact]
    public void Kwota_dzieli_sie_proporcjonalnie_bez_utraty_groszy()
    {
        PodzialPrzychodu.Proporcjonalnie(-10m, K(("12", 100m), ("3", 100m), ("8_5", 100m))).ShouldBe(new Dictionary<string, decimal> { ["12"] = -3.34m, ["3"] = -3.33m, ["8_5"] = -3.33m }, true);
        PodzialPrzychodu.Proporcjonalnie(5m, K()).ShouldBeEmpty();
    }
}
