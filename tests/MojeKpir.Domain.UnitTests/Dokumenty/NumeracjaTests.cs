using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Dokumenty;

public sealed class NumeracjaTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    [Theory]
    [InlineData("FV/{NR}/{MM}/{RRRR}", 7, "2026-03-15", "FV/7/03/2026")]
    [InlineData("FV {NR:0000}/{RR}", 42, "2026-12-31", "FV 0042/26")]
    [InlineData("{RRRR}-{KW}-{NR:00}", 1, "2026-05-01", "2026-2-01")]
    [InlineData("{NR}", 123456, "2026-01-01", "123456")]
    public void Formatowanie_wzorca(string wzorzec, long numer, string data, string oczekiwany) =>
        WzorzecNumeru.Parsuj(wzorzec).Value.Formatuj(numer, DateOnly.Parse(data, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(oczekiwany);

    [Theory]
    [InlineData("")]
    [InlineData("FV/{MM}")]
    [InlineData("{NR}/{NR}")]
    [InlineData("FV/{XX}/{NR}")]
    [InlineData("FV;{NR}")]
    public void Niepoprawne_wzorce_sa_odrzucane(string wzorzec) => WzorzecNumeru.Parsuj(wzorzec).IsFailure.ShouldBeTrue();

    [Theory]
    [InlineData(ResetNumeracji.Brak, "2026-03-15", "all")]
    [InlineData(ResetNumeracji.Roczny, "2026-03-15", "2026")]
    [InlineData(ResetNumeracji.Miesieczny, "2026-03-15", "2026-03")]
    public void Klucz_okresu(ResetNumeracji reset, string data, string oczekiwany) =>
        WzorzecNumeru.KluczOkresu(reset, DateOnly.Parse(data, System.Globalization.CultureInfo.InvariantCulture)).ShouldBe(oczekiwany);

    private static SeriaNumeracji Seria(string wzorzec = "FV/{NR}/{RRRR}", ResetNumeracji reset = ResetNumeracji.Roczny) =>
        SeriaNumeracji.Utworz(new SeriaNumeracjiId(Guid.CreateVersion7()), Tenant, "fv", "Faktury", ["fv"], wzorzec, reset).Value;

    [Fact]
    public void Reset_wymaga_w_wzorcu_elementow_okresu_by_numery_sie_nie_powtarzaly()
    {
        SeriaNumeracji.Utworz(new SeriaNumeracjiId(Guid.CreateVersion7()), Tenant, "A", "A", ["FV"], "FV/{NR}", ResetNumeracji.Roczny).Error.Details!.ShouldContainKey("wzorzec");
        SeriaNumeracji.Utworz(new SeriaNumeracjiId(Guid.CreateVersion7()), Tenant, "A", "A", ["FV"], "FV/{NR}/{RRRR}", ResetNumeracji.Miesieczny).Error.Details!.ShouldContainKey("wzorzec");
        SeriaNumeracji.Utworz(new SeriaNumeracjiId(Guid.CreateVersion7()), Tenant, "A", "A", ["FV"], "FV/{NR}", ResetNumeracji.Brak).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Kod_i_typy_sa_normalizowane_a_zmiana_wzorca_blokowana_po_wydaniu_numerow()
    {
        var seria = Seria();
        seria.Kod.ShouldBe("FV");
        seria.TypyDokumentow.ShouldBe(["FV"]);
        seria.Zmien("Nowa nazwa", ["FV", "FK"], "FV/{NR}/{RRRR}", ResetNumeracji.Roczny, wydanoWOkresie: true).IsSuccess.ShouldBeTrue();
        seria.Zmien("x", ["FV"], "F/{NR}/{RRRR}", ResetNumeracji.Roczny, wydanoWOkresie: true).Error.Code.ShouldBe("numeracja.wzorzec_zablokowany");
        seria.Zmien("x", ["FV"], "F/{NR}/{RRRR}", ResetNumeracji.Roczny, wydanoWOkresie: false).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Dezaktywacja_nie_powtarza_sie()
    {
        var seria = Seria();
        seria.Dezaktywuj().IsSuccess.ShouldBeTrue();
        seria.Dezaktywuj().Error.Code.ShouldBe("numeracja.nieaktywna");
    }

    [Theory]
    [InlineData("FV/{NR}/{MM}/{RRRR}", "FV/12/01/2026", 12L)]
    [InlineData("FV/{NR:000}/{RR}", "FV/007/26", 7L)]
    [InlineData("FV/{NR:000}/{RR}", "FV/1234/26", 1234L)]
    [InlineData("FV/{NR:000}/{RR}", "FV/7/26", null)]
    [InlineData("FV.{NR}", "FVx1", null)]
    [InlineData("FV/{NR}/{KW}", "FV/3/5", null)]
    [InlineData("FV/{NR}", "moja-faktura", null)]
    [InlineData("FV/{NR}", null, null)]
    public void Odczyt_numeru_kolejnego(string wzorzec, string? numer, long? oczekiwany) => WzorzecNumeru.Parsuj(wzorzec).Value.Odczytaj(numer).ShouldBe(oczekiwany);
}
