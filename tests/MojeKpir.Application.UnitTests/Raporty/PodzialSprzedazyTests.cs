using MojeKpir.Application.Dokumenty;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Application.UnitTests.Raporty;

/// <summary>Podział kwot faktury na pozycje (O-05e-2): suma podziału zawsze równa podsumowaniu dokumentu.</summary>
public sealed class PodzialSprzedazyTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzien = new(2026, 12, 18);
    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki", "SumaPozycji"], ["zw"], 15000m, 15, 60);
    private static readonly StronaFaktury Strona = new("Firma", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");

    private static DanePozycjiFaktury P(string nazwa, decimal ilosc, decimal cena, string stawka = "23") => new(nazwa, "szt.", ilosc, cena, stawka);

    private static DaneFaktury Dane(DanePozycjiFaktury[] pozycje, MetodaLiczeniaFaktury metoda = MetodaLiczeniaFaktury.OdNetto, decimal? zaliczka = null, PrzyczynaKorekty? przyczyna = null) =>
        new(Dzien, Dzien, Strona, Strona, null, metoda, MetodaSumowaniaVat.OdSumyStawki, pozycje, KwotaZaliczki: zaliczka, PrzyczynaKorekty: przyczyna);

    private static Faktura Wystaw(Faktura f)
    {
        f.Wystaw("FV/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        return f;
    }

    private static Faktura Nowa(DaneFaktury dane, RodzajFaktury rodzaj = RodzajFaktury.Podstawowa) =>
        Wystaw(Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FV", dane, Zasady, Teraz, rodzaj).Value);

    private static IReadOnlyList<SprzedazPozycji> Zgodny(Faktura f)
    {
        var wynik = PodzialSprzedazy.Podziel(f);
        wynik.Sum(p => p.Netto).ShouldBe(f.PodsumowaniePln!.Sum(s => s.Netto));
        wynik.Sum(p => p.Vat).ShouldBe(f.PodsumowaniePln!.Sum(s => s.Vat));
        return wynik;
    }

    [Theory]
    [InlineData(MetodaLiczeniaFaktury.OdNetto)]
    [InlineData(MetodaLiczeniaFaktury.OdBrutto)]
    public void Zwykla_faktura_dzieli_sie_bez_roznicy_groszy(MetodaLiczeniaFaktury metoda)
    {
        var wynik = Zgodny(Nowa(Dane([P("A", 3, 0.33m), P("B", 7, 1.11m), P("C", 1, 9.99m), P("D", 2, 5m, "8")], metoda)));
        wynik.Select(p => (p.Nazwa, p.Ilosc)).ShouldBe([("A", 3m), ("B", 7m), ("C", 1m), ("D", 2m)]);
        if (metoda == MetodaLiczeniaFaktury.OdNetto)
        {
            wynik.Select(p => p.Netto).ShouldBe([0.99m, 7.77m, 9.99m, 10m]);
        }
    }

    [Fact]
    public void Korekta_odejmuje_stan_przed_i_dodaje_stan_po()
    {
        var f = Nowa(Dane([P("A", 2, 100m), P("B", 1, 50m, "8")]));
        var k = Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", f, null, Dzien, Teraz).Value;
        k.Zmien(Dane([P("A", 1, 100m)], przyczyna: new PrzyczynaKorekty("opust", CharakterPrzyczynyKorekty.Nastepcza, null)), Zasady).IsSuccess.ShouldBeTrue();
        var wynik = Zgodny(Wystaw(k)).GroupBy(p => p.Nazwa!).ToDictionary(g => g.Key, g => (g.Sum(p => p.Ilosc), g.Sum(p => p.Netto)));
        wynik["A"].ShouldBe((-1m, -100m));
        wynik["B"].ShouldBe((-1m, -50m));
    }

    [Fact]
    public void Zaliczka_ma_kwote_bez_ilosci_a_koncowa_ilosc_i_reszte_kwoty()
    {
        var zaliczka = Nowa(Dane([P("A", 1, 1000m), P("B", 4, 125m)], zaliczka: 300m), RodzajFaktury.Zaliczkowa);
        var z = Zgodny(zaliczka);
        z.Select(p => p.Ilosc).ShouldAllBe(i => i == 0m);
        z[0].Netto.ShouldBe(162.60m); // 243,90 × 1000 / 1500

        var koncowa = Wystaw(Faktura.UtworzKolejnyWZamowieniu(
            new FakturaId(Guid.CreateVersion7()), "FROZ", RodzajFaktury.Koncowa, zaliczka,
            [new ZaliczkaFaktury(zaliczka.Numer!, zaliczka.DataWystawienia, null, zaliczka.PodsumowaniePo)], Dzien, Zasady, Teraz).Value);
        var k = Zgodny(koncowa);
        k.Select(p => p.Ilosc).ShouldBe([1m, 4m]);
        (z[0].Netto + k[0].Netto).ShouldBe(1000m);
        (z[1].Netto + k[1].Netto).ShouldBe(500m);
    }
}
