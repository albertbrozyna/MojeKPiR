using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Domain.UnitTests.Zus;

/// <summary>Kwoty kontrolne: składki 2026 r. ogłaszane przez ZUS (pełne 1926,76 zł, preferencyjne 456,18 zł z chorobowym; zdrowotna co najmniej 432,54 zł).</summary>
public sealed class SkladkiZusTests
{
    private static readonly ZasadySkladekZus Zasady = new(19.52m, 8m, 2.45m, 1.67m, 0.40m, 8.12m, 60m, 30m, 30m, 250m, 20, 6, 24, new(120_000m, 0.5m, 30, 60, 36, 60));
    private static readonly KwotyRoczneZus Kwoty = new(4806m, 9420m);
    private static readonly FunduszeZus Fundusze = new(1.0m, 1.45m);
    private static readonly ZasadyZdrowotnej Dochod = new(new(4806m, 100m, 9m, 4.9m, 9m, 4), null);
    private static readonly ZasadyZdrowotnej Przychod = new(null, new(9228.64m, 9m, 4, [new(60_000m, 60m), new(300_000m, 100m), new(null, 180m)]));

    private static NajnizszaPodstawaZus Podstawa(IWariantSkladekSpolecznych w, DaneRokuPoprzedniegoZus? poprzedni = null) => w.Podstawa(new(2026, Kwoty, Zasady, poprzedni));

    private static SkladkiSpoleczne Oblicz(
        IWariantSkladekSpolecznych w, int dni = 30, decimal? zadeklarowana = null, bool chorobowe = true, decimal? wypadkowa = null, bool bezFunduszy = false, decimal odPoczatku = 0m) =>
        SkladkiSpoleczne.Oblicz(new(new(w, dni, 30), Podstawa(w), zadeklarowana, chorobowe, wypadkowa, bezFunduszy, odPoczatku), Zasady, Kwoty, Fundusze);

    [Fact]
    public void Pelny_zus_2026_z_chorobowym_i_funduszami()
    {
        var s = Oblicz(new PelnyZus());
        s.ShouldBe(new SkladkiSpoleczne(5652m, 1103.27m, 452.16m, 138.47m, 94.39m, 56.52m, 81.95m));
        (s.Razem, s.Fundusze, s.Razem + s.Fundusze).ShouldBe((1788.29m, 138.47m, 1926.76m));
    }

    [Fact]
    public void Preferencyjny_zus_2026_bez_funduszy()
    {
        var s = Oblicz(new PreferencyjnyZus());
        (s.Podstawa, s.Razem, s.Fundusze).ShouldBe((1441.80m, 456.18m, 0m));
        Oblicz(new PreferencyjnyZus(), chorobowe: false).Razem.ShouldBe(420.86m);
    }

    [Fact]
    public void Ulga_na_start_i_wakacje_nie_daja_skladek_a_wiek_zwalnia_z_funduszy()
    {
        Oblicz(new UlgaNaStartZus(), dni: 0).ShouldBe(SkladkiSpoleczne.Brak);
        Oblicz(new WakacjeSkladkowe()).ShouldBe(SkladkiSpoleczne.Brak);
        Oblicz(new PelnyZus(), bezFunduszy: true).Fundusze.ShouldBe(0m);
    }

    [Fact]
    public void Niepelny_miesiac_zmniejsza_podstawe_proporcjonalnie_a_fundusze_liczy_sie_wg_pelnego_miesiaca()
    {
        var s = Oblicz(new PelnyZus(), dni: 10);
        (s.Podstawa, s.Emerytalna, s.FunduszPracy).ShouldBe((1884m, 367.76m, 18.84m));
        Oblicz(new PreferencyjnyZus(), dni: 10).Fundusze.ShouldBe(0m);
    }

    [Fact]
    public void Zadeklarowana_podstawa_podnosi_skladki_a_roczny_limit_dotyczy_tylko_emerytalnej_i_rentowej()
    {
        Oblicz(new PelnyZus(), zadeklarowana: 1000m).Podstawa.ShouldBe(5652m);
        var s = Oblicz(new PelnyZus(), zadeklarowana: 30_000m, odPoczatku: 280_000m); // limit roczny 282 600, chorobowe do 23 550
        (s.Podstawa, s.Emerytalna, s.Rentowa, s.Chorobowa, s.Wypadkowa).ShouldBe((30_000m, 507.52m, 208m, 576.98m, 501m));
        Oblicz(new PelnyZus(), odPoczatku: 300_000m).Emerytalna.ShouldBe(0m);
        Oblicz(new PelnyZus(), wypadkowa: 3.33m).Wypadkowa.ShouldBe(188.21m);
    }

