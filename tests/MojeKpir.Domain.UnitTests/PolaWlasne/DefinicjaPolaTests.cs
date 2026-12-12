using MojeKpir.Domain.PolaWlasne;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.UnitTests.PolaWlasne;

public sealed class DefinicjaPolaTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    private static DaneDefinicjiPola Dane(
        string klucz = "klasa_abc", string etykieta = "Klasa ABC", string typ = "choice", bool wymagane = false, bool wrazliwe = false, bool przeszukiwalne = false,
        string typEncji = "kontrahent", int kolejnosc = 10, string? grupa = null, string? opcje = "{}", string? domyslna = null) =>
        new(typEncji, klucz, etykieta, typ, wymagane, domyslna, kolejnosc, grupa, opcje, wrazliwe, przeszukiwalne);

    private static DefinicjaPola Nowa(DaneDefinicjiPola? dane = null) =>
        DefinicjaPola.Utworz(new DefinicjaPolaId(Guid.CreateVersion7()), Tenant, dane ?? Dane(), DateTimeOffset.UnixEpoch).Value;

    [Fact]
    public void Utworz_ustawia_pola_i_zglasza_zdarzenie()
    {
        var d = Nowa(Dane(grupa: "  Handel "));

        d.TypEncji.ShouldBe("kontrahent");
        d.Klucz.ShouldBe("klasa_abc");
        d.Grupa.ShouldBe("Handel");
        d.Zarchiwizowana.ShouldBeFalse();
        d.DomainEvents.OfType<DefinicjaPolaUtworzona>().Single().Klucz.ShouldBe("klasa_abc");
    }

    [Theory]
    [InlineData("")]
    [InlineData("Klasa")]
    [InlineData("1abc")]
    [InlineData("a-b")]
    [InlineData("a.b")]
    [InlineData("a b")]
    [InlineData("ąę")]
    [InlineData("abcdefghijabcdefghijabcdefghijabcdefghijX")]
    public void Utworz_odrzuca_niepoprawny_klucz(string klucz)
    {
        var wynik = DefinicjaPola.Utworz(new DefinicjaPolaId(Guid.CreateVersion7()), Tenant, Dane(klucz: klucz), DateTimeOffset.UnixEpoch);

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Type.ShouldBe(ErrorType.Validation);
        wynik.Error.Details!.ShouldContainKey("klucz");
    }

    [Fact]
    public void Utworz_zbiera_wszystkie_bledy()
    {
        var wynik = DefinicjaPola.Utworz(
            new DefinicjaPolaId(Guid.CreateVersion7()), Tenant, Dane(klucz: "X", etykieta: " ", typ: "", typEncji: "Zly Typ", kolejnosc: -1), DateTimeOffset.UnixEpoch);

        wynik.Error.Details!.Keys.ShouldBe(["klucz", "typ", "typEncji", "etykieta", "kolejnosc"], ignoreOrder: true);
    }

    [Fact]
    public void Pole_wrazliwe_nie_moze_byc_przeszukiwalne()
    {
        var wynik = DefinicjaPola.Utworz(new DefinicjaPolaId(Guid.CreateVersion7()), Tenant, Dane(wrazliwe: true, przeszukiwalne: true), DateTimeOffset.UnixEpoch);

        wynik.Error.Details!.ShouldContainKey("przeszukiwalne");
    }

    [Fact]
    public void Zmien_zmienia_etykiete_wymagalnosc_opcje_i_przeszukiwalnosc()
    {
        var d = Nowa();
        d.ClearDomainEvents();

        var wynik = d.Zmien(Dane(etykieta: "Nowa", wymagane: true, przeszukiwalne: true, kolejnosc: 30, grupa: "G", opcje: """{"wartosci":[]}"""));

        wynik.IsSuccess.ShouldBeTrue();
        (d.Etykieta, d.Wymagane, d.Przeszukiwalne, d.Kolejnosc, d.Grupa).ShouldBe(("Nowa", true, true, 30, "G"));
        d.DomainEvents.OfType<DefinicjaPolaZmieniona>().ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("typ")]
    [InlineData("klucz")]
    [InlineData("wrazliwe")]
    public void Zmien_nie_pozwala_zmienic_typu_klucza_ani_wrazliwosci(string pole)
    {
        var d = Nowa();
        var dane = pole switch
        {
            "typ" => Dane(typ: "text"),
            "klucz" => Dane(klucz: "inny"),
            _ => Dane(wrazliwe: true),
        };

        var wynik = d.Zmien(dane);

        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.ShouldContainKey(pole);
        d.Typ.ShouldBe("choice");
        d.Klucz.ShouldBe("klasa_abc");
        d.Wrazliwe.ShouldBeFalse();
    }

    [Fact]
    public void Zmiana_niepoprawna_nie_zmienia_stanu()
    {
        var d = Nowa();

        d.Zmien(Dane(etykieta: "")).IsFailure.ShouldBeTrue();

        d.Etykieta.ShouldBe("Klasa ABC");
    }

    [Fact]
    public void Archiwizacja_i_przywrocenie_sa_odwracalne_a_zarchiwizowanej_nie_mozna_zmieniac()
    {
        var d = Nowa();

        d.Archiwizuj().IsSuccess.ShouldBeTrue();
        d.Zarchiwizowana.ShouldBeTrue();
        d.Archiwizuj().IsFailure.ShouldBeTrue();
        d.Zmien(Dane()).Error.Code.ShouldBe("pole_wlasne.zarchiwizowane");
        d.Przywroc().IsSuccess.ShouldBeTrue();
        d.Przywroc().IsFailure.ShouldBeTrue();
        d.Zarchiwizowana.ShouldBeFalse();
    }

    [Fact]
    public void Kolejnosc_jest_walidowana()
    {
        var d = Nowa();

        d.UstawKolejnosc(50).IsSuccess.ShouldBeTrue();
        d.Kolejnosc.ShouldBe(50);
        d.UstawKolejnosc(-5).IsFailure.ShouldBeTrue();
        d.UstawKolejnosc(100_001).IsFailure.ShouldBeTrue();
    }
}
