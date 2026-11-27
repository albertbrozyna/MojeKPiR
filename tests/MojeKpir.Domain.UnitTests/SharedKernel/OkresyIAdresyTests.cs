using MojeKpir.Domain.SharedKernel.Adresy;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Procenty;
using MojeKpir.Domain.SharedKernel.Vat;

namespace MojeKpir.Domain.UnitTests.SharedKernel;

public sealed class OkresyIAdresyTests
{
    [Theory]
    [InlineData(RodzajOkresu.Miesiac)]
    [InlineData(RodzajOkresu.Kwartal)]
    [InlineData(RodzajOkresu.Rok)]
    public void Every_day_belongs_to_exactly_one_period_and_navigation_roundtrips(RodzajOkresu rodzaj)
    {
        for (var day = new DateOnly(2024, 1, 1); day.Year == 2024; day = day.AddDays(1))
        {
            var okres = OkresPodatkowy.Dla(day, rodzaj);
            okres.Zawiera(day).ShouldBeTrue();
            okres.Poprzedni().Zawiera(day).ShouldBeFalse();
            okres.Nastepny().Zawiera(day).ShouldBeFalse();
            okres.Nastepny().Poprzedni().ShouldBe(okres);
            okres.Poprzedni().Nastepny().ShouldBe(okres);
        }
    }

    [Fact]
    public void Boundaries_and_months()
    {
        var q = OkresPodatkowy.Kwartalny(2024, 1).Value;
        q.Poczatek.ShouldBe(new DateOnly(2024, 1, 1));
        q.Koniec.ShouldBe(new DateOnly(2024, 3, 31));
        q.Miesiace().Select(m => m.Miesiac).ShouldBe([1, 2, 3]);
        q.Kwartal.ShouldBe(1);
        q.Miesiac.ShouldBeNull();
        OkresPodatkowy.Miesieczny(2024, 2).Value.Koniec.ShouldBe(new DateOnly(2024, 2, 29));
        OkresPodatkowy.Roczny(2024).Value.Miesiace().Count.ShouldBe(12);
        OkresPodatkowy.Miesieczny(2024, 12).Value.Nastepny().ToString().ShouldBe("2025-01");
        OkresPodatkowy.Kwartalny(2024, 4).Value.ToString().ShouldBe("2024-Q4");
        OkresPodatkowy.Roczny(2024).Value.ToString().ShouldBe("2024");
    }

    [Fact]
    public void Invalid_periods_rejected()
    {
        OkresPodatkowy.Miesieczny(2024, 13).IsFailure.ShouldBeTrue();
        OkresPodatkowy.Kwartalny(2024, 0).IsFailure.ShouldBeTrue();
        OkresPodatkowy.Roczny(1).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Adres_pl_validation()
    {
        Adres.Create("Prosta", "1", null, "00-001", "Warszawa", KodKraju.PL).IsSuccess.ShouldBeTrue();

        var bad = Adres.Create(null, null, null, "00001", null, KodKraju.PL);
        bad.IsFailure.ShouldBeTrue();
        bad.Error.Details!.Keys.ShouldBe(["Miejscowosc", "KodPocztowy", "NrBudynku"], ignoreOrder: true);
    }

    [Fact]
    public void Adres_foreign_needs_line_and_city()
    {
        var de = KodKraju.Create("de").Value;
        Adres.Create("Hauptstrasse 5", null, null, "10115", "Berlin", de).IsSuccess.ShouldBeTrue();
        Adres.Create(null, null, null, null, "Berlin", de).IsFailure.ShouldBeTrue();
        KodKraju.Create("ZZ").IsFailure.ShouldBeTrue();
        default(KodKraju).Value.ShouldBe("PL");
    }

    [Fact]
    public void Procent_and_odliczenie()
    {
        Procent.Create(-0.1m).IsFailure.ShouldBeTrue();
        Procent.Create(100.1m).IsFailure.ShouldBeTrue();
        Procent.Create(23m).Value.Ulamek.ShouldBe(0.23m);
        ProcentOdliczenia.Pelne.Procent.Value.ShouldBe(100m);
        ProcentOdliczenia.Polowa.Procent.Value.ShouldBe(50m);
        ProcentOdliczenia.Brak.Procent.Value.ShouldBe(0m);
        ProcentOdliczenia.Inny(37.5m).Value.Procent.Value.ShouldBe(37.5m);
        ProcentOdliczenia.Inny(101m).IsFailure.ShouldBeTrue();
        ProcentOdliczenia.Pelne.ToString().ShouldBe("100%");
    }

    [Fact]
    public void StawkaVat_consistency()
    {
        StawkaVat.Procentowa(23m).Value.Wartosc!.Value.Value.ShouldBe(23m);
        StawkaVat.Procentowa(120m).IsFailure.ShouldBeTrue();
        StawkaVat.Bezwartosciowa(RodzajStawkiVat.Zwolniona).Value.Wartosc.ShouldBeNull();
        StawkaVat.Bezwartosciowa(RodzajStawkiVat.Procentowa).IsFailure.ShouldBeTrue();
        StawkaVat.Bezwartosciowa((RodzajStawkiVat)99).IsFailure.ShouldBeTrue();
        StawkaVat.Bezwartosciowa(RodzajStawkiVat.ZeroWdt).Value.ToString().ShouldBe("ZeroWdt");
        StawkaVat.Procentowa(8m).Value.ToString().ShouldBe("8%");
    }
}
