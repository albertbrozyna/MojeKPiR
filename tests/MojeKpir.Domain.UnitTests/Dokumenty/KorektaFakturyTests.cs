using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Faktura korygująca (05b-1, ADR-075): art. 106j ustawy o VAT — stan przed/po, różnice per stawka, łańcuch korekt.</summary>
public sealed class KorektaFakturyTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki", "SumaPozycji"], ["zw"], 15000m, 15, 60);
    private static readonly StronaFaktury Sprzedawca = new("Firma Sp", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");
    private static readonly StronaFaktury Nabywca = new("Klient", "1234563218", "PL", "Krzywa 2", "00-002 Kraków");
    private static readonly PrzyczynaKorekty Opust = new("opust", CharakterPrzyczynyKorekty.Nastepcza, null);
    private static readonly DateOnly Dzien = new(2026, 12, 18);

    private static DanePozycjiFaktury P(decimal ilosc, decimal cena, string stawka = "23") => new("Usługa", "szt", ilosc, cena, stawka);

    private static DaneFaktury Dane(IReadOnlyList<DanePozycjiFaktury> pozycje, PrzyczynaKorekty? przyczyna = null, StronaFaktury? nabywca = null, DateOnly? data = null) =>
        new(data ?? Dzien, new DateOnly(2026, 12, 15), Sprzedawca, nabywca ?? Nabywca, null, MetodaLiczeniaFaktury.OdNetto, MetodaSumowaniaVat.OdSumyStawki, pozycje,
            PrzyczynaKorekty: przyczyna);

    private static Faktura Wystawiona(params DanePozycjiFaktury[] pozycje)
    {
        var f = Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FV", Dane(pozycje), Zasady, Teraz).Value;
        f.Wystaw("FV/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        return f;
    }

    private static Faktura Korekta(Faktura pierwotna, Faktura? ostatnia = null) =>
        Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", pierwotna, ostatnia, Dzien, Teraz).Value;

    [Fact]
    public void In_minus_daje_ujemne_roznice_a_stan_po_jest_zlozeniem()
    {
        var k = Korekta(Wystawiona(P(2, 100m), P(1, 50m, "8")));
        k.PodsumowaniePo.ShouldBe([new SumaStawki("23", 200m, 46m, 246m), new SumaStawki("8", 50m, 4m, 54m)]);
        (k.NettoRazem, k.BruttoRazem).ShouldBe((0m, 0m));

        k.Zmien(Dane([P(2, 80m), P(1, 50m, "8")], Opust), Zasady).IsSuccess.ShouldBeTrue();

        k.Podsumowanie.ShouldHaveSingleItem().ShouldBe(new SumaStawki("23", -40m, -9.20m, -49.20m));
        (k.NettoRazem, k.VatRazem, k.BruttoRazem).ShouldBe((-40m, -9.20m, -49.20m));
        k.PodsumowaniePo[0].ShouldBe(new SumaStawki("23", 160m, 36.80m, 196.80m));
        k.Wystaw("KOR/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        k.DomainEvents.OfType<FakturaWystawiona>().ShouldHaveSingleItem().NettoRazem.ShouldBe(-40m);
    }

    [Fact]
    public void In_plus_i_zmiana_stawki_rozliczane_sa_per_stawka()
    {
        var k = Korekta(Wystawiona(P(1, 100m, "8")));
        k.Zmien(Dane([P(1, 100m, "23")], Opust), Zasady).IsSuccess.ShouldBeTrue();
        k.Podsumowanie.ShouldBe([new SumaStawki("23", 100m, 23m, 123m), new SumaStawki("8", -100m, -8m, -108m)]);
        (k.NettoRazem, k.VatRazem).ShouldBe((0m, 15m));
    }

    [Fact]
    public void Pelny_zwrot_przez_ilosc_zero_albo_brak_pozycji_zeruje_fakture()
    {
        foreach (var pozycje in new DanePozycjiFaktury[][] { [P(0, 100m)], [] })
        {
            var k = Korekta(Wystawiona(P(1, 100m)));
            k.Zmien(Dane(pozycje, Opust), Zasady).IsSuccess.ShouldBeTrue();
            k.BruttoRazem.ShouldBe(-123m);
            k.PodsumowaniePo.ShouldBeEmpty();
            k.SprawdzGotowoscDoWystawienia(Zasady).IsSuccess.ShouldBeTrue();
        }
    }

    [Fact]
    public void Kolejna_korekta_liczy_roznice_od_stanu_po_poprzedniej()
    {
        var f = Wystawiona(P(1, 100m));
        var k1 = Korekta(f);
        k1.Zmien(Dane([P(1, 80m)], Opust), Zasady).IsSuccess.ShouldBeTrue();

        Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", f, k1, Dzien, Teraz).Error.Code.ShouldBe("faktura.korekta_w_toku");
        k1.Wystaw("KOR/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();

        var k2 = Korekta(f, k1);
        k2.Zmien(Dane([P(1, 90m)], Opust), Zasady).IsSuccess.ShouldBeTrue();
        (k2.NrKorekty, k2.KorygowanaFakturaId, k2.NettoRazem).ShouldBe((2, f.Id.Value, 10m));
        k2.Korekta!.KorygowanyNumer.ShouldBe("FV/1");
        Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", k1, null, Dzien, Teraz).Error.Code.ShouldBe("faktura.korekta_niedozwolona");
    }

    [Fact]
    public void Wystawienie_wymaga_przyczyny_i_zmiany_a_korekta_danych_nabywcy_nie_zmienia_kwot()
    {
        var k = Korekta(Wystawiona(P(1, 100m)));
        k.SprawdzGotowoscDoWystawienia(Zasady).Error.Code.ShouldBe("faktura.niekompletna");
        k.Zmien(Dane([P(1, 100m)], Opust), Zasady).IsSuccess.ShouldBeTrue();
        k.SprawdzGotowoscDoWystawienia(Zasady).Error.Code.ShouldBe("faktura.korekta_bez_zmian");

        k.Zmien(Dane([P(1, 100m)], Opust, Nabywca with { AdresL1 = "Nowa 7" }), Zasady).IsSuccess.ShouldBeTrue();
        k.SprawdzGotowoscDoWystawienia(Zasady).IsSuccess.ShouldBeTrue();
        k.BruttoRazem.ShouldBe(0m);
        k.Korekta!.NabywcaPrzed.ShouldBe(Nabywca);
    }

    [Fact]
    public void Niedozwolone_szkic_wczesniejsza_data_inna_metoda_i_przyczyna_na_zwyklej_fakturze()
    {
        var szkic = Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FV", Dane([P(1, 1m)]), Zasady, Teraz).Value;
        Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", szkic, null, Dzien, Teraz).Error.Code.ShouldBe("faktura.korekta_niedozwolona");
        szkic.Zmien(Dane([P(1, 1m)], Opust), Zasady).IsFailure.ShouldBeTrue();
        szkic.Zmien(Dane([P(0, 1m)]), Zasady).IsFailure.ShouldBeTrue();

        var f = Wystawiona(P(1, 100m));
        Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", f, null, Dzien.AddDays(-1), Teraz).Error.Code.ShouldBe("faktura.korekta_data");
        var k = Korekta(f);
        k.Zmien(Dane([P(1, 90m)], Opust, data: Dzien.AddDays(-1)), Zasady).Error.Code.ShouldBe("faktura.korekta_data");
        k.Zmien(Dane([P(1, 90m)], Opust) with { MetodaLiczenia = MetodaLiczeniaFaktury.OdBrutto }, Zasady).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Podglad_nie_zmienia_szkicu()
    {
        var k = Korekta(Wystawiona(P(1, 100m)));
        k.Podglad(Dane([P(1, 60m)], Opust), Zasady).Value.NettoRazem.ShouldBe(-40m);
        (k.NettoRazem, k.Pozycje[0].CenaJednostkowa).ShouldBe((0m, 100m));
    }
}
