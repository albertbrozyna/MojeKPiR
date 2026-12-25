using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Cykliczne;

public class HarmonogramFakturTests
{
    private static readonly DateTimeOffset Teraz = new(2027, 1, 4, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzis = new(2027, 1, 4);
    private static readonly Guid Kto = Guid.CreateVersion7();

    private static bool Weekend(DateOnly d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    private static DateOnly D(int rok, int miesiac, int dzien) => new(rok, miesiac, dzien);

    private static RytmHarmonogramu Rytm(
        CzestotliwoscFaktur cz = CzestotliwoscFaktur.Miesiac, int co = 1, DateOnly? od = null, DateOnly? koniec = null, int? dzien = null, int? tydzien = null,
        PrzesuniecieNaDzienRoboczy p = PrzesuniecieNaDzienRoboczy.Brak, OkresFaktury okres = OkresFaktury.Biezacy) => new(cz, co, od ?? Dzis, koniec, dzien, tydzien, p, okres);

    private static PozycjaCykliczna Pozycja(decimal cena = 100m, params ZmianaCeny[] zmiany) => new("Abonament", "szt.", 1m, cena, "23", null, null, null, null, ZrodloCeny.Stala, zmiany);

    private static TrescFakturyCyklicznej Tresc(decimal cena = 100m) =>
        new("PLN", "pl", MetodaLiczeniaFaktury.OdNetto, DataSprzedazyCyklu.DzienWystawienia, 14, false, null, null, null, [Pozycja(cena)]);

    private static readonly Guid Kontrahent = Guid.CreateVersion7();

    private static DaneHarmonogramu Dane(RytmHarmonogramu? rytm = null, int? liczba = null, decimal cena = 100m, string nazwa = "Abonament") =>
        new(nazwa, Kontrahent, rytm ?? Rytm(), liczba, Tresc(cena));

    private static HarmonogramFaktur Nowy(DaneHarmonogramu? dane = null)
    {
        var h = HarmonogramFaktur.Utworz(new HarmonogramFakturId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), dane ?? Dane(), Dzis, Weekend, Kto, Teraz).Value;
        h.Uruchom(Dzis, Weekend, Teraz).IsSuccess.ShouldBeTrue();
        return h;
    }

    [Fact]
    public void Ostatni_dzien_miesiaca_nie_gubi_sie_po_lutym() =>
        Rytm(od: D(2027, 1, 31), dzien: 31).Terminy(D(2027, 1, 1), Weekend).Take(4).Select(t => t.Termin)
            .ShouldBe([D(2027, 1, 31), D(2027, 2, 28), D(2027, 3, 31), D(2027, 4, 30)]);

    [Fact]
    public void Dzien_wczesniejszy_niz_data_poczatku_zaczyna_od_nastepnego_miesiaca() =>
        Rytm(od: D(2027, 1, 15), dzien: 10).Terminy(D(2027, 1, 1), Weekend).First().Termin.ShouldBe(D(2027, 2, 10));

    [Fact]
    public void Kwartal_rok_i_co_kilka_okresow()
    {
        Rytm(CzestotliwoscFaktur.Kwartal, od: D(2027, 1, 5)).Terminy(D(2027, 1, 1), Weekend).Take(3).Select(t => t.Termin).ShouldBe([D(2027, 1, 5), D(2027, 4, 5), D(2027, 7, 5)]);
        Rytm(CzestotliwoscFaktur.Rok, od: D(2028, 2, 29)).Terminy(D(2027, 1, 1), Weekend).Take(2).Select(t => t.Termin).ShouldBe([D(2028, 2, 29), D(2029, 2, 28)]);
        Rytm(co: 2, od: D(2027, 1, 5)).Terminy(D(2027, 2, 1), Weekend).First().Termin.ShouldBe(D(2027, 3, 5));
        Rytm(CzestotliwoscFaktur.Tydzien, co: 2, od: Dzis, tydzien: 5).Terminy(Dzis, Weekend).Take(2).Select(t => t.Termin).ShouldBe([D(2027, 1, 8), D(2027, 1, 22)]);
    }

    [Theory]
    [InlineData(PrzesuniecieNaDzienRoboczy.Nastepny, 2)]
    [InlineData(PrzesuniecieNaDzienRoboczy.Poprzedni, -1)]
    [InlineData(PrzesuniecieNaDzienRoboczy.Brak, 0)]
    public void Przesuniecie_zmienia_dzien_wystawienia_a_nie_termin(PrzesuniecieNaDzienRoboczy p, int dni)
    {
        var t = Rytm(od: D(2027, 1, 9), p: p).Terminy(Dzis, Weekend).First();
        (t.Termin, t.DataWystawienia).ShouldBe((D(2027, 1, 9), D(2027, 1, 9).AddDays(dni)));
    }

    [Theory]
    [InlineData(CzestotliwoscFaktur.Miesiac, OkresFaktury.Biezacy, "2027-01-01", "2027-01-31")]
    [InlineData(CzestotliwoscFaktur.Miesiac, OkresFaktury.Poprzedni, "2026-12-01", "2026-12-31")]
    [InlineData(CzestotliwoscFaktur.Miesiac, OkresFaktury.Nastepny, "2027-02-01", "2027-02-28")]
    [InlineData(CzestotliwoscFaktur.Kwartal, OkresFaktury.Poprzedni, "2026-10-01", "2026-12-31")]
    [InlineData(CzestotliwoscFaktur.Rok, OkresFaktury.Biezacy, "2027-01-01", "2027-12-31")]
    [InlineData(CzestotliwoscFaktur.Tydzien, OkresFaktury.Biezacy, "2027-01-04", "2027-01-10")]
    public void Okres_faktury(CzestotliwoscFaktur cz, OkresFaktury okres, string od, string @do)
    {
        var t = Rytm(cz, okres: okres).Terminy(Dzis, Weekend).First();
        (t.OkresOd, t.OkresDo).ShouldBe((DateOnly.Parse(od, null), DateOnly.Parse(@do, null)));
    }

    [Fact]
    public void Cena_zmienia_sie_od_wskazanego_dnia()
    {
        var p = Pozycja(100m, new ZmianaCeny(D(2027, 6, 1), 130m), new ZmianaCeny(D(2027, 3, 1), 120m));
        (p.CenaNaDzien(D(2027, 2, 28)), p.CenaNaDzien(D(2027, 3, 1)), p.CenaNaDzien(D(2028, 1, 1))).ShouldBe((100m, 120m, 130m));
    }

    [Fact]
    public void Nowy_harmonogram_nic_nie_robi_do_uruchomienia_i_nie_zaczyna_wstecz()
    {
        HarmonogramFaktur.Utworz(new HarmonogramFakturId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), Dane(Rytm(od: Dzis.AddDays(-1))), Dzis, Weekend, Kto, Teraz)
            .Error.Details!.Keys.ShouldBe(["dataPoczatku"]);
        var h = HarmonogramFaktur.Utworz(new HarmonogramFakturId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), Dane(), Dzis, Weekend, Kto, Teraz).Value;
        (h.Status, h.NastepnyTermin, h.TrybObowiazujacy).ShouldBe((StatusHarmonogramu.Roboczy, Dzis, TrybHarmonogramu.Szkic));
        h.Uruchom(Dzis.AddDays(40), Weekend, Teraz);
        h.NastepnyTermin.ShouldBe(D(2027, 3, 4));
    }

    [Fact]
    public void Zle_dane_sa_wskazane_przy_polach()
    {
        var zla = Tresc() with { Waluta = "zl", Pozycje = [Pozycja() with { ZrodloCeny = ZrodloCeny.Katalog }, Pozycja(-1m)] };
        var e = HarmonogramFaktur.Utworz(
            new HarmonogramFakturId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), new DaneHarmonogramu(" ", Guid.Empty, Rytm(co: 0, koniec: D(2028, 1, 1), dzien: 32), 5, zla), Dzis, Weekend, Kto, Teraz).Error;
        e.Details!.Keys.ShouldBe(
            ["nazwa", "kontrahentId", "co", "dzienMiesiaca", "liczbaWystawien", "waluta", "pozycje[0].zrodloCeny", "pozycje[1].cenaJednostkowa"], ignoreOrder: true);
    }

    [Fact]
    public void Liczba_faktur_konczy_harmonogram_a_pominiete_sie_nie_licza()
    {
        var h = Nowy(Dane(liczba: 2));
        h.Pomin(D(2027, 2, 4), Weekend, Teraz).IsSuccess.ShouldBeTrue();
        h.Nadchodzace(Weekend).Select(t => t.Termin).ShouldBe([D(2027, 1, 4), D(2027, 3, 4)]);
        foreach (var faktura in new[] { true, false, true })
        {
            h.Status.ShouldBe(StatusHarmonogramu.Aktywny);
            h.Rozlicz(h.Nierozliczone(Weekend).First(), faktura, Weekend);
        }

        (h.Status, h.NastepnyTermin, h.Wystawiono).ShouldBe((StatusHarmonogramu.Zakonczony, null, 2));
        h.Pominiete.ShouldBeEmpty();
    }

    [Fact]
    public void Data_konca_konczy_harmonogram()
    {
        var h = Nowy(Dane(Rytm(koniec: D(2027, 2, 3))));
        h.Rozlicz(h.Nierozliczone(Weekend).First(), true, Weekend);
        h.Status.ShouldBe(StatusHarmonogramu.Zakonczony);
        h.Wznow(false, Dzis, Weekend, Teraz).Error.ShouldBe(BledyHarmonogramu.Zakonczony);
    }

    [Fact]
    public void Pominac_mozna_tylko_prawdziwy_termin_i_da_sie_to_cofnac()
    {
        var h = Nowy();
        h.Pomin(D(2027, 2, 5), Weekend, Teraz).Error.ShouldBe(BledyHarmonogramu.NieznanyTermin);
        h.Pomin(D(2027, 2, 4), Weekend, Teraz);
        h.CzyPominiety(D(2027, 2, 4)).ShouldBeTrue();
        h.PrzywrocTermin(D(2027, 2, 4), Teraz).IsSuccess.ShouldBeTrue();
        h.Pominiete.ShouldBeEmpty();
    }

    [Fact]
    public void Wznowienie_pomija_zalegle_albo_zostawia_je_do_szkicow()
    {
        var pozniej = D(2027, 3, 10);
        var h = Nowy();
        h.Wstrzymaj(Teraz);
        h.Wznow(false, pozniej, Weekend, Teraz).Value.Select(t => t.Termin).ShouldBe([D(2027, 1, 4), D(2027, 2, 4), D(2027, 3, 4)]);
        (h.Status, h.NastepnyTermin).ShouldBe((StatusHarmonogramu.Aktywny, D(2027, 4, 4)));

        h = Nowy();
        h.Wstrzymaj(Teraz);
        h.Wznow(true, pozniej, Weekend, Teraz).Value.ShouldBeEmpty();
        h.NastepnyTermin.ShouldBe(D(2027, 1, 4));
    }

    [Fact]
    public void Zmiana_kwoty_cofa_potwierdzenie_a_zmiana_nazwy_nie()
    {
        var h = Nowy();
        h.PotwierdzAutomat(TrybHarmonogramu.Szkic, Kto, "x", Teraz).IsFailure.ShouldBeTrue();
        h.PotwierdzAutomat(TrybHarmonogramu.Wystaw, Kto, "x", Teraz);
        h.Zmien(Dane(nazwa: "Inna"), Dzis, Weekend, Teraz);
        h.TrybObowiazujacy.ShouldBe(TrybHarmonogramu.Wystaw);
        h.Zmien(Dane(cena: 101m), Dzis, Weekend, Teraz);
        (h.TrybObowiazujacy, h.WymagaPotwierdzenia, h.Tryb).ShouldBe((TrybHarmonogramu.Szkic, true, TrybHarmonogramu.Wystaw));
        h.WylaczAutomat(Teraz).IsSuccess.ShouldBeTrue();
        h.WymagaPotwierdzenia.ShouldBeFalse();
    }

    [Fact]
    public void Zmiana_dnia_nie_fakturuje_drugi_raz_tego_samego_miesiaca()
    {
        var h = Nowy();
        h.Rozlicz(h.Nierozliczone(Weekend).First(), true, Weekend);
        h.Zmien(Dane(Rytm(dzien: 20)), D(2027, 1, 5), Weekend, Teraz).Value.ShouldBeEmpty();
        h.NastepnyTermin.ShouldBe(D(2027, 2, 20));
    }

    [Fact]
    public void Zmiana_rytmu_zwraca_porzucone_zalegle_terminy()
    {
        var h = Nowy();
        h.Zmien(Dane(Rytm(dzien: 20)), D(2027, 2, 10), Weekend, Teraz).Value.Select(t => t.Termin).ShouldBe([D(2027, 1, 4), D(2027, 2, 4)]);
        h.NastepnyTermin.ShouldBe(D(2027, 2, 20));
    }

    [Fact]
    public void Zmiana_rytmu_nie_wraca_do_terminu_ktory_jest_juz_w_historii()
    {
        var h = Nowy();
        h.Rozlicz(h.Nierozliczone(Weekend).First(), true, Weekend);
        h.Zmien(Dane(Rytm(CzestotliwoscFaktur.Tydzien)), Dzis, Weekend, Teraz);
        h.NastepnyTermin.ShouldBe(D(2027, 1, 11));
    }

    [Fact]
    public void Zakonczony_mozna_przedluzyc()
    {
        var h = Nowy(Dane(liczba: 1));
        h.Rozlicz(h.Nierozliczone(Weekend).First(), true, Weekend);
        h.Zmien(Dane(liczba: 3), D(2027, 1, 5), Weekend, Teraz);
        (h.Status, h.NastepnyTermin).ShouldBe((StatusHarmonogramu.Wstrzymany, D(2027, 2, 4)));
        h.Zmien(Dane(liczba: 0), Dzis, Weekend, Teraz).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Terminy_rozlicza_sie_po_kolei()
    {
        var h = Nowy();
        Should.Throw<InvalidOperationException>(() => h.Rozlicz(h.Nierozliczone(Weekend).ElementAt(1), true, Weekend));
    }
}
