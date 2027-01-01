using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Domain.UnitTests.SrodkiTrwale;

public sealed class LimitKosztuTests
{
    [Theory]
    [InlineData(240_000, 100_000, 60)]
    [InlineData(223_000, 100_000, 60)]
    [InlineData(190_001, 150_000, 36)]
    public void Suma_kosztow_jest_rowna_limitowi_mimo_zaokraglen(int wartosc, int limit, int miesiace)
    {
        var odpis = decimal.Round((decimal)wartosc / miesiace, 2);
        decimal suma = 0m, koszt = 0m;
        for (var i = 1; i <= miesiace; i++)
        {
            var kwota = i == miesiace ? wartosc - suma : odpis;
            koszt += LimitKosztu.Koszt(kwota, suma, wartosc, limit);
            suma += kwota;
        }

        koszt.ShouldBe(limit);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(150_000)]
    public void Bez_limitu_i_ponizej_limitu_caly_odpis_jest_kosztem(int? limit) => LimitKosztu.Koszt(1_234.56m, 5_000m, 100_000m, limit).ShouldBe(1_234.56m);
}