    [Fact]
    public void Maly_zus_plus_liczy_podstawe_z_dochodu_w_granicach_i_ostrzega_gdy_warunki_niespelnione()
    {
        var w = new MalyZusPlus();
        Podstawa(w, new(100_000m, 60_000m, 365)).ShouldBe(new(2465.76m)); // 60000 × 30 / 365 = 4931,51 × 0,5 = 2465,755
        Podstawa(w, new(100_000m, -5m, 365)).Podstawa.ShouldBe(1441.80m);
        Podstawa(w, new(119_000m, 119_000m, 200)).ShouldBe(new(5652m, "zus.ostrzezenie.mzp_limit"));
        Podstawa(w, new(60_000m, 1m, 59)).ShouldBe(new(5652m, "zus.ostrzezenie.mzp_dni"));
        Podstawa(w).ShouldBe(new(5652m, "zus.ostrzezenie.mzp_brak_danych"));
    }

    [Theory]
    [InlineData("1000", "432.54", "432.54")]
    [InlineData("8000", "720.00", "432.54")]
    [InlineData("10000", "900.00", "490.00")]
    [InlineData("-500", "432.54", "432.54")]
    public void Zdrowotna_od_dochodu(string dochod, string skala, string liniowy)
    {
        var d = Dec(dochod);
        new ZdrowotnaSkala().Miesieczna(d, Dochod).Skladka.ShouldBe(Dec(skala));
        new ZdrowotnaLiniowy().Miesieczna(d, Dochod).Skladka.ShouldBe(Dec(liniowy));
    }

    [Theory]
    [InlineData("60000.00", "498.35")]
    [InlineData("60000.01", "830.58")]
    [InlineData("300000.00", "830.58")]
    [InlineData("300000.01", "1495.04")]
    public void Zdrowotna_ryczalt_wg_progow(string przychod, string skladka) => new ZdrowotnaRyczalt().Miesieczna(Dec(przychod), Przychod).Skladka.ShouldBe(Dec(skladka));

    [Fact]
    public void Zdrowotna_roczna_ma_minimum_za_miesiace_podlegania()
    {
        new ZdrowotnaSkala().Roczna(10_000m, 12, Dochod).ShouldBe(new(10_000m, 57_672m, 5190.48m));
        new ZdrowotnaSkala().Roczna(10_000m, 2, Dochod).Skladka.ShouldBe(900m);
        new ZdrowotnaRyczalt().Roczna(100_000m, 12, Przychod).Podstawa.ShouldBe(110_743.68m);
    }

    [Fact]
    public void Dochod_miesiaca_rozlicza_strate_narastajaco()
    {
        var rok = new WynikRokuZus(2026, [new(1000m, 400m, 100m, 1000m), new(0m, 700m, 0m), new(1000m, 0m, 0m, 1000m), .. Enumerable.Repeat(new WynikMiesiacaZus(0m, 0m, 0m), 9)]);
        Enumerable.Range(1, 4).Select(rok.DochodMiesiaca).ShouldBe([500m, 0m, 300m, 0m]);
        rok.PrzychodOdPoczatku(3).ShouldBe(1900m);
    }

    /// <summary>Własność: dochody miesięczne sumują się do największego dotychczasowego dochodu narastającego, więc składka nigdy nie jest liczona dwa razy od tej samej kwoty.</summary>
    [Fact]
    public void Suma_dochodow_miesiecznych_rowna_sie_maksimum_dochodu_narastajacego()
    {
        var los = new Random(20261223);
        for (var proba = 0; proba < 500; proba++)
        {
            var miesiace = Enumerable.Range(0, 12).Select(_ => new WynikMiesiacaZus(los.Next(0, 2_000_000) / 100m, los.Next(0, 2_000_000) / 100m, los.Next(0, 200_000) / 100m)).ToList();
            var rok = new WynikRokuZus(2026, miesiace);
            var narastajaco = 0m;
            var maks = 0m;
            foreach (var m in miesiace)
            {
                narastajaco += m.Przychod - m.Koszty - m.SkladkiSpoleczne;
                maks = Math.Max(maks, narastajaco);
            }

            Enumerable.Range(1, 12).Sum(rok.DochodMiesiaca).ShouldBe(maks);
        }
    }

