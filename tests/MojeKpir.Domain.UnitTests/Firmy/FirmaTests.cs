using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Firmy;

public sealed class FirmaTests
{
    private static readonly DateOnly Start = new(2026, 1, 1);

    private static Firma NowaFirma(DateOnly? start = null)
    {
        var firma = Firma.Utworz(new TenantId(Guid.CreateVersion7()), "ACME");
        firma.UzupelnijDane("5260250274", "123456785", "ACME sp.", null, null, null, ["62.01.Z"], null, null, null, start ?? Start)
            .IsSuccess.ShouldBeTrue();
        return firma;
    }

    private static UstawienieFirmyId Id() => new(Guid.CreateVersion7());

    [Fact]
    public void Niepoprawny_nip_regon_i_pkd_daja_bledy_walidacji()
    {
        var firma = Firma.Utworz(new TenantId(Guid.CreateVersion7()), "ACME");
        var wynik = firma.UzupelnijDane("1234567890", "1", "ACME", null, null, null, ["62-01"], null, null, null, null);
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.Keys.ShouldBe(["nip", "regon", "kodyPkd"], ignoreOrder: true);
    }

    [Fact]
    public void Nip_jest_niezmienny_po_ustawieniu()
    {
        var firma = NowaFirma();
        var wynik = firma.UzupelnijDane("5252344078", null, "ACME", null, null, null, null, null, null, null, Start);
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.ShouldContainKey("nip");
    }

    [Fact]
    public void Oś_czasu_zwraca_ostatnia_wartosc_obowiazujaca_w_dniu()
    {
        var firma = NowaFirma();
        firma.UstawOd(Id(), RodzajUstawienia.FormaOpodatkowania, Start, "skala").IsSuccess.ShouldBeTrue();
        firma.UstawOd(Id(), RodzajUstawienia.FormaOpodatkowania, new DateOnly(2027, 1, 1), "Liniowy").IsSuccess.ShouldBeTrue();

        firma.NaDzien(RodzajUstawienia.FormaOpodatkowania, new DateOnly(2026, 12, 31))!.Wartosc.ShouldBe("Skala");
        firma.NaDzien(RodzajUstawienia.FormaOpodatkowania, new DateOnly(2027, 1, 1))!.Wartosc.ShouldBe("Liniowy");
        firma.NaDzien(RodzajUstawienia.FormaOpodatkowania, new DateOnly(2025, 12, 31)).ShouldBeNull();
        firma.NaDzien(RodzajUstawienia.StatusVat, Start).ShouldBeNull();
    }

    [Fact]
    public void Oś_czasu_jest_chronologiczna_bez_duplikatow()
    {
        var firma = NowaFirma();
        firma.UstawOd(Id(), RodzajUstawienia.OkresVat, new DateOnly(2026, 6, 1), "Miesieczny").IsSuccess.ShouldBeTrue();

        firma.UstawOd(Id(), RodzajUstawienia.OkresVat, new DateOnly(2026, 6, 1), "Kwartalny").Error.Code.ShouldBe("firma.ustawienie_chronologia");
        firma.UstawOd(Id(), RodzajUstawienia.OkresVat, new DateOnly(2026, 5, 1), "Kwartalny").Error.Code.ShouldBe("firma.ustawienie_chronologia");
    }

    [Fact]
    public void Ustawienie_przed_ewidencja_lub_bez_daty_ewidencji_jest_odrzucone()
    {
        NowaFirma().UstawOd(Id(), RodzajUstawienia.KasowyVat, Start.AddDays(-1), "tak").Error.Code.ShouldBe("firma.ustawienie_przed_ewidencja");

        var bezDaty = Firma.Utworz(new TenantId(Guid.CreateVersion7()), "ACME");
        bezDaty.UstawOd(Id(), RodzajUstawienia.KasowyVat, Start, "tak").Error.Code.ShouldBe("firma.brak_daty_ewidencji");
    }

    [Theory]
    [InlineData(RodzajUstawienia.FormaOpodatkowania, "Inna")]
    [InlineData(RodzajUstawienia.KasowyVat, "może")]
    [InlineData(RodzajUstawienia.StatusVat, null)]
    public void Niedozwolona_wartosc_jest_odrzucona(RodzajUstawienia rodzaj, string? wartosc) =>
        NowaFirma().UstawOd(Id(), rodzaj, Start, wartosc).Error.Code.ShouldBe("firma.ustawienie_wartosc");

    [Fact]
    public void Nie_mozna_zmienic_daty_ewidencji_po_wprowadzeniu_ustawien()
    {
        var firma = NowaFirma();
        firma.UstawOd(Id(), RodzajUstawienia.StatusVat, Start, "CzynnyPodatnik").IsSuccess.ShouldBeTrue();
        firma.UzupelnijDane("5260250274", null, "ACME", null, null, null, null, null, null, null, Start.AddMonths(1)).IsFailure.ShouldBeTrue();
    }
}
