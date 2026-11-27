using MojeKpir.Domain.Reguly;

namespace MojeKpir.Domain.UnitTests.Identity;

public sealed class ReguluDomainTests
{
    private static readonly ZrodloReguly Zrodlo = new("https://example.test", "Ustawa X", "art. 1");

    private static WartoscReguly W(string klucz, string json, string od, string? @do = null, StatusReguly status = StatusReguly.Niezweryfikowana) =>
        new(klucz, json, DateOnly.Parse(od, System.Globalization.CultureInfo.InvariantCulture),
            @do is null ? null : DateOnly.Parse(@do, System.Globalization.CultureInfo.InvariantCulture), Zrodlo,
            status == StatusReguly.Zweryfikowana ? new DateOnly(2026, 1, 1) : null, status);

    [Fact]
    public void Przedzial_jest_domkniety_na_obu_koncach()
    {
        var regula = W("vat.x", "1", "2025-01-01", "2025-12-31");

        regula.Obowiazuje(new DateOnly(2024, 12, 31)).ShouldBeFalse();
        regula.Obowiazuje(new DateOnly(2025, 1, 1)).ShouldBeTrue();
        regula.Obowiazuje(new DateOnly(2025, 12, 31)).ShouldBeTrue();
        regula.Obowiazuje(new DateOnly(2026, 1, 1)).ShouldBeFalse();
        W("vat.x", "1", "2025-01-01").Obowiazuje(new DateOnly(2999, 1, 1)).ShouldBeTrue();
    }

    [Fact]
    public void Nakladanie_przedzialow_tego_samego_klucza_jest_bledem_ale_rozne_klucze_sie_nie_wykluczaja()
    {
        HistoriaReguly.WalidujBrakNakladania([W("vat.x", "1", "2025-01-01", "2025-12-31"), W("vat.x", "2", "2026-01-01")]).IsSuccess.ShouldBeTrue();
        HistoriaReguly.WalidujBrakNakladania([W("vat.x", "1", "2025-01-01", "2026-01-01"), W("vat.x", "2", "2026-01-01")]).Error.Code.ShouldBe("regula.nakladanie");
        HistoriaReguly.WalidujBrakNakladania([W("vat.x", "1", "2025-01-01"), W("vat.x", "2", "2026-01-01")]).IsFailure.ShouldBeTrue();
        HistoriaReguly.WalidujBrakNakladania([W("vat.x", "1", "2025-01-01"), W("vat.y", "2", "2025-06-01")]).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Rozwiazywanie_daje_dokladnie_jedna_wartosc_w_pokrytym_zakresie_a_poza_nim_blad()
    {
        var historia = new[] { W("vat.x", "1", "2024-01-01", "2024-12-31"), W("vat.x", "2", "2025-01-01", "2025-06-30"), W("vat.x", "3", "2025-07-01") };
        var rng = new Random(7);
        for (var i = 0; i < 500; i++)
        {
            var day = new DateOnly(2024, 1, 1).AddDays(rng.Next(0, 1200));
            var resolved = HistoriaReguly.Rozwiaz(historia, "vat.x", day);
            resolved.IsSuccess.ShouldBeTrue();
            resolved.Value.Obowiazuje(day).ShouldBeTrue();
            historia.Count(w => w.Obowiazuje(day)).ShouldBe(1);
        }

        HistoriaReguly.Rozwiaz(historia, "vat.x", new DateOnly(2023, 12, 31)).Error.Code.ShouldBe("regula.brak_wartosci");
        HistoriaReguly.Rozwiaz(historia, "vat.nie", new DateOnly(2025, 1, 1)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Walidacja_wymaga_zrodla_poprawnego_klucza_i_spojnego_statusu()
    {
        W("vat.x", "1", "2025-01-01").Waliduj().IsSuccess.ShouldBeTrue();
        W("Zly Klucz", "1", "2025-01-01").Waliduj().Error.Code.ShouldBe("regula.klucz_niepoprawny");
        new WartoscReguly("vat.x", "1", new DateOnly(2025, 1, 1), null, new ZrodloReguly(string.Empty, "a", "b"), null, StatusReguly.Niezweryfikowana)
            .Waliduj().Error.Code.ShouldBe("regula.brak_zrodla");
        new WartoscReguly("vat.x", "1", new DateOnly(2025, 1, 1), null, Zrodlo, null, StatusReguly.Zweryfikowana)
            .Waliduj().Error.Code.ShouldBe("regula.weryfikacja_niespojna");
        W("vat.x", "1", "2025-02-01", "2025-01-01").Waliduj().Error.Code.ShouldBe("regula.przedzial_niepoprawny");
    }
}
