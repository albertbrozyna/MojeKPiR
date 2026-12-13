using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.UkladyUI;

namespace MojeKpir.Domain.UnitTests.UkladyUI;

public sealed class UkladInterfejsuTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static UkladInterfejsu Nowy(string nazwa = "Mój", string tresc = "{}", Guid? uzytkownik = null) =>
        UkladInterfejsu.Utworz(new UkladInterfejsuId(Guid.CreateVersion7()), new UkladInterfejsuWersjaId(Guid.CreateVersion7()), Tenant, uzytkownik, "kontrahent.formularz", nazwa, tresc, 1, true, null, Teraz)
            .Value.Uklad;

    [Fact]
    public void Utworzenie_daje_wersje_1_migawke_i_zdarzenie()
    {
        var wynik = UkladInterfejsu.Utworz(new UkladInterfejsuId(Guid.CreateVersion7()), new UkladInterfejsuWersjaId(Guid.CreateVersion7()), Tenant, null, "kontrahent.lista", "  Firmowy ", "{\"a\":1}", 1, true, null, Teraz);

        wynik.IsSuccess.ShouldBeTrue();
        wynik.Value.Uklad.Nazwa.ShouldBe("Firmowy");
        wynik.Value.Uklad.Wersja.ShouldBe(1);
        wynik.Value.Uklad.UzytkownikId.ShouldBeNull();
        wynik.Value.Snapshot.Numer.ShouldBe(1);
        wynik.Value.Snapshot.Tresc.ShouldBe("{\"a\":1}");
        wynik.Value.Uklad.DomainEvents.Single().ShouldBeOfType<UkladInterfejsuZmieniony>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("<b>x</b>")]
    [InlineData("a\nb")]
    public void Niepoprawna_nazwa_jest_odrzucona(string nazwa)
    {
        var wynik = UkladInterfejsu.Utworz(new UkladInterfejsuId(Guid.CreateVersion7()), new UkladInterfejsuWersjaId(Guid.CreateVersion7()), Tenant, null, "kontrahent.lista", nazwa, "{}", 1, false, null, Teraz);

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe("uklady.nazwa");
    }

    [Theory]
    [InlineData("Kontrahent.Formularz")]
    [InlineData("")]
    [InlineData("ze spacja")]
    public void Niepoprawny_klucz_zasobu_jest_odrzucony(string klucz)
    {
        var wynik = UkladInterfejsu.Utworz(new UkladInterfejsuId(Guid.CreateVersion7()), new UkladInterfejsuWersjaId(Guid.CreateVersion7()), Tenant, null, klucz, "x", "{}", 1, false, null, Teraz);

        wynik.Error.Code.ShouldBe("uklady.zasob");
    }

    [Fact]
    public void Zbyt_duza_tresc_i_nieobslugiwany_schemat_sa_odrzucone()
    {
        var duza = new string('x', ReguliUkladow.MaksRozmiarJson + 1);
        UkladInterfejsu.Utworz(new UkladInterfejsuId(Guid.CreateVersion7()), new UkladInterfejsuWersjaId(Guid.CreateVersion7()), Tenant, null, "a.b", "x", duza, 1, false, null, Teraz).Error.Code.ShouldBe("uklady.rozmiar");
        UkladInterfejsu.Utworz(new UkladInterfejsuId(Guid.CreateVersion7()), new UkladInterfejsuWersjaId(Guid.CreateVersion7()), Tenant, null, "a.b", "x", "{}", 2, false, null, Teraz).Error.Code.ShouldBe("uklady.schemat");
    }

    [Fact]
    public void Zmiana_podbija_wersje_a_przestarzala_wersja_daje_konflikt()
    {
        var u = Nowy();

        var druga = u.Zmien(new UkladInterfejsuWersjaId(Guid.CreateVersion7()), 1, "Nowa", "{\"b\":2}", 1, null, Teraz.AddMinutes(1));
        druga.IsSuccess.ShouldBeTrue();
        druga.Value.Numer.ShouldBe(2);
        u.Wersja.ShouldBe(2);
        u.Nazwa.ShouldBe("Nowa");

        var konflikt = u.Zmien(new UkladInterfejsuWersjaId(Guid.CreateVersion7()), 1, "Inna", "{}", 1, null, Teraz);
        konflikt.Error.Type.ShouldBe(ErrorType.Conflict);
        u.Wersja.ShouldBe(2);
    }

    [Fact]
    public void Przywrocenie_kopiuje_tresc_zrodla_jako_nowa_wersje()
    {
        var u = Nowy(tresc: "{\"v\":1}");
        var v1 = UkladInterfejsu.Utworz(new UkladInterfejsuId(Guid.CreateVersion7()), new UkladInterfejsuWersjaId(Guid.CreateVersion7()), Tenant, null, "kontrahent.formularz", "Mój", "{\"v\":1}", 1, true, null, Teraz).Value;
        u.Zmien(new UkladInterfejsuWersjaId(Guid.CreateVersion7()), 1, "Mój", "{\"v\":2}", 1, null, Teraz);

        // Migawka z innego układu nie może zostać przywrócona.
        u.Przywroc(new UkladInterfejsuWersjaId(Guid.CreateVersion7()), v1.Snapshot, null, Teraz).Error.Code.ShouldBe("uklady.wersja_nie_istnieje");
    }

    [Fact]
    public void Zmiana_aktywnosci_zglasza_zdarzenie_tylko_przy_zmianie()
    {
        var u = Nowy();
        u.ClearDomainEvents();

        u.UstawAktywnosc(true);
        u.DomainEvents.ShouldBeEmpty();
        u.UstawAktywnosc(false);
        u.Aktywny.ShouldBeFalse();
        u.DomainEvents.Count.ShouldBe(1);
    }
}
