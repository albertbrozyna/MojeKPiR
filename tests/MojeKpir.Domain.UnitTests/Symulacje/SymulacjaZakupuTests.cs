using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SrodkiTrwale;
using MojeKpir.Domain.Symulacje;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Domain.UnitTests.Symulacje;

/// <summary>Symulator zakupu (etap 21, ADR-110): przepływy finansowań i wpływ kosztu na podatek oraz składkę zdrowotną.</summary>
public sealed class SymulacjaZakupuTests
{
    private static readonly DateOnly Data = new(2026, 11, 10);

    private static readonly ZasadySymulacjiPit Zasady = new(
        new ZasadyPit(new([new(0m, 12m, -3600m), new(120_000m, 32m, 10_800m)]), new(19m), new(14_100m)),
        new RyczaltPit([new("12", 12m)], 50m, 8_517_200m),
        new ZasadyZdrowotnej(new(4806m, 100m, 9m, 4.9m, 9m, 4), new(9228.64m, 9m, 4, [new(60_000m, 60m), new(300_000m, 100m), new(null, 180m)])));

    private static DaneSymulacjiPit Dane(decimal przychod) => new(przychod, 0m, 0m, 0m, 12, 0m, 0m, 0m, [new("12", 100m)]);

    private static List<PozycjaPlanuAmortyzacji> Jednorazowo(decimal kwota) => [new(2026, 11, kwota, kwota, 0m)];

    private static readonly WarunkiFinansowania Gotowka = new();

    [Fact]
    public void Gotowka_oszczedza_podatek_i_zdrowotna_od_kosztu()
    {
        var p = new PrzedmiotZakupu(Data, 10_000m, 23m, 100m);
        var g = new ZakupZaGotowke();
        var w = SymulacjaZakupu.Oblicz(p, g.Przeplywy(p, Gotowka), Jednorazowo(10_000m), 10_000m, 2, new SymulacjaSkala(), Dane(100_000m), Zasady);

        // 12% i 9% z 10 000 zł kosztu; VAT wraca w całości.
        (w.Zaplata, w.VatOdliczony, w.Koszt, w.MniejPodatku, w.MniejZdrowotnej).ShouldBe((12_300m, 2_300m, 10_000m, 1_200m, 900m));
        w.KosztPoPodatkach.ShouldBe(7_900m);
        w.Lata.Select(r => r.Koszt).ShouldBe([10_000m, 0m]);
        w.KosztPozniej.ShouldBe(0m);
    }

    [Fact]
    public void Bez_odliczenia_vat_podatek_jest_w_wartosci_poczatkowej_a_ryczalt_nie_oszczedza()
    {
        var p = new PrzedmiotZakupu(Data, 10_000m, 23m, 0m);
        new ZakupZaGotowke().Amortyzacja(p, Gotowka)!.Wartosc.ShouldBe(12_300m);
        var w = SymulacjaZakupu.Oblicz(p, new ZakupZaGotowke().Przeplywy(p, Gotowka), Jednorazowo(12_300m), 12_300m, 1, new SymulacjaRyczalt(), Dane(100_000m), Zasady);
        (w.Koszt, w.MniejPodatku, w.MniejZdrowotnej, w.KosztPoPodatkach).ShouldBe((12_300m, 0m, 0m, 12_300m));
    }

    [Fact]
    public void Odpisy_po_horyzoncie_sa_pokazane_osobno_a_strata_oznaczona()
    {
        var p = new PrzedmiotZakupu(Data, 60_000m, 23m, 100m);
        List<PozycjaPlanuAmortyzacji> plan = [new(2026, 12, 20_000m, 20_000m, 40_000m), new(2027, 12, 20_000m, 40_000m, 20_000m), new(2028, 12, 20_000m, 60_000m, 0m)];
        var w = SymulacjaZakupu.Oblicz(p, new ZakupZaGotowke().Przeplywy(p, Gotowka), plan, 60_000m, 2, new SymulacjaLiniowy(), Dane(15_000m), Zasady);
        (w.Koszt, w.KosztPozniej).ShouldBe((40_000m, 20_000m));
        w.Lata.ShouldAllBe(r => r.Strata);
    }

