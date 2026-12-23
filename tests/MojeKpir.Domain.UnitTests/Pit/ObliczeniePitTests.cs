using MojeKpir.Domain.Pit;

namespace MojeKpir.Domain.UnitTests.Pit;

/// <summary>Podatek wg art. 27 ust. 1 i art. 30c ustawy o PIT (Dz.U. 2026 poz. 592) oraz straty wg art. 9 ust. 3.</summary>
public sealed class ObliczeniePitTests
{
    private static readonly ZasadyPit Zasady = new(new([new(0m, 12m, -3600m), new(120_000m, 32m, 10_800m)]), new(19m), new(14_100m));
    private static readonly StratyPit ZasadyStrat = new(5, 50m, 5_000_000m);

    private static KwotyPit Oblicz(
        IFormaPodatkuPit forma, decimal przychod, decimal koszty = 0m, decimal straty = 0m, decimal spoleczne = 0m, decimal zdrowotna = 0m, decimal inne = 0m, decimal odPodatku = 0m) =>
        KwotyPit.Oblicz(forma, new(przychod, koszty, straty, spoleczne, zdrowotna, inne, odPodatku), Zasady);

    [Theory]
    [InlineData(0, 0)]
    [InlineData(30_000, 0)]
    [InlineData(30_005, 1)]
    [InlineData(100_000, 8_400)]
    [InlineData(120_000, 10_800)]
    [InlineData(120_010, 10_803)]
    [InlineData(200_000, 36_400)]
    public void Skala_podatkowa(int podstawa, int podatek) => Oblicz(new FormaSkalaPit(), podstawa).Podatek.ShouldBe(podatek);

    [Fact]
    public void Podatek_wg_skali_nie_maleje_i_nie_przeskakuje_na_progu()
    {
        var forma = new FormaSkalaPit();
        var poprzedni = 0m;
        for (var p = 0m; p <= 150_000m; p += 7m)
        {
            var podatek = forma.Podatek(p, Zasady);
            (podatek - poprzedni).ShouldBeInRange(0m, 7m * 0.32m);
            poprzedni = podatek;
        }
    }

    [Fact]
    public void Liniowy_odlicza_zdrowotna_do_limitu_a_skala_wcale()
    {
        var l = Oblicz(new FormaLiniowyPit(), 150_000m, 20_000m, spoleczne: 10_000m, zdrowotna: 16_000m);
        (l.Dochod, l.Zdrowotna, l.Podstawa, l.Podatek).ShouldBe((130_000m, 14_100m, 105_900m, 20_121m));
        Oblicz(new FormaSkalaPit(), 100_000m, zdrowotna: 16_000m).Zdrowotna.ShouldBe(0m);
        Should.Throw<ArgumentException>(() => KwotyPit.Oblicz(new FormaLiniowyPit(), new(1m, 0m, 0m, 0m, 0m, 0m, 0m), Zasady with { LimitZdrowotnej = null }));
    }

    [Fact]
    public void Odliczenia_nie_przekraczaja_dochodu_ani_podatku()
    {
        var k = Oblicz(new FormaSkalaPit(), 10_000m, straty: 8_000m, spoleczne: 5_000m, inne: 3_000m);
        (k.Straty, k.SkladkiSpoleczne, k.OdliczeniaOdDochodu, k.Podstawa).ShouldBe((8_000m, 2_000m, 0m, 0m));
        var strata = Oblicz(new FormaSkalaPit(), 1_000m, 5_000m, straty: 100m);
        (strata.Dochod, strata.Straty, strata.Podatek).ShouldBe((-4_000m, 0m, 0m));
        var ulga = Oblicz(new FormaSkalaPit(), 40_000m, odPodatku: 9_000m);
        (ulga.PodatekObliczony, ulga.OdliczeniaOdPodatku, ulga.Podatek).ShouldBe((1_200m, 1_200m, 0m));
    }

    [Fact]
    public void Podstawa_i_podatek_zaokraglaja_sie_do_pelnych_zlotych()
    {
        var k = Oblicz(new FormaLiniowyPit(), 1_000.50m);
        (k.Podstawa, k.Podatek).ShouldBe((1_001m, 190m));
        Oblicz(new FormaLiniowyPit(), 1_000.49m).Podstawa.ShouldBe(1_000m);
    }

    [Fact]
    public void Strata_odlicza_sie_jednorazowo_do_limitu_albo_po_polowie()
    {
        var mala = new StrataPit(2024, 20_000m, 0m, new Dictionary<int, decimal>());
        mala.LimitRoku(2025, ZasadyStrat).ShouldBe(20_000m);
        mala.LimitRoku(2024, ZasadyStrat).ShouldBe(0m);
        mala.LimitRoku(2029, ZasadyStrat).ShouldBe(20_000m);
        mala.LimitRoku(2030, ZasadyStrat).ShouldBe(0m);

        // 12 mln: raz do 5 mln nie daje więcej niż połowa (6 mln).
        new StrataPit(2024, 12_000_000m, 0m, new Dictionary<int, decimal>()).LimitRoku(2025, ZasadyStrat).ShouldBe(6_000_000m);

        var czesc = new StrataPit(2024, 8_000_000m, 0m, new Dictionary<int, decimal> { [2025] = 5_000_000m });
        (czesc.Pozostalo, czesc.LimitRoku(2025, ZasadyStrat), czesc.LimitRoku(2026, ZasadyStrat)).ShouldBe((3_000_000m, 5_000_000m, 3_000_000m));
        var wczesniej = new StrataPit(2024, 9_000_000m, 1_000_000m, new Dictionary<int, decimal> { [2026] = 5_000_000m });
        wczesniej.LimitRoku(2027, ZasadyStrat).ShouldBe(3_000_000m);
    }
}
