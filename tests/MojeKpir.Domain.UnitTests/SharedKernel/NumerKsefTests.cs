using MojeKpir.Domain.SharedKernel.Identyfikatory;

namespace MojeKpir.Domain.UnitTests.SharedKernel;

/// <summary>Numer KSeF — format i CRC-8 z dokumentacji MF (<c>numer-ksef.md</c>, ADR-090).</summary>
public sealed class NumerKsefTests
{
    private const string PrzykladMf = "5265877635-20250826-0100001AF629-AF";

    [Fact]
    public void Przyklad_z_dokumentacji_jest_poprawny()
    {
        var numer = NumerKsef.Create($" {PrzykladMf} ").Value;
        numer.Value.ShouldBe(PrzykladMf);
        numer.NipSprzedawcy.ShouldBe("5265877635");
        numer.DataPrzyjecia.ShouldBe(new DateOnly(2025, 8, 26));
        NumerKsef.Suma("123456789").ShouldBe("F4"); // wartość kontrolna CRC-8 (wielomian 0x07, start 0x00)
    }

    [Theory]
    [InlineData("5265877635-20250826-0100001AF629-AE")]
    [InlineData("5265877635-20250826-0100001AF628-AF")]
    [InlineData("5265877653-20250826-0100001AF629-AF")]
    public void Pomylka_w_dowolnym_znaku_psuje_sume(string numer) => NumerKsef.Create(numer).Error.Code.ShouldBe("ksef.numer_suma");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("5265877635-20250826-0100001af629-AF")]
    [InlineData("5265877635-20251326-0100001AF629-AF")]
    [InlineData("5265877635-20250826-0100001AF629AF")]
    [InlineData("5265877635-20250826-010000-1AF629-AF")]
    [InlineData("526587763X-20250826-0100001AF629-AF")]
    public void Zly_format(string? numer) => NumerKsef.Create(numer).Error.Code.ShouldBe("ksef.numer_format");
}