    [Fact]
    public void Podzial_wplaty_zawsze_sumuje_sie_do_kwoty()
    {
        var nalezne = new PodzialPlatnosciZus(1788.29m, 720m, 138.47m);
        PodzialPlatnosciZus.Proporcjonalnie(nalezne.Razem, nalezne).ShouldBe(nalezne);
        PodzialPlatnosciZus.Proporcjonalnie(10m, new(0m, 0m, 0m)).ShouldBeNull();
        for (var grosze = 1; grosze < 5000; grosze += 7)
        {
            var p = PodzialPlatnosciZus.Proporcjonalnie(grosze / 100m, nalezne)!;
            p.Razem.ShouldBe(grosze / 100m);
            new[] { p.Spoleczne, p.Zdrowotna, p.Fundusze }.ShouldAllBe(k => k >= 0m);
        }
    }

    [Fact]
    public void Zatwierdzenie_korekta_ustawienia_i_wplata_sprawdzaja_dane()
    {
        var firma = new TenantId(Guid.CreateVersion7());
        var teraz = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        var kwoty = new KwotySkladekZus("Pelny", "Skala", 30, Oblicz(new PelnyZus()), 0m, 4806m, 432.54m);
        SkladkiZusId Id() => new(Guid.CreateVersion7());
        var pierwsza = SkladkiZus.Zatwierdz(Id(), firma, new DateOnly(2026, 11, 1), null, kwoty, null, teraz).Value;
        (pierwsza.Wersja, pierwsza.Razem).ShouldBe((1, 2359.30m));
        SkladkiZus.Zatwierdz(Id(), firma, pierwsza.Miesiac, pierwsza, kwoty with { }, "x", teraz).Error.Code.ShouldBe("zus.skladki_bez_zmian");
        SkladkiZus.Zatwierdz(Id(), firma, pierwsza.Miesiac, pierwsza, kwoty with { Zdrowotna = 500m }, " ", teraz).Error.Code.ShouldBe("zus.skladki_niepoprawne");
        SkladkiZus.Zatwierdz(Id(), firma, pierwsza.Miesiac, pierwsza, kwoty with { Zdrowotna = 500m }, "Nowy koszt", teraz).Value.Wersja.ShouldBe(2);

        Domain.SharedKernel.Results.Result<UstawieniaZus> Ustaw(DateOnly od, DaneUstawienZus d) => UstawieniaZus.Utworz(new(Guid.CreateVersion7()), firma, od, d, Zasady);
        var od = new DateOnly(2026, 1, 1);
        Ustaw(od, DaneUstawienZus.Domyslne).IsSuccess.ShouldBeTrue();
        Ustaw(od.AddDays(1), DaneUstawienZus.Domyslne).IsFailure.ShouldBeTrue();
        Ustaw(od, DaneUstawienZus.Domyslne with { StopaWypadkowa = 9m }).IsFailure.ShouldBeTrue();
        Ustaw(od, DaneUstawienZus.Domyslne with { ZdrowotnaWgPoprzedniegoRoku = true }).IsFailure.ShouldBeTrue();

        Domain.SharedKernel.Results.Result<PlatnoscZus> Wplata(DateOnly data, decimal kwota, PodzialPlatnosciZus? p) =>
            PlatnoscZus.Utworz(new(Guid.CreateVersion7()), firma, data, od, RodzajPlatnosciZus.Skladki, kwota, p, null, new DateOnly(2026, 12, 20), teraz);
        Wplata(od, 10m, new(5m, 5m, 0m)).IsSuccess.ShouldBeTrue();
        Wplata(od, 10m, new(5m, 4m, 0m)).IsFailure.ShouldBeTrue();
        Wplata(od, 10m, null).IsFailure.ShouldBeTrue();
        Wplata(new DateOnly(2026, 12, 21), 10m, new(5m, 5m, 0m)).IsFailure.ShouldBeTrue();
    }

    private static decimal Dec(string s) => decimal.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
}
