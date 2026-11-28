using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Kontrahenci;

public sealed class KontrahentTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    private static DaneKontrahenta Dane(
        RodzajKontrahenta rodzaj = RodzajKontrahenta.Firma, RodzajIdentyfikatora id = RodzajIdentyfikatora.Nip, string? wartosc = "526-025-02-74",
        string? krajId = null, bool dostawca = true, bool odbiorca = false) =>
        new(rodzaj, id, wartosc, krajId, "ACME", null, "PL", null, null, dostawca, odbiorca, 14, null);

    private static Kontrahent Nowy(DaneKontrahenta? dane = null) =>
        Kontrahent.Utworz(new KontrahentId(Guid.CreateVersion7()), Tenant, dane ?? Dane(), DateTimeOffset.UnixEpoch).Value;

    [Fact]
    public void Nip_jest_normalizowany_i_dostepny_jako_kolumna_jawna()
    {
        var k = Nowy();
        k.Nip.ShouldBe("5260250274");
        k.KrajIdentyfikatora.ShouldBe("PL");
    }

    [Theory]
    [InlineData(RodzajKontrahenta.Firma, RodzajIdentyfikatora.Brak)]
    [InlineData(RodzajKontrahenta.PodmiotZagraniczny, RodzajIdentyfikatora.Brak)]
    public void Firma_i_podmiot_zagraniczny_wymagaja_identyfikatora(RodzajKontrahenta rodzaj, RodzajIdentyfikatora id) =>
        Kontrahent.Utworz(new KontrahentId(Guid.CreateVersion7()), Tenant, Dane(rodzaj, id, null), DateTimeOffset.UnixEpoch)
            .Error.Details!.ShouldContainKey("identyfikator");

    [Fact]
    public void Osoba_fizyczna_moze_nie_miec_identyfikatora_i_ma_brak_nip()
    {
        var k = Nowy(Dane(RodzajKontrahenta.OsobaFizycznaNieprowadzacaDzialalnosci, RodzajIdentyfikatora.Brak, null, odbiorca: true));
        k.Nip.ShouldBeNull();
        k.Identyfikator.ShouldBeNull();
    }

    [Fact]
    public void Identyfikator_zagraniczny_wymaga_kraju_a_numer_vat_ue_ustawia_prefiks()
    {
        Kontrahent.Utworz(new KontrahentId(Guid.CreateVersion7()), Tenant, Dane(RodzajKontrahenta.PodmiotZagraniczny, RodzajIdentyfikatora.Zagraniczny, "ABC123", null), DateTimeOffset.UnixEpoch)
            .IsFailure.ShouldBeTrue();
        Nowy(Dane(RodzajKontrahenta.PodmiotZagraniczny, RodzajIdentyfikatora.Zagraniczny, "ABC123", "GB")).KrajIdentyfikatora.ShouldBe("GB");
        Nowy(Dane(RodzajKontrahenta.PodmiotZagraniczny, RodzajIdentyfikatora.NumerVatUe, "DE136695976")).KrajIdentyfikatora.ShouldBe("DE");
    }

    [Fact]
    public void Wymagane_jest_oznaczenie_dostawca_lub_odbiorca_i_poprawny_termin()
    {
        var wynik = Kontrahent.Utworz(new KontrahentId(Guid.CreateVersion7()), Tenant, Dane(dostawca: false) with { DomyslnyTerminPlatnosciDni = 400 }, DateTimeOffset.UnixEpoch);
        wynik.Error.Details!.Keys.ShouldBe(["oznaczenia", "domyslnyTerminPlatnosciDni"], ignoreOrder: true);
    }

    [Fact]
    public void Archiwizacja_blokuje_edycje_a_przywrocenie_ja_odblokowuje()
    {
        var k = Nowy();
        k.Archiwizuj().IsSuccess.ShouldBeTrue();
        k.Archiwizuj().Error.Code.ShouldBe("kontrahent.zarchiwizowany");
        k.Zmien(Dane()).Error.Code.ShouldBe("kontrahent.zarchiwizowany");
        k.Przywroc().IsSuccess.ShouldBeTrue();
        k.Przywroc().Error.Code.ShouldBe("kontrahent.aktywny");
        k.Zmien(Dane()).IsSuccess.ShouldBeTrue();
    }
}
