using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Przelewy;

public sealed class PaczkaPrzelewowTests
{
    private const string Skrot = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private static readonly TenantId Firma = new(Guid.CreateVersion7());
    private static readonly Guid Osoba = Guid.CreateVersion7();
    private static readonly DateOnly Dzis = new(2026, 12, 21);
    private static readonly DateTimeOffset Teraz = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly DanePaczki Dane = new("Koniec roku", Guid.CreateVersion7(), Dzis, "elixir-o");

    private static PozycjaPaczki Pozycja(decimal kwota = 100m) => PozycjaPaczki.Utworz(
        new(Guid.CreateVersion7()), Firma,
        new DanePozycjiPaczki("rozrachunek", new OdbiorcaPrzelewu("Dostawca", null, null, "1234563218", Guid.CreateVersion7(), Guid.CreateVersion7(), "szyfr", "PL**1"), kwota, "FV/1", Guid.CreateVersion7())).Value;

    private static PaczkaPrzelewow Paczka(params PozycjaPaczki[] pozycje) =>
        PaczkaPrzelewow.Utworz(new(Guid.CreateVersion7()), Firma, Dane, pozycje.Length == 0 ? [Pozycja()] : pozycje, Dzis, Osoba, Teraz).Value;

    private static void Sprawdz(PaczkaPrzelewow p, PoziomSprawdzenia poziom, bool obowiazkowa = true, string kod = "kod", DateOnly? dzien = null) =>
        p.Zweryfikuj(p.Pozycje.ToDictionary(x => x.Id, _ => (IReadOnlyList<WynikSprawdzeniaPrzelewu>)[new WynikSprawdzeniaPrzelewu(kod, poziom)]), obowiazkowa, dzien ?? Dzis).IsSuccess.ShouldBeTrue();

    [Fact]
    public void Pelna_droga_od_roboczej_do_zrealizowanej()
    {
        var p = Paczka(Pozycja(100m), Pozycja(50.5m));
        (p.Stan, p.LiczbaPozycji, p.Suma).ShouldBe((StanPaczki.Robocza, 2, 150.5m));
        p.Wygeneruj("x.pli", Skrot, Osoba, Dzis, Teraz).Error.ShouldBe(BledyPaczki.Niezweryfikowana);
        Sprawdz(p, PoziomSprawdzenia.Ostrzezenie);
        p.Stan.ShouldBe(StanPaczki.Zweryfikowana);
        p.Zrealizuj(Dzis, Dzis).Error.ShouldBe(BledyPaczki.BezPliku);
        p.Wygeneruj("x.pli", Skrot, Osoba, Dzis, Teraz).IsSuccess.ShouldBeTrue();
        p.Zmien(Dane, [Pozycja()], Dzis).Error.ShouldBe(BledyPaczki.Niezmienna);
        p.Wygeneruj("y.pli", Skrot, Osoba, Dzis, Teraz).Error.ShouldBe(BledyPaczki.Niezmienna);
        p.Zrealizuj(Dzis.AddDays(1), Dzis).Error.Code.ShouldBe("przelewy.data_zaplaty");
        p.Zrealizuj(Dzis, Dzis).IsSuccess.ShouldBeTrue();
        p.Anuluj("pomyłka", Teraz).Error.Code.ShouldBe("przelewy.anulowanie_niedozwolone");
        p.DomainEvents.Select(e => e.GetType()).ShouldBe([typeof(PaczkaZweryfikowana), typeof(PaczkaWygenerowana), typeof(PaczkaZrealizowana)]);
    }

    [Fact]
    public void Zmiana_daty_lub_pozycji_uniewaznia_sprawdzenie_i_akceptacje()
    {
        var pozycja = Pozycja();
        var p = Paczka(pozycja);
        Sprawdz(p, PoziomSprawdzenia.Blad);
        p.AkceptujRyzyko(pozycja.Id, "rozmowa z dostawcą", Osoba, true, Teraz).IsSuccess.ShouldBeTrue();
        p.Stan.ShouldBe(StanPaczki.Zweryfikowana);

        p.Zmien(Dane with { DataRealizacji = Dzis.AddDays(1) }, [Pozycja()], Dzis).IsSuccess.ShouldBeTrue();

        (p.Stan, p.DzienWeryfikacji).ShouldBe((StanPaczki.Robocza, null));
        p.Pozycje.ShouldAllBe(x => x.Wyniki.Count == 0 && x.Akceptacja == null);
    }

    [Fact]
    public void Sprawdzenie_wazne_tylko_w_swoim_dniu()
    {
        var p = Paczka();
        p.Zmien(Dane with { DataRealizacji = Dzis.AddDays(5) }, [Pozycja()], Dzis).IsSuccess.ShouldBeTrue();
        Sprawdz(p, PoziomSprawdzenia.Ok);
        p.MoznaWygenerowac(Dzis.AddDays(1)).Error.ShouldBe(BledyPaczki.Nieaktualna);
        Sprawdz(p, PoziomSprawdzenia.Ok, dzien: Dzis.AddDays(6));
        p.MoznaWygenerowac(Dzis.AddDays(6)).Error.ShouldBe(BledyPaczki.MinionyDzien);
    }

