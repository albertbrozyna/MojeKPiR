using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Firmy;

public sealed class UlgaFirmyTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    private static UlgaFirmy Ulga(DateOnly od, DateOnly? doDnia = null) =>
        UlgaFirmy.Utworz(new UlgaFirmyId(Guid.CreateVersion7()), Tenant, "UlgaNaStart", od, doDnia).Value;

    [Fact]
    public void Zawieszenie_obejmuje_zakres_takze_suma_kolejnych_okresow()
    {
        static UlgaFirmy Okres(string rodzaj, DateOnly od, DateOnly? doDnia) => UlgaFirmy.Utworz(new(Guid.CreateVersion7()), new(Guid.CreateVersion7()), rodzaj, od, doDnia).Value;
        var (od, koniec) = (new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30));
        ZawieszenieDzialalnosci.CalyOkres([], od, koniec).ShouldBeFalse();
        ZawieszenieDzialalnosci.CalyOkres([Okres("UlgaNaStart", od, null)], od, koniec).ShouldBeFalse();
        ZawieszenieDzialalnosci.CalyOkres([Okres("Zawieszenie", od.AddDays(1), null)], od, koniec).ShouldBeFalse();
        ZawieszenieDzialalnosci.CalyOkres([Okres("Zawieszenie", od, koniec.AddDays(-1))], od, koniec).ShouldBeFalse();
        ZawieszenieDzialalnosci.CalyOkres([Okres("Zawieszenie", new(2026, 11, 11), koniec), Okres("Zawieszenie", new(2026, 10, 1), new(2026, 11, 10))], od, koniec).ShouldBeTrue();
        ZawieszenieDzialalnosci.CalyOkres([Okres("Zawieszenie", new(2026, 11, 12), koniec), Okres("Zawieszenie", new(2026, 10, 1), new(2026, 11, 10))], od, koniec).ShouldBeFalse();
        ZawieszenieDzialalnosci.Dzien([Okres("Zawieszenie", od, null)], od.AddDays(-1)).ShouldBeFalse();
    }

    [Fact]
    public void Okres_odwrocony_jest_odrzucony() =>
        UlgaFirmy.Utworz(new UlgaFirmyId(Guid.CreateVersion7()), Tenant, "X", new DateOnly(2026, 2, 1), new DateOnly(2026, 1, 1)).Error.Code
            .ShouldBe("firma.ulga_okres");

    [Fact]
    public void Nakladanie_okresow_uwzglednia_okresy_otwarte()
    {
        var otwarta = Ulga(new DateOnly(2026, 1, 1));
        otwarta.Nakladasie(new DateOnly(2030, 1, 1), null).ShouldBeTrue();
        var zamknieta = Ulga(new DateOnly(2026, 1, 1), new DateOnly(2026, 6, 30));
        zamknieta.Nakladasie(new DateOnly(2026, 6, 30), null).ShouldBeTrue();
        zamknieta.Nakladasie(new DateOnly(2026, 7, 1), null).ShouldBeFalse();
    }

    [Fact]
    public void Zakonczenie_ustawia_date_i_nie_powtarza_sie()
    {
        var ulga = Ulga(new DateOnly(2026, 1, 1));
        ulga.Zakoncz(new DateOnly(2025, 12, 31)).Error.Code.ShouldBe("firma.ulga_okres");
        ulga.Zakoncz(new DateOnly(2026, 3, 1)).IsSuccess.ShouldBeTrue();
        ulga.Do.ShouldBe(new DateOnly(2026, 3, 1));
        ulga.Zakoncz(new DateOnly(2026, 4, 1)).Error.Code.ShouldBe("firma.ulga_zakonczona");
    }
}

public sealed class StanPoczatkowyTests
{
    private static readonly WartosciStanuPoczatkowego Ok = new(1000m, 400m, 0m, 100m, 0m, 200m, 300m, [new StrataZLatUbieglych(2024, 500m, 100m)], null);

    private static StanPoczatkowy Nowy() => StanPoczatkowy.Utworz(new StanPoczatkowyId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), 2026, Ok).Value;

    [Fact]
    public void Walidacja_odrzuca_kwoty_ujemne_i_niepoprawne_straty()
    {
        var zle = Ok with { KosztyNarastajaco = -1m, Straty = [new StrataZLatUbieglych(2024, 100m, 200m)] };
        var wynik = StanPoczatkowy.Utworz(new StanPoczatkowyId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), 2026, zle);
        wynik.Error.Details!.Keys.ShouldBe([nameof(zle.KosztyNarastajaco), nameof(zle.Straty)], ignoreOrder: true);
    }

    [Fact]
    public void Po_zatwierdzeniu_zmiana_tylko_korekta_z_powodem()
    {
        var stan = Nowy();
        stan.Zapisz(Ok with { PrzychodNarastajaco = 2000m }).IsSuccess.ShouldBeTrue();
        stan.Zatwierdz().IsSuccess.ShouldBeTrue();

        stan.Zapisz(Ok).Error.Code.ShouldBe("firma.stan_zatwierdzony");
        stan.Zatwierdz().Error.Code.ShouldBe("firma.stan_zatwierdzony");
        stan.Koryguj(Ok, " ").Error.Code.ShouldBe("firma.korekta_powod");
        stan.Koryguj(Ok with { PrzychodNarastajaco = 1500m }, "Błąd przepisania").IsSuccess.ShouldBeTrue();
        stan.LiczbaKorekt.ShouldBe(1);
        stan.Wartosci.PrzychodNarastajaco.ShouldBe(1500m);
    }

    [Fact]
    public void Korekta_roboczego_stanu_jest_niedozwolona() =>
        Nowy().Koryguj(Ok, "powód").Error.Code.ShouldBe("firma.stan_roboczy");
}
