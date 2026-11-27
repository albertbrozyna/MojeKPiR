using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Domain.UnitTests.Identity;

public sealed class TenancyDomainTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static TenantId NewTenant() => new(Guid.CreateVersion7());

    private static Rola Role(bool system = false) =>
        Rola.Utworz(new RolaId(Guid.CreateVersion7()), NewTenant(), "R", null, system ? "Owner" : null, ["a.odczyt", "b.edytuj"]).Value;

    [Fact]
    public void Rola_systemowa_jest_niezmienialna_i_nieusuwalna_ale_synchronizowalna()
    {
        var rola = Role(system: true);

        rola.ZmienOpis("Inna", null).Error.Code.ShouldBe("rola.systemowa_niezmienialna");
        rola.UstawUprawnienia([]).IsFailure.ShouldBeTrue();
        rola.MoznaUsunac().IsFailure.ShouldBeTrue();
        rola.SynchronizujSystemowa(["a.odczyt", "b.edytuj", "c.nowe"]);
        rola.Uprawnienia.Count.ShouldBe(3);
    }

    [Fact]
    public void Rola_wlasna_zmienia_nazwe_i_uprawnienia_bez_duplikatow()
    {
        var rola = Role();

        rola.UstawUprawnienia(["x.y", "x.y", "a.b"]).IsSuccess.ShouldBeTrue();

        rola.Uprawnienia.ShouldBe(["a.b", "x.y"]);
        rola.ZmienOpis(" ", null).Error.Code.ShouldBe("rola.nazwa_niepoprawna");
        rola.MoznaUsunac().IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Czlonkostwo_dodaje_i_odbiera_role_oraz_zglasza_zdarzenia()
    {
        var rola = new RolaId(Guid.CreateVersion7());
        var inna = new RolaId(Guid.CreateVersion7());
        var czlonkostwo = Czlonkostwo.Utworz(new CzlonkostwoId(Guid.CreateVersion7()), NewTenant(), new UserId(Guid.CreateVersion7()), rola, T0);

        czlonkostwo.DodajRole(rola).Error.Code.ShouldBe("czlonkostwo.rola_juz_przypisana");
        czlonkostwo.DodajRole(inna).IsSuccess.ShouldBeTrue();
        czlonkostwo.OdbierzRole(rola).IsSuccess.ShouldBeTrue();
        czlonkostwo.OdbierzRole(rola).Error.Type.ShouldBe(MojeKpir.Domain.SharedKernel.Results.ErrorType.NotFound);
        czlonkostwo.Zawies();
        czlonkostwo.JestAktywne.ShouldBeFalse();
        czlonkostwo.DomainEvents.OfType<CzlonkostwoZmienione>().Count().ShouldBeGreaterThan(3);
    }

    [Fact]
    public void Zaproszenie_jest_jednorazowe_wygasa_i_wymaga_potwierdzonego_tego_samego_emaila()
    {
        Zaproszenie Nowe() => Zaproszenie.Utworz(
            new ZaproszenieId(Guid.CreateVersion7()), NewTenant(), "Ala@Example.com", new RolaId(Guid.CreateVersion7()), "h", new UserId(Guid.CreateVersion7()), T0, TimeSpan.FromDays(7));

        var z = Nowe();
        z.Akceptuj("ala@example.com", emailPotwierdzony: false, T0.AddDays(1)).IsFailure.ShouldBeTrue();
        z.Akceptuj("inny@example.com", true, T0.AddDays(1)).IsFailure.ShouldBeTrue();
        z.Akceptuj(" ALA@example.COM ", true, T0.AddDays(1)).IsSuccess.ShouldBeTrue();
        z.Akceptuj("ala@example.com", true, T0.AddDays(1)).IsFailure.ShouldBeTrue();

        Nowe().Akceptuj("ala@example.com", true, T0.AddDays(7)).IsFailure.ShouldBeTrue();
        var anulowane = Nowe();
        anulowane.Anuluj().IsSuccess.ShouldBeTrue();
        anulowane.Akceptuj("ala@example.com", true, T0).IsFailure.ShouldBeTrue();
        anulowane.Anuluj().Error.Code.ShouldBe("zaproszenie.nieaktywne");
    }

    [Fact]
    public void Tenant_wymaga_nazwy()
    {
        Tenant.Utworz(NewTenant(), " ", new UserId(Guid.CreateVersion7()), T0).IsFailure.ShouldBeTrue();
        var ok = Tenant.Utworz(NewTenant(), " Firma ", new UserId(Guid.CreateVersion7()), T0);
        ok.Value.Nazwa.ShouldBe("Firma");
        ok.Value.DomainEvents.OfType<TenantUtworzony>().ShouldHaveSingleItem();
    }
}