    [Fact]
    public void Blad_czeka_na_akceptacje_a_blokady_nie_da_sie_zaakceptowac()
    {
        var pozycja = Pozycja();
        var p = Paczka(pozycja);
        Sprawdz(p, PoziomSprawdzenia.Blokada, obowiazkowa: false);
        p.Stan.ShouldBe(StanPaczki.Robocza);
        p.AkceptujRyzyko(pozycja.Id, "bardzo chcę zapłacić", Osoba, true, Teraz).Error.ShouldBe(BledyPaczki.NicDoAkceptacji);

        Sprawdz(p, PoziomSprawdzenia.Blad, obowiazkowa: false);
        p.Stan.ShouldBe(StanPaczki.Zweryfikowana, "sprawdzenie nieobowiązkowe");
        Sprawdz(p, PoziomSprawdzenia.Blad);
        p.Stan.ShouldBe(StanPaczki.Robocza);
        p.AkceptujRyzyko(pozycja.Id, "krótko", Osoba, true, Teraz).Error.Code.ShouldBe("przelewy.uzasadnienie");
        p.AkceptujRyzyko(new(Guid.CreateVersion7()), "rozmowa z dostawcą", Osoba, true, Teraz).Error.ShouldBe(BledyPaczki.PozycjaNieIstnieje);
        p.AkceptujRyzyko(pozycja.Id, "rozmowa z dostawcą", Osoba, true, Teraz).IsSuccess.ShouldBeTrue();
        p.Stan.ShouldBe(StanPaczki.Zweryfikowana);

        // To samo ryzyko następnego dnia pozostaje zaakceptowane, nowe — nie.
        Sprawdz(p, PoziomSprawdzenia.Blad);
        (p.Stan, pozycja.Akceptacja is null).ShouldBe((StanPaczki.Zweryfikowana, false));
        Sprawdz(p, PoziomSprawdzenia.Blad, kod: "inny");
        (p.Stan, pozycja.Akceptacja is null).ShouldBe((StanPaczki.Robocza, true));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(1.005)]
    public void Kwota_musi_byc_dodatnia_i_w_groszach(double kwota) => PozycjaPaczki.Utworz(
        new(Guid.CreateVersion7()), Firma, new DanePozycjiPaczki("zus", new OdbiorcaPrzelewu("ZUS", null, null, null, null, null, "s", "m"), (decimal)kwota)).Error.Details!.ShouldContainKey("kwota");

    [Fact]
    public void Podzielona_platnosc_wymaga_VAT_numeru_i_NIP()
    {
        var odbiorca = new OdbiorcaPrzelewu("Dostawca", null, null, null, null, null, "s", "m");
        PozycjaPaczki.Utworz(new(Guid.CreateVersion7()), Firma, new DanePozycjiPaczki("rozrachunek", odbiorca, 100m, Mpp: true, KwotaVat: 101m)).Error.Details!.Keys
            .ShouldBe(["kwotaVat", "numerDokumentu", "mpp"], ignoreOrder: true);
    }

    [Fact]
    public void Dane_paczki_sa_sprawdzane_a_anulowana_jest_zamknieta()
    {
        var p = Paczka();
        p.Zmien(Dane with { Nazwa = new string('x', 101), DataRealizacji = Dzis.AddDays(-1) }, [], Dzis).Error.Details!.Keys.ShouldBe(["nazwa", "dataRealizacji", "pozycje"], ignoreOrder: true);
        p.Anuluj(" ", Teraz).Error.Code.ShouldBe("przelewy.powod");
        p.Anuluj("duplikat", Teraz).IsSuccess.ShouldBeTrue();
        p.Zweryfikuj(new Dictionary<PozycjaPaczkiId, IReadOnlyList<WynikSprawdzeniaPrzelewu>>(), true, Dzis).Error.ShouldBe(BledyPaczki.Niezmienna);
    }

    [Fact]
    public void Ustawienia_pilnuja_zakresow()
    {
        var u = UstawieniaPrzelewow.Utworz(new(Guid.CreateVersion7()), Firma);
        u.Zmien(new DaneUstawienPrzelewow { DniNowegoRachunku = 0, Poziomy = new Dictionary<string, string> { ["wykaz_spoza"] = "Ok" } }, null, null).Error.Details!.Keys
            .ShouldBe(["dniNowegoRachunku", "poziomy.wykaz_spoza"], ignoreOrder: true);
        u.Zmien(new DaneUstawienPrzelewow { Poziomy = new Dictionary<string, string> { ["wykaz_spoza"] = "Ostrzezenie" } }, null, null).IsSuccess.ShouldBeTrue();
    }
}
