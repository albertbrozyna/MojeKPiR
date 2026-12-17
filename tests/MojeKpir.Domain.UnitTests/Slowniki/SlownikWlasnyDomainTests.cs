using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Slowniki;

namespace MojeKpir.Domain.UnitTests.Slowniki;

public sealed class SlownikWlasnyDomainTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 17, 10, 0, 0, TimeSpan.Zero);

    private static TekstWielojezyczny T(string? tekst, Dictionary<string, string>? tlumaczenia = null) => new(tekst, tlumaczenia);

    private static SlownikWlasny Nowy(string kod = "branze") =>
        SlownikWlasny.Utworz(new SlownikWlasnyId(Guid.CreateVersion7()), Tenant, kod, T("Branże"), null, Teraz).Value;

    [Fact]
    public void Utworz_normalizuje_kod_i_buduje_nazwe_wielojezyczna()
    {
        var s = SlownikWlasny.Utworz(
            new SlownikWlasnyId(Guid.CreateVersion7()), Tenant, " Branze ", T(" Branże ", new() { ["EN"] = "Industries", ["de"] = " " }), "  ", Teraz).Value;
        s.Kod.ShouldBe("branze");
        s.Aktywny.ShouldBeTrue();
        s.Opis.ShouldBeNull();
        s.Nazwa.Resolve(["en"]).ShouldBe("Industries");
        s.Nazwa.Resolve(["de", "pl"]).ShouldBe("Branże");
    }

    [Theory]
    [InlineData("")]
    [InlineData("-zly")]
    [InlineData("ma spacje")]
    [InlineData("zły")]
    public void Niepoprawny_kod_jest_odrzucany(string kod) =>
        SlownikWlasny.Utworz(new SlownikWlasnyId(Guid.CreateVersion7()), Tenant, kod, T("X"), null, Teraz).Error.Code.ShouldBe("slownik.kod");

    [Fact]
    public void Nazwa_wymagana_i_kody_jezykow_walidowane()
    {
        SlownikWlasny.Utworz(new SlownikWlasnyId(Guid.CreateVersion7()), Tenant, "a", T(" "), null, Teraz).Error.Code.ShouldBe("slownik.tekst");
        SlownikWlasny.Utworz(new SlownikWlasnyId(Guid.CreateVersion7()), Tenant, "a", T("X", new() { ["!!"] = "y" }), null, Teraz).Error.Code.ShouldBe("slownik.tekst");
        SlownikWlasny.Utworz(new SlownikWlasnyId(Guid.CreateVersion7()), Tenant, "a", T(new string('x', 201)), null, Teraz).Error.Code.ShouldBe("slownik.tekst");
    }

    [Fact]
    public void Pozycje_sa_dodawane_na_koncu_i_unikalne_takze_nieaktywne()
    {
        var s = Nowy();
        s.DodajPozycje("IT", T("Informatyka"), "#00AAFF", null).IsSuccess.ShouldBeTrue();
        s.DodajPozycje("handel", T("Handel"), null, " 47 ").IsSuccess.ShouldBeTrue();
        s.Pozycje.Select(p => (p.Kod, p.Kolejnosc)).ShouldBe([("it", 10), ("handel", 20)]);
        s.Pozycje[0].Kolor.ShouldBe("#00aaff");
        s.Pozycje[1].Wartosc.ShouldBe("47");

        s.DezaktywujPozycje("it").IsSuccess.ShouldBeTrue();
        s.DodajPozycje("it", T("Inne"), null, null).Error.Code.ShouldBe("slownik.pozycja_istnieje");
        s.DodajPozycje("x", T("X"), "red", null).Error.Code.ShouldBe("slownik.niepoprawny");
        s.DodajPozycje("x", T("X"), null, new string('w', 201)).Error.Code.ShouldBe("slownik.niepoprawny");
    }

    [Fact]
    public void Dezaktywacja_i_aktywacja_pozycji_oraz_slownika_sa_idempotentnie_kontrolowane()
    {
        var s = Nowy();
        s.DodajPozycje("a", T("A"), null, null);
        s.DezaktywujPozycje("a").IsSuccess.ShouldBeTrue();
        s.Pozycje.Single().Aktywna.ShouldBeFalse();
        s.DezaktywujPozycje("a").Error.Code.ShouldBe("slownik.pozycja_juz_nieaktywna");
        s.AktywujPozycje("A").IsSuccess.ShouldBeTrue();
        s.AktywujPozycje("a").Error.Code.ShouldBe("slownik.pozycja_juz_aktywna");
        s.DezaktywujPozycje("brak").Error.Code.ShouldBe("slownik.pozycja_nie_istnieje");

        s.Dezaktywuj().IsSuccess.ShouldBeTrue();
        s.Dezaktywuj().Error.Code.ShouldBe("slownik.juz_nieaktywny");
        s.Aktywuj().IsSuccess.ShouldBeTrue();
        s.Aktywuj().Error.Code.ShouldBe("slownik.juz_aktywny");
    }

    [Fact]
    public void Zmiana_pozycji_zachowuje_kod_kolejnosc_i_stan()
    {
        var s = Nowy();
        s.DodajPozycje("a", T("A"), null, null);
        s.DezaktywujPozycje("a");
        s.ZmienPozycje("a", T("Nowa", new() { ["en"] = "New" }), "#112233", "w").IsSuccess.ShouldBeTrue();
        var p = s.Pozycje.Single();
        (p.Kod, p.Kolejnosc, p.Aktywna, p.Kolor, p.Wartosc).ShouldBe(("a", 10, false, "#112233", "w"));
        p.Etykieta.Resolve(["en"]).ShouldBe("New");
        s.ZmienPozycje("brak", T("X"), null, null).Error.Code.ShouldBe("slownik.pozycja_nie_istnieje");
    }

    [Fact]
    public void Kolejnosc_wymaga_pelnej_permutacji_kodow()
    {
        var s = Nowy();
        s.DodajPozycje("a", T("A"), null, null);
        s.DodajPozycje("b", T("B"), null, null);
        s.DodajPozycje("c", T("C"), null, null);
        s.UstawKolejnosc(["a", "b"]).Error.Code.ShouldBe("slownik.kolejnosc");
        s.UstawKolejnosc(["a", "a", "b"]).Error.Code.ShouldBe("slownik.kolejnosc");
        s.UstawKolejnosc(["a", "b", "x"]).Error.Code.ShouldBe("slownik.kolejnosc");
        s.UstawKolejnosc(["C", "a", "b"]).IsSuccess.ShouldBeTrue();
        s.Pozycje.Select(p => p.Kod).ShouldBe(["c", "a", "b"]);
    }

    [Fact]
    public void Limit_pozycji_jest_egzekwowany()
    {
        var s = Nowy();
        for (var i = 0; i < SlownikWlasny.MaksymalnaLiczbaPozycji; i++)
        {
            s.DodajPozycje($"p{i}", T("P"), null, null).IsSuccess.ShouldBeTrue();
        }

        s.DodajPozycje("nadmiar", T("N"), null, null).Error.Code.ShouldBe("slownik.limit_pozycji");
    }
}
