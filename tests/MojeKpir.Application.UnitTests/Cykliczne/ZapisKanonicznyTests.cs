using MojeKpir.Application.Cykliczne;
using MojeKpir.Domain.Cykliczne;

namespace MojeKpir.Application.UnitTests.Cykliczne;

/// <summary>Skrót zgody na automat: te same dane zawsze dają ten sam zapis, a każda istotna różnica — inny.</summary>
public sealed class ZapisKanonicznyTests
{
    [Fact]
    public void Zapis_kwoty_nie_zalezy_od_liczby_zer() => ZapisKanoniczny.Z(new { Kwota = 100m }).ShouldBe(ZapisKanoniczny.Z(new { Kwota = 100.00m }));

    [Fact]
    public void Rozne_dane_maja_rozny_zapis()
    {
        object?[] dane =
        [
            null, string.Empty, "a", new[] { "a" }, new[] { "a", "b" }, new[] { "ab" }, new { A = "x", B = (string?)null }, new { A = (string?)null, B = "x" }, 1m, "1", new DateOnly(2026, 1, 1),
            new ZmianaCeny(new DateOnly(2026, 1, 1), 5m), new ZmianaCeny(new DateOnly(2026, 1, 1), 5.01m), OkresFaktury.Biezacy, true,
        ];
        dane.Select(ZapisKanoniczny.Z).Distinct().Count().ShouldBe(dane.Length);
    }
}
