using MojeKpir.Domain.Pojazdy;

namespace MojeKpir.Domain.UnitTests.Pojazdy;

/// <summary>Etap 10b-3 (ADR-115): harmonogram leasingu operacyjnego z warunków umowy.</summary>
public sealed class UmowaLeasinguTests
{
    private static UmowaLeasingu Umowa(decimal wartosc = 100_000m, decimal wstepna = 10_000m, decimal rata = 2400m, int raty = 36, decimal wykup = 20_000m) =>
        new("L/1", "Leasing SA", new DateOnly(2026, 1, 15), wartosc, wstepna, rata, raty, new DateOnly(2026, 1, 31), wykup, 23m);

    private static string[] Bledy(UmowaLeasingu u) => [.. u.Sprawdz().Error.Details!.Keys.Order(StringComparer.Ordinal)];

    [Theory]
    [InlineData(100_000, 10_000, 2400, 36, 20_000)]
    [InlineData(100_000, 0, 2777.78, 36, 0)]
    [InlineData(99_999.99, 4_500.50, 1833.33, 59, 999.99)]
    [InlineData(100_000, 10_000, 90_500, 1, 0)]
    [InlineData(150_000, 45_000, 1234.56, 84, 1_500)]
    public void Kapital_z_wplata_i_wykupem_to_wartosc_a_rata_jest_stala(decimal wartosc, decimal wstepna, decimal rata, int raty, decimal wykup)
    {
        var u = Umowa(wartosc, wstepna, rata, raty, wykup);
        u.Sprawdz().IsSuccess.ShouldBeTrue();
        var plan = u.Harmonogram();
        plan.Sum(o => o.Kapital).ShouldBe(wartosc);
        plan.Sum(o => o.Odsetki).ShouldBe(u.Odsetki);
        var czesci = plan.Where(o => o.Rodzaj == RodzajOplatyLeasingu.Rata).ToList();
        czesci.Count.ShouldBe(raty);
        czesci.ShouldAllBe(o => o.Netto == rata && o.Odsetki >= 0m && o.Kapital >= 0m);

        // Odsetki maleją razem z saldem (różnica grosza z zaokrągleń).
        czesci.Zip(czesci.Skip(1)).ShouldAllBe(p => p.Second.Odsetki <= p.First.Odsetki + 0.01m);
    }

    [Fact]
    public void Oprocentowanie_i_podzial_raty()
    {
        // 12% rocznie, 12 rat, 12 000 zł: rata z wzoru na kredyt to 1066,1855. Oprocentowanie wraca z raty zaokrąglonej do grosza, stąd tolerancja 1 gr w podziale.
        var u = Umowa(12_000m, 0m, 1066.19m, 12, 0m);
        u.OprocentowanieProc.ShouldBe(12m);
        var plan = u.Harmonogram();
        plan[0].Odsetki.ShouldBe(120m, 0.01m);
        plan[1].Odsetki.ShouldBe(110.54m, 0.01m);
    }

    [Fact]
    public void Terminy_trzymaja_koniec_miesiaca()
    {
        var plan = Umowa().Harmonogram();
        plan.Take(4).Select(o => o.Termin).ShouldBe([new DateOnly(2026, 1, 15), new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31)]);
        (plan[^1].Rodzaj, plan[^1].Termin).ShouldBe((RodzajOplatyLeasingu.Wykup, new DateOnly(2028, 12, 31)));
    }

    [Fact]
    public void Bledne_warunki_wskazuja_pola()
    {
        Bledy(Umowa() with { Numer = " ", Finansujacy = "", LiczbaRat = 0, StawkaVatProc = 101m, PierwszaRata = new DateOnly(2026, 1, 14) })
            .ShouldBe(["finansujacy", "liczbaRat", "numer", "pierwszaRata", "stawkaVatProc"]);
        Bledy(Umowa(rata: 0.001m)).ShouldBe(["rata"]);
        Bledy(Umowa(wstepna: 80_000m)).ShouldBe(["oplataWstepna"]);
        Bledy(Umowa(rata: 1900m)).ShouldBe(["rata"]); // opłaty niższe niż wartość samochodu
        Bledy(Umowa(rata: 24_000m)).ShouldBe(["rata"]); // pomyłka o rząd wielkości
    }
}
