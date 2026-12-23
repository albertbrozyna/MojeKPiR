using MojeKpir.Domain.Rozrachunki;

namespace MojeKpir.Domain.UnitTests.Rozrachunki;

public sealed class OdsetkiTests
{
    private static readonly StopaOdsetek[] Stopy = [new(new DateOnly(2026, 1, 1), 14m), new(new DateOnly(2026, 7, 1), 13.75m)];

    [Fact]
    public void Zmiana_stopy_i_zaplata_dziela_okres()
    {
        var okresy = OdsetkiZaOpoznienie.Licz(1230m, [(new DateOnly(2026, 8, 1), 230m)], Stopy, new DateOnly(2026, 6, 27), new DateOnly(2026, 12, 20));

        okresy.ShouldBe(
        [
            new(new DateOnly(2026, 6, 27), new DateOnly(2026, 6, 30), 4, 1230m, 14m, 1.89m),
            new(new DateOnly(2026, 7, 1), new DateOnly(2026, 8, 1), 32, 1230m, 13.75m, 14.83m),
            new(new DateOnly(2026, 8, 2), new DateOnly(2026, 12, 20), 141, 1000m, 13.75m, 53.12m),
        ]);
    }

    [Fact]
    public void Po_calkowitej_zaplacie_odsetki_nie_rosna_a_zwrot_je_wznawia()
    {
        var od = new DateOnly(2026, 7, 1);
        OdsetkiZaOpoznienie.Licz(100m, [(new DateOnly(2026, 7, 10), 100m)], Stopy, od, new DateOnly(2026, 12, 20)).Sum(o => o.Dni).ShouldBe(10);
        OdsetkiZaOpoznienie.Licz(100m, [(new DateOnly(2026, 7, 10), 100m), (new DateOnly(2026, 7, 20), -100m)], Stopy, od, new DateOnly(2026, 7, 31)).Sum(o => o.Dni).ShouldBe(21);
    }

    [Fact]
    public void Zaplata_przed_terminem_zmniejsza_podstawe_a_brak_opoznienia_daje_pusto()
    {
        var od = new DateOnly(2026, 7, 1);
        OdsetkiZaOpoznienie.Licz(100m, [(new DateOnly(2026, 6, 1), 40m)], Stopy, od, od).Single().Zaleglosc.ShouldBe(60m);
        OdsetkiZaOpoznienie.Licz(100m, [], Stopy, od, od.AddDays(-1)).ShouldBeEmpty();
        Should.Throw<ArgumentException>(() => OdsetkiZaOpoznienie.Licz(100m, [], Stopy, new DateOnly(2025, 12, 31), od));
    }
}
