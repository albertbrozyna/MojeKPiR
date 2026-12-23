using System.Globalization;
using MojeKpir.Domain.Kalendarz;

namespace MojeKpir.Domain.UnitTests.Kalendarz;

public sealed class DniUstawowoWolneTests
{
    [Theory]
    [InlineData(2000, "2000-04-23")]
    [InlineData(2008, "2008-03-23")]
    [InlineData(2025, "2025-04-20")]
    [InlineData(2026, "2026-04-05")]
    [InlineData(2027, "2027-03-28")]
    [InlineData(2038, "2038-04-25")]
    [InlineData(2049, "2049-04-18")]
    public void Wielkanoc(int rok, string data) => DniUstawowoWolne.Wielkanoc(rok).ShouldBe(DateOnly.Parse(data, CultureInfo.InvariantCulture));

    [Fact]
    public void Swieta_stale_i_ruchome_oraz_przesuniecie_terminu()
    {
        var dni = new DniUstawowoWolne([new(12, 24), new(12, 25), new(12, 26)], [0, 1, 49, 60]).Dla(2026);

        // Boże Ciało 2026 = 4 czerwca, Zielone Świątki = 24 maja.
        dni.ShouldBe([new(2026, 12, 24), new(2026, 12, 25), new(2026, 12, 26), new(2026, 4, 5), new(2026, 4, 6), new(2026, 5, 24), new(2026, 6, 4)]);
        DzienRoboczy.Przesun(new DateOnly(2026, 12, 25), PrzesuniecieNaDzienRoboczy.Nastepny, dni.Contains).ShouldBe(new DateOnly(2026, 12, 28));
    }
}
