using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Faktura w walucie obcej (05b-2, ADR-076): kurs, kwoty w złotych per stawka, kurs ręczny z uzasadnieniem, korekta po kursie pierwotnym.</summary>
public sealed class KursFakturyTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki"], ["zw"], 15000m, 15, 60);
    private static readonly StronaFaktury Strona = new("Firma", "5260250274", "PL", "Prosta 1", null);
    private static readonly KursFaktury Nbp = new(4.2586m, new DateOnly(2026, 12, 14), "241/A/NBP/2026", "NBP", null);

    private static DaneFaktury Dane(string waluta, KursFaktury? kurs, decimal cena = 100m) =>
        new(new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 15), Strona, Strona, null, MetodaLiczeniaFaktury.OdNetto, MetodaSumowaniaVat.OdSumyStawki,
            [new("Usługa", "h", 1m, cena, "23")], Waluta: waluta, Kurs: kurs);

    private static Domain.SharedKernel.Results.Result<Faktura> Utworz(DaneFaktury d) =>
        Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), Tenant, "FV", d, Zasady, Teraz);

    [Fact]
    public void Kwoty_w_zlotych_liczone_per_stawka_z_zaokragleniem_do_grosza()
    {
        var f = Utworz(Dane("EUR", Nbp, 100.01m)).Value;
        // netto 100,01 × 4,2586 = 425,902586 → 425,90; VAT 23,00 × 4,2586 = 97,9478 → 97,95.
        f.PodsumowaniePln.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(new SumaStawki("23", 425.90m, 97.95m, 523.85m));
        f.BruttoRazem.ShouldBe(123.01m);
        Utworz(Dane("PLN", null)).Value.PodsumowaniePln!.ShouldHaveSingleItem().Brutto.ShouldBe(123m);
    }

    [Fact]
    public void Bez_kursu_mozna_zapisac_szkic_ale_nie_wystawic()
    {
        var f = Utworz(Dane("EUR", null)).Value;
        f.PodsumowaniePln.ShouldBeNull();
        f.SprawdzGotowoscDoWystawienia(Zasady).Error.Code.ShouldBe("faktura.niekompletna");
        f.UstalKurs(Nbp).IsSuccess.ShouldBeTrue();
        f.Wystaw("FV/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        f.UstalKurs(Nbp with { Kurs = 5m }).Error.Code.ShouldBe("faktura.wystawiona");
    }

    [Fact]
    public void Kurs_reczny_wymaga_uzasadnienia_i_nie_jest_nadpisywany()
    {
        Utworz(Dane("EUR", new(4.3m, null, null, KursFaktury.ZrodloReczne, null))).IsFailure.ShouldBeTrue();
        Utworz(Dane("EUR", new(0m, null, null, KursFaktury.ZrodloReczne, "umowa"))).IsFailure.ShouldBeTrue();
        Utworz(Dane("PLN", Nbp)).IsFailure.ShouldBeTrue();
        Utworz(Dane("eur", Nbp)).IsFailure.ShouldBeTrue();
        var f = Utworz(Dane("EUR", new(4.3m, null, null, KursFaktury.ZrodloReczne, "kurs z umowy"))).Value;
        f.UstalKurs(Nbp).IsSuccess.ShouldBeTrue();
        f.Kurs!.Kurs.ShouldBe(4.3m);
    }

    [Fact]
    public void Korekta_zachowuje_walute_i_kurs_faktury_pierwotnej()
    {
        var f = Utworz(Dane("EUR", Nbp)).Value;
        f.Wystaw("FV/1", Zasady, Teraz);
        var k = Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", f, null, new DateOnly(2026, 12, 20), Teraz).Value;
        var dane = Dane("EUR", Nbp, 90m) with { DataWystawienia = new DateOnly(2026, 12, 20), PrzyczynaKorekty = new("opust", CharakterPrzyczynyKorekty.Nastepcza, null) };
        k.Zmien(dane with { Kurs = Nbp with { Kurs = 5m } }, Zasady).IsFailure.ShouldBeTrue();
        k.Zmien(dane, Zasady).IsSuccess.ShouldBeTrue();
        k.PodsumowaniePln!.Single().Netto.ShouldBe(-42.59m); // −10 × 4,2586 = −42,586
    }
}
