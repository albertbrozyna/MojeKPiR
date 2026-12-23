using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

/// <summary>Sprzedaż zagraniczna na fakturze (ADR-085): warunki wystawienia i dzień obowiązku; wartości jak w regule <c>vat.transakcje_zagraniczne</c>.</summary>
public sealed class TransakcjaZagranicznaTests
{
    private static readonly TransakcjaZagraniczna Wdt = new(
        "wdt", true, ["PL"], null, true, true, 15, new DowodyTransakcji("dowody_wdt", UjeciePoznychDowodow.OkresObowiazku, 2, 1), 21, null, "");

    private static readonly TransakcjaZagraniczna UslugaUe = new("np-ue", true, ["PL", "XI"], "odwrotne obciążenie", false, false, null, null, 11, 12, "");

    private static readonly ZasadyFakturyVat Zasady = new(2, "OdSumyStawki", ["OdSumyStawki"], ["zw"], 15000m, 15, 60) { TransakcjeZagraniczne = [Wdt, UslugaUe] };

    private static readonly StronaFaktury Sprzedawca = new("Firma Sp", "5260250274", "PL", "Prosta 1", "00-001 Warszawa");

    private static Faktura Szkic(string? numer, RodzajFaktury rodzaj, params string[] stawki) => Faktura.UtworzSzkic(
        new FakturaId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), "FV",
        new DaneFaktury(
            new DateOnly(2026, 11, 20), new DateOnly(2026, 10, 5), Sprzedawca, new StronaFaktury("Kunde", numer, "DE", "Weg 1", "Berlin"), null, MetodaLiczeniaFaktury.OdNetto,
            MetodaSumowaniaVat.OdSumyStawki, [.. stawki.Select(s => new DanePozycjiFaktury("Towar", "szt", 1m, 100m, s))], KwotaZaliczki: rodzaj == RodzajFaktury.Zaliczkowa ? 50m : null),
        Zasady, new DateTimeOffset(2026, 11, 20, 8, 0, 0, TimeSpan.Zero), rodzaj).Value;

    private static string? Blad(Faktura f) => f.SprawdzGotowoscDoWystawienia(Zasady) is { IsFailure: true } r ? r.Error.Code : null;

    [Theory]
    [InlineData("wdt", "DE123456789", null)]
    [InlineData("wdt", "XI123456789", null)]
    [InlineData("np-ue", "XI123456789", "faktura.numer_vat_ue")]
    [InlineData("wdt", "PL5260250274", "faktura.numer_vat_ue")]
    [InlineData("wdt", "5260250274", "faktura.numer_vat_ue")]
    [InlineData("np-ue", null, "faktura.numer_vat_ue")]
    public void Numer_nabywcy_musi_byc_z_wlasciwego_kraju(string stawka, string? numer, string? blad)
    {
        var f = Szkic(numer, RodzajFaktury.Podstawowa, stawka);
        f.Podsumowanie.ShouldHaveSingleItem().ShouldBe(new SumaStawki(stawka, 100m, 0m, 100m));
        Blad(f).ShouldBe(blad);
    }

    [Fact]
    public void Dostawa_z_dowodami_jest_na_osobnym_dokumencie_i_bez_zaliczki()
    {
        Blad(Szkic("DE123456789", RodzajFaktury.Podstawowa, "wdt", "np-ue")).ShouldBe("faktura.transakcja_osobno");
        Blad(Szkic("DE123456789", RodzajFaktury.Podstawowa, "np-ue", "23")).ShouldBeNull();
        Blad(Szkic("DE123456789", RodzajFaktury.Zaliczkowa, "wdt")).ShouldBe("faktura.zaliczka_wdt");
        Blad(Szkic("DE123456789", RodzajFaktury.Zaliczkowa, "np-ue")).ShouldBeNull();
    }

    [Fact]
    public void Obowiazek_wdt_z_faktura_najpozniej_pietnastego()
    {
        DateOnly D(int m, int d) => new(2026, m, d);
        Wdt.Obowiazek(D(10, 5), D(10, 7)).ShouldBe(D(10, 7));
        Wdt.Obowiazek(D(10, 5), D(11, 20)).ShouldBe(D(11, 15));
        Wdt.Obowiazek(D(12, 30), new DateOnly(2027, 2, 1)).ShouldBe(new DateOnly(2027, 1, 15));
        UslugaUe.Obowiazek(D(10, 5), D(11, 20)).ShouldBe(D(10, 5));
    }
}