    [Fact]
    public void Kredyt_prowizja_zwieksza_wartosc_a_kosztem_sa_odsetki()
    {
        var p = new PrzedmiotZakupu(Data, 10_000m, 23m, 100m);
        var warunki = new WarunkiFinansowania(new WarunkiKredytu(300m, 200m, 12m, 12));
        var k = new ZakupNaKredyt();
        k.Amortyzacja(p, warunki)!.Wartosc.ShouldBe(10_200m);
        var ruchy = k.Przeplywy(p, warunki);

        ruchy.Count.ShouldBe(13);
        (ruchy[0].Miesiac, ruchy[0].Zaplata, ruchy[0].VatOdliczony, ruchy[0].Koszt).ShouldBe((new MiesiacAmortyzacji(2026, 11), 500m, 2_300m, 0m));

        // 12 000 zł na 12 rat po 1%: rata 1066,19, pierwsze odsetki 120,00.
        (ruchy[1].Miesiac, ruchy[1].Zaplata, ruchy[1].Koszt).ShouldBe((new MiesiacAmortyzacji(2026, 12), 1_066.19m, 120m));
        ruchy[2].Miesiac.ShouldBe(new MiesiacAmortyzacji(2027, 1));
        (ruchy.Skip(1).Sum(r => r.Zaplata) - ruchy.Sum(r => r.Koszt)).ShouldBe(12_000m);
    }

    [Fact]
    public void Leasing_operacyjny_auta_limituje_tylko_splate_wartosci()
    {
        // Auto 200 000 zł netto, VAT 50%: wartość 223 000 zł, limit 100 000 zł.
        var p = new PrzedmiotZakupu(Data, 200_000m, 23m, 50m, 100_000m);
        var l = new LeasingOperacyjny();
        var bezOdsetek = l.Przeplywy(p, new WarunkiFinansowania(Leasing: new(10m, 1m, 0m, 36)));
        (bezOdsetek[0].Zaplata, bezOdsetek[0].VatOdliczony, bezOdsetek[0].Koszt).ShouldBe((24_600m, 2_300m, 10_000m));
        bezOdsetek.Sum(r => r.Zaplata).ShouldBe(246_000m, 0.05m);
        bezOdsetek[^1].Koszt.ShouldBe(0m);
        bezOdsetek[^1].Miesiac.ShouldBe(new MiesiacAmortyzacji(2029, 11));

        // Pierwsze odsetki: 1% ze 180 000 = 1800 netto; w koszt idą całe z połową VAT (207), a spłata wartości w proporcji 100/223.
        var warunki = new WarunkiFinansowania(Leasing: new(10m, 1m, 12m, 36));
        var rata = l.Przeplywy(p, warunki)[1];
        var kapital = decimal.Round((rata.Zaplata / 1.23m) - 1_800m, 2);
        rata.Koszt.ShouldBe(2_007m + (kapital * 1.115m * 100m / 223m), 0.03m);

        l.Amortyzacja(p, warunki).ShouldBe(new SkladnikAmortyzowany(new DateOnly(2029, 11, 10), 2_230m, false));
        l.Amortyzacja(p, new WarunkiFinansowania(Leasing: new(10m, 0m, 12m, 36))).ShouldBeNull();
    }

    [Fact]
    public void Leasing_finansowy_placi_vat_od_razu_a_kosztem_sa_odsetki()
    {
        var p = new PrzedmiotZakupu(Data, 100_000m, 23m, 100m);
        var warunki = new WarunkiFinansowania(Leasing: new(20m, 1m, 12m, 24));
        var l = new LeasingFinansowy();
        var ruchy = l.Przeplywy(p, warunki);
        var odsetki = ruchy.Sum(r => r.Koszt);
        ruchy[1].Koszt.ShouldBe(800m);
        ruchy[0].VatOdliczony.ShouldBe(decimal.Round((100_000m + odsetki) * 0.23m, 2, MidpointRounding.AwayFromZero));
        ruchy.Sum(r => r.Zaplata).ShouldBe(100_000m + odsetki + ruchy[0].VatOdliczony);
        l.Amortyzacja(p, warunki)!.Wartosc.ShouldBe(100_000m);
    }

    [Fact]
    public void Limit_auta_dotyczy_tez_odpisow()
    {
        var p = new PrzedmiotZakupu(Data, 200_000m, 23m, 100m, 100_000m);
        var w = SymulacjaZakupu.Oblicz(p, new ZakupZaGotowke().Przeplywy(p, Gotowka), [new(2026, 12, 40_000m, 40_000m, 160_000m)], 200_000m, 1, new SymulacjaLiniowy(), Dane(500_000m), Zasady);
        w.Koszt.ShouldBe(20_000m);
    }
}
