using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Domain.UnitTests.Pit;

/// <summary>Symulator form (09c): ryczałt wg art. 11–12 ustawy z 20.11.1998 (Dz.U. 2025 poz. 843), skala i liniowy wg 09b.</summary>
public sealed class SymulacjaPitTests
{
    private static readonly ZasadySymulacjiPit Zasady = new(
        new ZasadyPit(new([new(0m, 12m, -3600m), new(120_000m, 32m, 10_800m)]), new(19m), new(14_100m)),
        new RyczaltPit([new("12", 12m), new("8_5_12_5", 8.5m, 100_000m, 12.5m), new("3", 3m)], 50m, 8_517_200m),
        new ZasadyZdrowotnej(new(4806m, 100m, 9m, 4.9m, 9m, 4), new(9228.64m, 9m, 4, [new(60_000m, 60m), new(300_000m, 100m), new(null, 180m)])));

    private static DaneSymulacjiPit Dane(decimal przychod, decimal koszty = 0m, decimal spoleczne = 0m, decimal fundusze = 0m, decimal odPodatku = 0m, params UdzialStawki[] stawki) =>
        new(przychod, koszty, spoleczne, fundusze, 12, 0m, 0m, odPodatku, stawki.Length == 0 ? [new("12", 100m)] : stawki);

    [Fact]
    public void Ryczalt_odlicza_spoleczne_i_polowe_zdrowotnej_bez_kosztow()
    {
        var w = new SymulacjaRyczalt().Oblicz(Dane(200_000m, koszty: 50_000m, spoleczne: 20_000m), Zasady);

        // Zdrowotna: przychód 180 000 → 100% z 9228,64 × 12 × 9% = 9966,93; połowa 4983,47; podstawa 175 016,53 → 175 017; 12% = 21 002,04 → 21 002.
        (w.SkladkaZdrowotna, w.OdliczonaZdrowotna, w.Podstawa, w.Podatek).ShouldBe((9966.93m, 4983.47m, 175_017m, 21_002m));
        w.Obciazenie.ShouldBe(50_968.93m);
        w.DoDyspozycji.ShouldBe(99_031.07m);
    }

    [Fact]
    public void Ryczalt_dzieli_odliczenia_miedzy_stawki_i_stosuje_prog()
    {
        var w = new SymulacjaRyczalt().Oblicz(Dane(250_000m, stawki: [new("8_5_12_5", 80m), new("3", 20m)]), Zasady);

        // Podstawa 250 000 − 4983,47 = 245 016,53: 80% = 196 013, 20% = 49 003. Podatek 8500 + 12,5% × 96 013 + 3% × 49 003 = 21 971,72 → 21 972.
        (w.Podstawa, w.Podatek).ShouldBe((245_016m, 21_972m));
    }

    [Fact]
    public void Skala_i_liniowy_licza_jak_rozliczenie_roczne()
    {
        var dane = Dane(300_000m, koszty: 60_000m, spoleczne: 20_000m, fundusze: 2_000m, odPodatku: 1_000m);
        var skala = new SymulacjaSkala().Oblicz(dane, Zasady);
        var liniowy = new SymulacjaLiniowy().Oblicz(dane, Zasady);

        // Dochód po składkach 218 000. Skala: 9% = 19 620; 10 800 + 32% × 98 000 = 42 160 − 1000. Liniowy: 4,9% = 10 682; 19% × 207 318 = 39 390,42.
        (skala.SkladkaZdrowotna, skala.OdliczonaZdrowotna, skala.Podstawa, skala.Podatek).ShouldBe((19_620m, 0m, 218_000m, 41_160m));
        (liniowy.SkladkaZdrowotna, liniowy.OdliczonaZdrowotna, liniowy.Podstawa, liniowy.Podatek).ShouldBe((10_682m, 10_682m, 207_318m, 39_390m));
        liniowy.Ostrzezenia.ShouldBe(["pit.symulacja.bez_odliczen_od_podatku"]);
    }

    [Fact]
    public void Limit_zdrowotnej_i_limit_ryczaltu_ostrzegaja()
    {
        var liniowy = new SymulacjaLiniowy().Oblicz(Dane(400_000m), Zasady);
        (liniowy.SkladkaZdrowotna, liniowy.OdliczonaZdrowotna).ShouldBe((19_600m, 14_100m));
        liniowy.Ostrzezenia.ShouldContain("pit.symulacja.limit_zdrowotnej");
        new SymulacjaRyczalt().Oblicz(Dane(8_517_200m), Zasady).Ostrzezenia.ShouldNotContain("pit.symulacja.limit_ryczaltu");
        new SymulacjaRyczalt().Oblicz(Dane(8_517_200.01m), Zasady).Ostrzezenia.ShouldContain("pit.symulacja.limit_ryczaltu");
    }

    /// <summary>Niezmienniki dla wielu danych: podatek nieujemny, zero przy braku przychodu, obciążenie jest sumą składników.</summary>
    [Fact]
    public void Obciazenie_jest_suma_skladnikow_a_bez_przychodu_nie_ma_podatku()
    {
        IFormaSymulacjiPit[] formy = [new SymulacjaSkala(), new SymulacjaLiniowy(), new SymulacjaRyczalt()];
        foreach (var f in formy)
        {
            f.Oblicz(Dane(0m, koszty: 5_000m, spoleczne: 1_000m), Zasady).Podatek.ShouldBe(0m);
            var poprzedni = 0m;
            for (var przychod = 0m; przychod <= 1_000_000m; przychod += 7_333.33m)
            {
                var d = Dane(przychod, koszty: 10_000m, spoleczne: 15_000m, fundusze: 1_500m);
                var w = f.Oblicz(d, Zasady);
                w.Podatek.ShouldBeGreaterThanOrEqualTo(0m);
                w.Obciazenie.ShouldBe(w.Podatek + w.SkladkaZdrowotna + 16_500m);
                (w.DoDyspozycji + w.Obciazenie + d.Koszty).ShouldBe(przychod);
                w.Podatek.ShouldBeGreaterThanOrEqualTo(poprzedni - 1_000m, $"{f.Forma} {przychod}"); // skok składki zdrowotnej przy ryczałcie zmniejsza podstawę
                poprzedni = w.Podatek;
            }
        }
    }
}
