using MojeKpir.Domain.Katalog;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Katalog;

public sealed class PozycjaKatalogDomainTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static DanePozycjiKatalogu Dane(
        string? kod = "sku-001", string? nazwa = "Zeszyt", RodzajPozycji rodzaj = RodzajPozycji.Towar, string? jednostka = "szt", decimal cena = 6.5m,
        string? waluta = "PLN", string? stawka = null, string? pkwiu = null, string? cn = null, string? opis = null) =>
        new(kod, nazwa, rodzaj, jednostka, cena, waluta, stawka, pkwiu, cn, opis);

    private static PozycjaKatalogu Nowa(DanePozycjiKatalogu? dane = null) =>
        PozycjaKatalogu.Utworz(new PozycjaKataloguId(Guid.CreateVersion7()), Tenant, dane ?? Dane(), Teraz).Value;

    [Fact]
    public void Utworz_normalizuje_dane_i_zglasza_zdarzenie()
    {
        var p = Nowa(Dane(kod: " sku-001 ", nazwa: "  Zeszyt  ", jednostka: " SZT ", stawka: " ZW ", waluta: "eur", opis: "  "));
        p.Kod.ShouldBe("SKU-001");
        p.Nazwa.ShouldBe("Zeszyt");
        p.Jednostka.ShouldBe("szt");
        p.StawkaVat.ShouldBe("zw");
        p.Waluta.ShouldBe("EUR");
        p.Opis.ShouldBeNull();
        p.DomainEvents.OfType<PozycjaKataloguUtworzona>().ShouldHaveSingleItem();
    }

    [Fact]
    public void Domena_nie_zna_stawek_vat_przyjmuje_dowolny_poprawny_klucz() => Nowa(Dane(stawka: "xyz")).StawkaVat.ShouldBe("xyz");

    public static TheoryData<DanePozycjiKatalogu, string> Niepoprawne => new()
    {
        { Dane(kod: null), "kod" },
        { Dane(kod: "ma spacje"), "kod" },
        { Dane(kod: new string('A', 41)), "kod" },
        { Dane(nazwa: " "), "nazwa" },
        { Dane(nazwa: new string('x', 201)), "nazwa" },
        { Dane(rodzaj: (RodzajPozycji)9), "rodzaj" },
        { Dane(jednostka: ""), "jednostka" },
        { Dane(jednostka: "Ma Spacje"), "jednostka" },
        { Dane(cena: -0.01m), "cenaNetto" },
        { Dane(cena: 1.23456m), "cenaNetto" },
        { Dane(cena: 1_000_000_000m), "cenaNetto" },
        { Dane(waluta: "ZZZ"), "waluta" },
        { Dane(stawka: "23 %"), "stawkaVat" },
        { Dane(stawka: "dwanascie-a-bardzo"), "stawkaVat" },
        { Dane(pkwiu: "ab.cd"), "pkwiu" },
        { Dane(cn: "12"), "cn" },
        { Dane(opis: new string('o', 2001)), "opis" },
    };

    [Theory]
    [MemberData(nameof(Niepoprawne))]
    public void Utworz_odrzuca_niepoprawne_dane(DanePozycjiKatalogu dane, string pole)
    {
        var wynik = PozycjaKatalogu.Utworz(new PozycjaKataloguId(Guid.CreateVersion7()), Tenant, dane, Teraz);
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Details!.ShouldContainKey(pole);
    }

    [Fact]
    public void Akceptuje_brzegowe_wartosci()
    {
        var p = Nowa(Dane(cena: 0m, pkwiu: "62.01.11.0", cn: "12345678", kod: "A.B_C/1-2"));
        p.CenaNetto.ShouldBe(0m);
        p.Pkwiu.ShouldBe("62.01.11.0");
        p.Cn.ShouldBe("12345678");
    }

    [Fact]
    public void Archiwizacja_blokuje_edycje_a_przywrocenie_ja_odblokowuje()
    {
        var p = Nowa();
        p.Archiwizuj().IsSuccess.ShouldBeTrue();
        p.Archiwizuj().Error.Code.ShouldBe("katalog.zarchiwizowana");
        p.Zmien(Dane(nazwa: "Inna")).Error.Code.ShouldBe("katalog.zarchiwizowana");
        p.Przywroc().IsSuccess.ShouldBeTrue();
        p.Przywroc().Error.Code.ShouldBe("katalog.aktywna");
        p.Zmien(Dane(nazwa: "Inna")).IsSuccess.ShouldBeTrue();
        p.Nazwa.ShouldBe("Inna");
    }

    [Fact]
    public void Nieudana_zmiana_nie_modyfikuje_stanu()
    {
        var p = Nowa();
        p.Zmien(Dane(nazwa: "", cena: 99m)).IsFailure.ShouldBeTrue();
        p.Nazwa.ShouldBe("Zeszyt");
        p.CenaNetto.ShouldBe(6.5m);
    }

    [Fact]
    public void NormalizujKod_jest_niezalezny_od_kultury() => PozycjaKatalogu.NormalizujKod(" i-1 ").ShouldBe("I-1");
}
