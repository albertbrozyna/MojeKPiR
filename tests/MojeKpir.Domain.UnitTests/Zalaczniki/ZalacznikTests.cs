using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Domain.UnitTests.Zalaczniki;

public sealed class ZalacznikTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly Guid Wlasciciel = Guid.CreateVersion7();
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzis = new(2026, 12, 12);

    private static DaneWersjiZalacznika Dane(string nazwa = "faktura.pdf", char znak = 'a') =>
        new(nazwa, new string(znak, 64), "zaszyfrowany-klucz", "application/pdf", 1024, new string(znak, 64), StatusSkanu.Nieprzeskanowany);

    private static Zalacznik Nowy(DaneWersjiZalacznika? dane = null) =>
        Zalacznik.Utworz(new ZalacznikId(Guid.CreateVersion7()), new WersjaZalacznikaId(Guid.CreateVersion7()), Tenant, "Kontrahent", Wlasciciel, dane ?? Dane(), Guid.CreateVersion7(), Teraz).Value;

    private static WersjaZalacznikaId NowaWersja() => new(Guid.CreateVersion7());

    [Fact]
    public void Utworzenie_tworzy_wersje_1_normalizuje_typ_wlasciciela_i_zglasza_zdarzenie()
    {
        var z = Nowy();
        z.WlascicielTyp.ShouldBe("kontrahent");
        z.AktualnaWersja.ShouldBe(1);
        z.Wersje.Count.ShouldBe(1);
        z.Biezaca!.Numer.ShouldBe(1);
        z.Biezaca.Sha256.ShouldBe(new string('a', 64));
        z.Nazwa.ShouldBe("faktura.pdf");
        z.Usuniety.ShouldBeFalse();
        z.DomainEvents.OfType<ZalacznikUtworzony>().Single().WlascicielTyp.ShouldBe("kontrahent");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Typ_wlasciciela_jest_wymagany(string? typ) =>
        Zalacznik.Utworz(new ZalacznikId(Guid.CreateVersion7()), NowaWersja(), Tenant, typ, Wlasciciel, Dane(), null, Teraz).Error.Code.ShouldBe("zalaczniki.wlasciciel_typ");

    [Fact]
    public void Identyfikator_wlasciciela_jest_wymagany() =>
        Zalacznik.Utworz(new ZalacznikId(Guid.CreateVersion7()), NowaWersja(), Tenant, "kontrahent", Guid.Empty, Dane(), null, Teraz).Error.Code.ShouldBe("zalaczniki.wlasciciel_id");

    [Fact]
    public void Nowa_wersja_zwieksza_numer_i_aktualizuje_nazwe_a_stare_wersje_zostaja()
    {
        var z = Nowy();
        var wersja = z.DodajWersje(NowaWersja(), Dane("poprawiona.pdf", 'b'), null, Teraz.AddHours(1)).Value;
        wersja.Numer.ShouldBe(2);
        z.AktualnaWersja.ShouldBe(2);
        z.Nazwa.ShouldBe("poprawiona.pdf");
        z.Wersje.Select(w => w.Numer).ShouldBe([1, 2]);
        z.Wersje[0].Sha256.ShouldBe(new string('a', 64));
        z.DomainEvents.OfType<WersjaZalacznikaDodana>().Single().Numer.ShouldBe(2);
    }

    [Fact]
    public void Usuniety_zalacznik_nie_przyjmuje_wersji_a_limit_wersji_jest_egzekwowany()
    {
        var z = Nowy();
        for (var i = 2; i <= Zalacznik.MaksymalnaLiczbaWersji; i++)
        {
            z.DodajWersje(NowaWersja(), Dane(), null, Teraz).IsSuccess.ShouldBeTrue();
        }

        z.DodajWersje(NowaWersja(), Dane(), null, Teraz).Error.Code.ShouldBe("zalaczniki.limit_wersji");
        z.Usun(Dzis, null, Teraz).IsSuccess.ShouldBeTrue();
        z.DodajWersje(NowaWersja(), Dane(), null, Teraz).Error.Code.ShouldBe("zalaczniki.usuniety");
    }

    [Fact]
    public void Miekkie_usuniecie_i_przywrocenie()
    {
        var z = Nowy();
        z.Przywroc().Error.Code.ShouldBe("zalaczniki.aktywny");
        var uzytkownik = Guid.CreateVersion7();
        z.Usun(Dzis, uzytkownik, Teraz).IsSuccess.ShouldBeTrue();
        z.Usuniety.ShouldBeTrue();
        z.UsunietyPrzez.ShouldBe(uzytkownik);
        z.UsunietoO.ShouldBe(Teraz);
        z.Usun(Dzis, uzytkownik, Teraz).Error.Code.ShouldBe("zalaczniki.usuniety");
        z.Przywroc().IsSuccess.ShouldBeTrue();
        z.Usuniety.ShouldBeFalse();
        z.UsunietoO.ShouldBeNull();
    }

    [Fact]
    public void Retencja_blokuje_usuniecie_do_wlacznie_dnia_konca()
    {
        var z = Nowy();
        z.UstawRetencje(Dzis.AddDays(5), Dzis).IsSuccess.ShouldBeTrue();
        z.Usun(Dzis, null, Teraz).Error.Code.ShouldBe("zalaczniki.retencja");
        z.Usun(Dzis.AddDays(5), null, Teraz).Error.Code.ShouldBe("zalaczniki.retencja");
        z.Usun(Dzis.AddDays(6), null, Teraz).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Retencje_mozna_tylko_wydluzac_a_wygasla_mozna_zdjac()
    {
        var z = Nowy();
        z.UstawRetencje(Dzis.AddDays(-1), Dzis).Error.Code.ShouldBe("zalaczniki.retencja_data");
        z.UstawRetencje(Dzis.AddDays(30), Dzis).IsSuccess.ShouldBeTrue();
        z.UstawRetencje(Dzis.AddDays(10), Dzis).Error.Code.ShouldBe("zalaczniki.retencja_skrocenie");
        z.UstawRetencje(null, Dzis).Error.Code.ShouldBe("zalaczniki.retencja_skrocenie");
        z.UstawRetencje(Dzis.AddDays(60), Dzis).IsSuccess.ShouldBeTrue();
        z.RetencjaDo.ShouldBe(Dzis.AddDays(60));

        // Po wygaśnięciu retencji można ją zdjąć.
        z.UstawRetencje(null, Dzis.AddDays(61)).IsSuccess.ShouldBeTrue();
        z.RetencjaDo.ShouldBeNull();
    }

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("C:\\Users\\jan\\faktura.pdf", "faktura.pdf")]
    [InlineData("  .htaccess ", "htaccess")]
    [InlineData("a\u0000b\nc.pdf", "abc.pdf")]
    [InlineData("rachunek\u202Efdp.exe", "rachunekfdp.exe")]
    [InlineData("a<b>:c|d?.txt", "abcd.txt")]
    [InlineData("", "plik")]
    [InlineData(null, "plik")]
    [InlineData("////", "plik")]
    [InlineData("Zażółć gęślą.pdf", "Zażółć gęślą.pdf")]
    public void Nazwa_pliku_jest_sanityzowana(string? wejscie, string oczekiwana) => NazwaPliku.Sanityzuj(wejscie).ShouldBe(oczekiwana);

    [Fact]
    public void Nazwa_pliku_jest_obcinana_do_limitu() => NazwaPliku.Sanityzuj(new string('x', 500)).Length.ShouldBe(NazwaPliku.MaksymalnaDlugosc);

    [Fact]
    public void Wersja_zapisuje_sanityzowana_nazwe() =>
        Nowy(Dane("../../x/zly.pdf")).Biezaca!.Nazwa.ShouldBe("zly.pdf");
}
