using MojeKpir.Domain.Kpir;

namespace MojeKpir.Domain.UnitTests.Kpir;

public sealed class UjecieKasoweTests
{
    private static readonly decimal[] Narastajaco = [41m, 82m, 123.01m];

    [Fact]
    public void Czesci_sumuja_sie_do_calosci_co_do_grosza()
    {
        var calosc = new CzescDokumentu(0m, [new("zakup_towarow", 33.33m), new("pozostale_wydatki", 66.68m)]);
        var ujete = CzescDokumentu.Zero;
        foreach (var zaplacono in Narastajaco)
        {
            ujete = ujete.Plus(calosc.Dla(zaplacono, 123.01m).Minus(ujete));
        }

        calosc.Minus(ujete).Pusta.ShouldBeTrue();
    }

    [Theory]
    [InlineData(500, 1230, 406.50)]
    [InlineData(1230, 1230, 1000)]
    [InlineData(-246, -1230, 200)]
    [InlineData(100, 0, 0)]
    public void Przychod_proporcjonalnie_do_zaplaty(double zaplacono, double brutto, double oczekiwane) =>
        new CzescDokumentu(1000m, []).Dla((decimal)zaplacono, (decimal)brutto).Przychod.ShouldBe((decimal)oczekiwane);
}
