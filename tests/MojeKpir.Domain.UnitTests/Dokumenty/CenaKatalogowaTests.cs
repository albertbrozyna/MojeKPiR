using System.Globalization;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Cena z katalogu na fakturze i powiązanie pozycji z katalogiem (05e, ADR-100).</summary>
public sealed class CenaKatalogowaTests
{
    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki", "SumaPozycji"], ["zw"], 15000m, 15, 60);
    private static readonly DateTimeOffset Teraz = new(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
    private static readonly StronaFaktury Strona = new("Firma", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");

    private static decimal D(string s) => decimal.Parse(s, CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("100", "23", "123")]
    [InlineData("99.99", "23", "122.99")] // 122,9877 → grosze
    [InlineData("0.4567", "23", "0.5617")] // cena dokładniejsza niż grosz zachowuje dokładność
    [InlineData("0.455", "8", "0.491")]
    [InlineData("10.50", "zw", "10.50")]
    [InlineData("10.50", "0", "10.50")]
    public void Brutto_z_netto_i_z_powrotem(string netto, string stawka, string brutto)
    {
        CenaKatalogowa.NaFakture(D(netto), stawka, MetodaLiczeniaFaktury.OdBrutto).ShouldBe(D(brutto));
        CenaKatalogowa.DoKatalogu(D(brutto), stawka, MetodaLiczeniaFaktury.OdBrutto).ShouldBe(D(netto));
        CenaKatalogowa.NaFakture(D(netto), stawka, MetodaLiczeniaFaktury.OdNetto).ShouldBe(D(netto));
        CenaKatalogowa.DoKatalogu(D(netto), stawka, MetodaLiczeniaFaktury.OdNetto).ShouldBe(D(netto));
    }

    [Fact]
    public void Bez_stawki_nie_zgaduje_ceny_brutto()
    {
        CenaKatalogowa.NaFakture(100m, null, MetodaLiczeniaFaktury.OdBrutto).ShouldBeNull();
        CenaKatalogowa.DoKatalogu(100m, " ", MetodaLiczeniaFaktury.OdBrutto).ShouldBeNull();
        CenaKatalogowa.NaFakture(100m, null, MetodaLiczeniaFaktury.OdNetto).ShouldBe(100m);
    }

    private static DaneFaktury Dane(DanePozycjiFaktury pozycja) => new(
        new DateOnly(2026, 12, 18), new DateOnly(2026, 12, 15), Strona, Strona, null, MetodaLiczeniaFaktury.OdNetto, MetodaSumowaniaVat.OdSumyStawki, [pozycja]);

    [Fact]
    public void Powiazanie_i_cn_przechodza_na_korekte_a_sama_zmiana_powiazania_jej_nie_uzasadnia()
    {
        var katalog = Guid.CreateVersion7();
        var pozycja = new DanePozycjiFaktury("Laptop", "szt.", 1m, 100m, "23", Cn: " 84713000 ", PozycjaKataloguId: katalog);
        var f = Faktura.UtworzSzkic(new FakturaId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FV", Dane(pozycja), Zasady, Teraz).Value;
        f.Wystaw("FV/1", Zasady, Teraz).IsSuccess.ShouldBeTrue();
        f.Zmien(Dane(pozycja with { PozycjaKataloguId = null }), Zasady).IsFailure.ShouldBeTrue();
        f.Pozycje.ShouldHaveSingleItem().Cn.ShouldBe("84713000");

        var k = Faktura.UtworzKorekte(new FakturaId(Guid.CreateVersion7()), "FVK", f, null, new DateOnly(2026, 12, 19), Teraz).Value;
        k.Pozycje.ShouldHaveSingleItem().PozycjaKataloguId.ShouldBe(katalog);
        var dane = Dane(pozycja with { PozycjaKataloguId = null }) with { DataWystawienia = new DateOnly(2026, 12, 19), PrzyczynaKorekty = new PrzyczynaKorekty("pomylka", CharakterPrzyczynyKorekty.Pierwotna, null) };
        k.Zmien(dane, Zasady).IsSuccess.ShouldBeTrue();
        k.Wystaw("FVK/1", Zasady, Teraz).Error.Code.ShouldBe("faktura.korekta_bez_zmian");
    }

    [Theory]
    [InlineData("123")]
    [InlineData("12345678901")]
    [InlineData("8471A")]
    public void Kod_cn_to_cyfry(string cn) => Faktura.UtworzSzkic(
            new FakturaId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FV", Dane(new("Laptop", "szt.", 1m, 100m, "23", Cn: cn)), Zasady, Teraz)
        .Error.Details!.Keys.ShouldContain("pozycje[0].cn");
}
