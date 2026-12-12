using MojeKpir.Domain.Akcje;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Akcje;

public sealed class AkcjeDomainTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DaneDostosowania Puste = new(false, null, null, null, null, null, null, null);

    [Fact]
    public void Poprawne_dostosowanie_jest_tworzone_i_zglasza_zdarzenie()
    {
        var dane = new DaneDostosowania(false, " Do archiwum ", -5, "Więcej", "inventory_2", "Na pewno?", "Ctrl+Shift+K", "danger");

        var wynik = DostosowanieAkcji.Utworz(new DostosowanieAkcjiId(Guid.CreateVersion7()), Tenant, null, "kontrahent", "archiwizuj", dane);

        wynik.IsSuccess.ShouldBeTrue();
        wynik.Value.Etykieta.ShouldBe("Do archiwum");
        wynik.Value.UzytkownikId.ShouldBeNull();
        wynik.Value.DomainEvents.Single().ShouldBeOfType<DostosowanieAkcjiZmienione>();
    }

    [Theory]
    [InlineData("etykieta")]
    [InlineData("kolejnosc")]
    [InlineData("grupa")]
    [InlineData("ikona")]
    [InlineData("potwierdzenie")]
    [InlineData("skrot")]
    [InlineData("styl")]
    public void Niepoprawne_pola_dostosowania_sa_odrzucane(string pole)
    {
        var dane = pole switch
        {
            "etykieta" => Puste with { Etykieta = new string('x', ReguliAkcji.MaksEtykieta + 1) },
            "kolejnosc" => Puste with { Kolejnosc = 5000 },
            "grupa" => Puste with { Grupa = " " },
            "ikona" => Puste with { Ikona = "<script>" },
            "potwierdzenie" => Puste with { Potwierdzenie = new string('x', ReguliAkcji.MaksPotwierdzenie + 1) },
            "skrot" => Puste with { Skrot = "Win+K" },
            _ => Puste with { Styl = "neon" },
        };

        var wynik = DostosowanieAkcji.Utworz(new DostosowanieAkcjiId(Guid.CreateVersion7()), Tenant, null, "kontrahent", "edytuj", dane);

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.ContainsKey(pole).ShouldBeTrue();
    }

    [Theory]
    [InlineData("Kontrahent", "edytuj")]
    [InlineData("kontrahent", "Edytuj akcję")]
    [InlineData("", "edytuj")]
    public void Niepoprawne_kody_sa_odrzucane(string typ, string kod) =>
        DostosowanieAkcji.Utworz(new DostosowanieAkcjiId(Guid.CreateVersion7()), Tenant, null, typ, kod, Puste).IsFailure.ShouldBeTrue();

    [Fact]
    public void Akcja_wlasna_wymaga_prefiksu_kodu_i_uruchamia_sie_tylko_gdy_wlaczona()
    {
        var id = new AkcjaWlasnaId(Guid.CreateVersion7());
        AkcjaWlasna.Utworz(id, Tenant, "kontrahent", "synchronizuj", "Sync", "webhook", "{}", "sekret", DateTimeOffset.UnixEpoch).IsFailure.ShouldBeTrue();

        var a = AkcjaWlasna.Utworz(id, Tenant, "kontrahent", "wlasna.sync", "Sync", "webhook", "{}", "sekret", DateTimeOffset.UnixEpoch).Value;
        a.ClearDomainEvents();
        a.Uruchom(Guid.CreateVersion7(), "abc", null, DateTimeOffset.UnixEpoch).IsSuccess.ShouldBeTrue();
        a.DomainEvents.Single().ShouldBeOfType<AkcjaWlasnaUruchomiona>().ZasobId.ShouldBe("abc");

        a.Zmien("kontrahent", "Sync", "webhook", "{}", wlaczona: false).IsSuccess.ShouldBeTrue();
        a.ClearDomainEvents();
        a.Uruchom(Guid.CreateVersion7(), null, null, DateTimeOffset.UnixEpoch).IsFailure.ShouldBeTrue();
        a.DomainEvents.ShouldBeEmpty();
    }
}
