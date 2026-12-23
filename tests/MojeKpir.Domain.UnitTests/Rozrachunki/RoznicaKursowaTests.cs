using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Rozrachunki;

/// <summary>Różnice kursowe od zapłat (art. 24c ustawy o PIT, ADR-088).</summary>
public sealed class RoznicaKursowaTests
{
    private static readonly DateOnly Dzien = new(2026, 12, 10);

    private static RoznicaKursowa Nalicz(RodzajRozrachunku rozrachunek, decimal przypisano, decimal kursDokumentu, KursZaplaty kurs, decimal udzial = 1m) => RoznicaKursowa.Nalicz(
        new RoznicaKursowaId(new Guid(1, 0, 0, new byte[8])), new TenantId(new Guid(2, 0, 0, new byte[8])),
        new DaneRoznicyKursowej(
            new PlatnoscId(new Guid(3, 0, 0, new byte[8])), new RozrachunekId(new Guid(4, 0, 0, new byte[8])), new Guid(5, 0, 0, new byte[8]), "FV/1", rozrachunek, Dzien, "EUR", przypisano, udzial,
            kursDokumentu, kurs, 5m),
        DateTimeOffset.UnixEpoch);

    private static KursZaplaty Nbp(decimal kurs) => new(kurs, false, "238/A/NBP/2026", Dzien.AddDays(-1), kurs);

    [Theory]
    [InlineData(RodzajRozrachunku.Naleznosc, 100, 4.20, 4.35, RodzajRoznicyKursowej.Dodatnia, 15)]
    [InlineData(RodzajRozrachunku.Naleznosc, 100, 4.35, 4.20, RodzajRoznicyKursowej.Ujemna, 15)]
    [InlineData(RodzajRozrachunku.Zobowiazanie, 100, 4.20, 4.35, RodzajRoznicyKursowej.Ujemna, 15)]
    [InlineData(RodzajRozrachunku.Zobowiazanie, 100, 4.35, 4.20, RodzajRoznicyKursowej.Dodatnia, 15)]
    [InlineData(RodzajRozrachunku.Naleznosc, -100, 4.20, 4.35, RodzajRoznicyKursowej.Ujemna, 15)]
    [InlineData(RodzajRozrachunku.Naleznosc, 100, 4.20, 4.20, RodzajRoznicyKursowej.Dodatnia, 0)]
    public void Kierunek_i_kwota(RodzajRozrachunku rozrachunek, decimal przypisano, decimal kursDokumentu, decimal kursZaplaty, RodzajRoznicyKursowej rodzaj, decimal kwota)
    {
        var r = Nalicz(rozrachunek, przypisano, kursDokumentu, Nbp(kursZaplaty));
        (r.Rodzaj, r.Kwota).ShouldBe((rodzaj, kwota));
        r.DomainEvents.OfType<RoznicaKursowaNaliczona>().Count().ShouldBe(kwota == 0m ? 0 : 1);
    }

    [Fact]
    public void Podatek_vat_nie_wchodzi_do_podstawy()
    {
        var r = Nalicz(RodzajRozrachunku.Naleznosc, 123m, 4.20m, Nbp(4.35m), udzial: 100m / 123m);
        (r.KwotaWaluty, r.Kwota).ShouldBe((100m, 15m));
    }

    [Theory]
    [InlineData(4.20, false)]
    [InlineData(4.21, true)]
    [InlineData(3.80, false)]
    [InlineData(3.79, true)]
    public void Kurs_banku_odlegly_od_sredniego_wymaga_wyjasnienia(decimal kursBanku, bool oczekiwane) =>
        Nalicz(RodzajRozrachunku.Naleznosc, 100m, 4m, new KursZaplaty(kursBanku, true, null, null, 4m)).KursDoWyjasnienia.ShouldBe(oczekiwane);

    [Fact]
    public void Odwrocenie_daje_kwote_przeciwna_tego_samego_rodzaju()
    {
        var r = Nalicz(RodzajRozrachunku.Zobowiazanie, 100m, 4.20m, Nbp(4.35m));
        var o = r.Odwroc(new RoznicaKursowaId(new Guid(9, 0, 0, new byte[8])), DateTimeOffset.UnixEpoch);
        (r.Cofnieta, o.Kwota, o.Rodzaj, o.CofaId, o.Data).ShouldBe((true, -15m, RodzajRoznicyKursowej.Ujemna, r.Id.Value, r.Data));
    }

    [Theory]
    [InlineData("EUR", 4.123456, true)]
    [InlineData("EUR", 4.1234567, false)]
    [InlineData("EUR", 0, false)]
    [InlineData("PLN", 1, false)]
    public void Kurs_platnosci_tylko_dla_waluty_obcej(string waluta, decimal kurs, bool poprawny) => Platnosc.Zarejestruj(
        new PlatnoscId(new Guid(1, 0, 0, new byte[8])), new TenantId(new Guid(2, 0, 0, new byte[8])),
        new DanePlatnosci(KierunekPlatnosci.Wplyw, Dzien, 10m, waluta, "przelew", null, null, null, ZrodloPlatnosci.Reczna, Kurs: kurs), DateTimeOffset.UnixEpoch).IsSuccess.ShouldBe(poprawny);
}
