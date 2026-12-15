using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Kpir;

public sealed class WpisKpirTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());

    /// <summary>Wzór 2026 zgodny z danymi <c>kpir.wzor</c> (Dz.U. 2025 poz. 1299) — kody pól jak w pliku reguł.</summary>
    internal static WzorKpir Wzor2026 { get; } = new("2026", "JPK_PKPIR (3)",
    [
        new(1, "lp", RodzajPolaKpir.LiczbaPorzadkowa, GrupaPolaKpir.Ewidencyjna),
        new(2, "data_zdarzenia", RodzajPolaKpir.Data, GrupaPolaKpir.Ewidencyjna),
        new(3, "numer_ksef", RodzajPolaKpir.NumerKsef, GrupaPolaKpir.Dowod, PustyDlaZapisowZbiorczych: true),
        new(4, "numer_dowodu", RodzajPolaKpir.Tekst, GrupaPolaKpir.Dowod, PustyDlaZapisowZbiorczych: true),
        new(5, "identyfikator_podatkowy", RodzajPolaKpir.IdentyfikatorPodatkowy, GrupaPolaKpir.Kontrahent, PustyDlaZapisowZbiorczych: true),
        new(6, "kontrahent_nazwa", RodzajPolaKpir.Tekst, GrupaPolaKpir.Kontrahent, PustyDlaZapisowZbiorczych: true, PustyGdyIdentyfikator: true),
        new(7, "kontrahent_adres", RodzajPolaKpir.Tekst, GrupaPolaKpir.Kontrahent, PustyDlaZapisowZbiorczych: true, PustyGdyIdentyfikator: true),
        new(8, "opis_zdarzenia", RodzajPolaKpir.Tekst, GrupaPolaKpir.Opis),
        new(9, "przychod_sprzedaz", RodzajPolaKpir.Kwota, GrupaPolaKpir.Przychod, SumowaniePolaKpir.Miesieczne),
        new(10, "przychod_pozostaly", RodzajPolaKpir.Kwota, GrupaPolaKpir.Przychod, SumowaniePolaKpir.Miesieczne),
        new(11, "przychod_razem", RodzajPolaKpir.Kwota, GrupaPolaKpir.Przychod, SumowaniePolaKpir.Miesieczne, ["przychod_sprzedaz", "przychod_pozostaly"]),
        new(12, "zakup_towarow", RodzajPolaKpir.Kwota, GrupaPolaKpir.ZakupTowarow, SumowaniePolaKpir.Miesieczne),
        new(13, "koszty_uboczne", RodzajPolaKpir.Kwota, GrupaPolaKpir.ZakupTowarow, SumowaniePolaKpir.Miesieczne),
        new(14, "wynagrodzenia", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumowaniePolaKpir.Miesieczne),
        new(15, "pozostale_wydatki", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumowaniePolaKpir.Miesieczne),
        new(16, "wydatki_razem", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumowaniePolaKpir.Miesieczne, ["wynagrodzenia", "pozostale_wydatki"]),
        new(17, "kolumna_wolna", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wolna),
        new(18, "koszty_br_opis", RodzajPolaKpir.Tekst, GrupaPolaKpir.BadaniaIRozwoj),
        new(18, "koszty_br_wartosc", RodzajPolaKpir.Kwota, GrupaPolaKpir.BadaniaIRozwoj, SumowaniePolaKpir.Roczne),
        new(19, "uwagi", RodzajPolaKpir.Tekst, GrupaPolaKpir.Uwagi),
    ]);

    private static readonly PodstawaDowoduWewnetrznego Podroz = new(
        "podroz_sluzbowa", "§ 8 ust. 2 pkt 4", ["imie_i_nazwisko", "cel_podrozy"]);

    internal static DaneWpisuKpir Sprzedaz(DateOnly? data = null, decimal kwota = 1230m) => new(
        data ?? new DateOnly(2026, 3, 5), false,
        new Dictionary<string, string?> { ["numer_dowodu"] = "FV 1/03/2026", ["identyfikator_podatkowy"] = "526-104-08-28", ["opis_zdarzenia"] = "Sprzedaż usług" },
        null, new Dictionary<string, decimal> { ["przychod_sprzedaz"] = kwota });

    private static WpisKpir Utworz(DaneWpisuKpir dane, PodstawaDowoduWewnetrznego? podstawa = null)
    {
        var wynik = WpisKpir.Utworz(new WpisKpirId(Guid.CreateVersion7()), Tenant, Wzor2026, dane, podstawa, Teraz);
        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? string.Join("; ", wynik.Error.Details?.Select(d => $"{d.Key}: {string.Join(",", d.Value)}") ?? []) : null);
        return wynik.Value;
    }

    private static string[] BledneKlucze(DaneWpisuKpir dane, PodstawaDowoduWewnetrznego? podstawa = null)
    {
        var wynik = WpisKpir.Utworz(new WpisKpirId(Guid.CreateVersion7()), Tenant, Wzor2026, dane, podstawa, Teraz);
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe("kpir.wpis_niepoprawny");
        return [.. wynik.Error.Details!.Keys];
    }

    [Fact]
    public void Zapis_roboczy_normalizuje_NIP_liczy_sumy_i_pomija_zera()
    {
        var wpis = Utworz(Sprzedaz() with
        {
            Kwoty = new Dictionary<string, decimal> { ["przychod_sprzedaz"] = 1000m, ["przychod_pozostaly"] = 23.45m, ["zakup_towarow"] = 0m },
        });

        wpis.Status.ShouldBe(StatusWpisuKpir.Roboczy);
        wpis.Lp.ShouldBeNull();
        wpis.WersjaWzoru.ShouldBe("2026");
        (wpis.Rok, wpis.Miesiac).ShouldBe((2026, 3));
        wpis.Teksty["identyfikator_podatkowy"].ShouldBe("5261040828");
        wpis.KodKrajuIdentyfikatora.ShouldBe("PL");
        wpis.Kwoty["przychod_razem"].ShouldBe(1023.45m);
        wpis.Kwoty.ShouldNotContainKey("zakup_towarow");
        wpis.Kwoty.ShouldNotContainKey("wydatki_razem");
        wpis.DomainEvents.ShouldContain(e => e is WpisKpirUtworzony);
    }

    [Fact]
    public void Kwoty_ujemne_sa_dozwolone_jako_zapis_zmniejszajacy()
    {
        var wpis = Utworz(Sprzedaz(kwota: -200m));

        wpis.Kwoty["przychod_razem"].ShouldBe(-200m);
    }

    public static TheoryData<string, Func<DaneWpisuKpir, DaneWpisuKpir>, string> Bledy => new()
    {
        { "pole spoza wzoru", d => d with { Teksty = new Dictionary<string, string?>(d.Teksty!) { ["nie_ma"] = "x" } }, "teksty.nie_ma" },
        { "kwota w polu tekstowym", d => d with { Kwoty = new Dictionary<string, decimal> { ["opis_zdarzenia"] = 1m } }, "kwoty.opis_zdarzenia" },
        { "kwota w polu wyliczanym", d => d with { Kwoty = new Dictionary<string, decimal> { ["przychod_razem"] = 1m } }, "kwoty.przychod_razem" },
        { "tekst w polu kwoty", d => d with { Teksty = new Dictionary<string, string?>(d.Teksty!) { ["przychod_sprzedaz"] = "1" } }, "teksty.przychod_sprzedaz" },
        { "Lp podana ręcznie", d => d with { Teksty = new Dictionary<string, string?>(d.Teksty!) { ["lp"] = "1" } }, "teksty.lp" },
        { "grosze", d => d with { Kwoty = new Dictionary<string, decimal> { ["przychod_sprzedaz"] = 1.005m } }, "kwoty.przychod_sprzedaz" },
        { "same zera", d => d with { Kwoty = new Dictionary<string, decimal> { ["przychod_sprzedaz"] = 0m } }, "kwoty" },
        { "brak opisu", d => d with { Teksty = new Dictionary<string, string?> { ["numer_dowodu"] = "FV 1" } }, "teksty.opis_zdarzenia" },
        { "brak dowodu", d => d with { Teksty = new Dictionary<string, string?> { ["opis_zdarzenia"] = "Sprzedaż" } }, "dowod" },
        { "zły NIP", d => d with { Teksty = new Dictionary<string, string?>(d.Teksty!) { ["identyfikator_podatkowy"] = "1234567890" } }, "teksty.identyfikator_podatkowy" },
        { "nazwa przy identyfikatorze", d => d with { Teksty = new Dictionary<string, string?>(d.Teksty!) { ["kontrahent_nazwa"] = "ABC" } }, "teksty.kontrahent_nazwa" },
        { "kod kraju bez identyfikatora", d => d with { Teksty = new Dictionary<string, string?> { ["numer_dowodu"] = "FV 1", ["opis_zdarzenia"] = "x" }, KodKrajuIdentyfikatora = "DE" }, "kodKrajuIdentyfikatora" },
        { "zły kod kraju", d => d with { KodKrajuIdentyfikatora = "DEU" }, "kodKrajuIdentyfikatora" },
        { "zbiorczy z dowodem", d => d with { Zbiorczy = true }, "teksty.numer_dowodu" },
        { "B+R bez opisu", d => d with { Kwoty = new Dictionary<string, decimal> { ["koszty_br_wartosc"] = 10m } }, "koszty_br_opis" },
        { "dane dowodu bez podstawy", d => d with { DaneDowoduWewnetrznego = new Dictionary<string, string?> { ["cel_podrozy"] = "x" } }, "daneDowoduWewnetrznego" },
        { "nieznana podstawa", d => d with { PodstawaDowoduWewnetrznego = "inna" }, "podstawaDowoduWewnetrznego" },
    };

    [Theory]
    [MemberData(nameof(Bledy))]
    public void Zapis_niezgodny_ze_wzorem_lub_objasnieniami_jest_odrzucany(string przypadek, Func<DaneWpisuKpir, DaneWpisuKpir> zmiana, string klucz)
    {
        BledneKlucze(zmiana(Sprzedaz())).ShouldContain(klucz, przypadek);
    }

    [Fact]
    public void Identyfikator_zagraniczny_z_kodem_kraju_i_zapis_zbiorczy_bez_dowodu()
    {
        var zagraniczny = Utworz(Sprzedaz() with
        {
            Teksty = new Dictionary<string, string?> { ["numer_dowodu"] = "INV-7", ["identyfikator_podatkowy"] = "DE123456789", ["opis_zdarzenia"] = "Usługa" },
            KodKrajuIdentyfikatora = "de",
        });
        zagraniczny.KodKrajuIdentyfikatora.ShouldBe("DE");

        var zbiorczy = Utworz(new DaneWpisuKpir(
            new DateOnly(2026, 3, 31), true, new Dictionary<string, string?> { ["opis_zdarzenia"] = "Sprzedaż wg zestawienia za marzec" }, null,
            new Dictionary<string, decimal> { ["przychod_sprzedaz"] = 5000m }));
        zbiorczy.Zbiorczy.ShouldBeTrue();
    }

    [Fact]
    public void Dowod_wewnetrzny_wymaga_danych_z_podstawy()
    {
        var bazowe = Sprzedaz() with { PodstawaDowoduWewnetrznego = "podroz_sluzbowa" };
        BledneKlucze(bazowe with { DaneDowoduWewnetrznego = new Dictionary<string, string?> { ["imie_i_nazwisko"] = "Jan Kowalski" } }, Podroz)
            .ShouldContain("daneDowoduWewnetrznego.cel_podrozy");

        var wpis = Utworz(
            bazowe with { DaneDowoduWewnetrznego = new Dictionary<string, string?> { ["imie_i_nazwisko"] = "Jan Kowalski", ["cel_podrozy"] = "Szkolenie", ["pusta"] = " " } }, Podroz);
        wpis.PodstawaDowoduWewnetrznego.ShouldBe("podroz_sluzbowa");
        wpis.DaneDowoduWewnetrznego.Keys.ShouldBe(["imie_i_nazwisko", "cel_podrozy"], ignoreOrder: true);
    }

    [Fact]
    public void Ksiegowanie_nadaje_Lp_i_blokuje_zmiany_i_usuniecie()
    {
        var wpis = Utworz(Sprzedaz());
        wpis.Zmien(Wzor2026, Sprzedaz(kwota: 500m), null).IsSuccess.ShouldBeTrue();
        wpis.MoznaUsunac().IsSuccess.ShouldBeTrue();
        wpis.Zaksieguj(0, 0, Teraz).Error.Code.ShouldBe("kpir.lp");

        wpis.Zaksieguj(7, 3, Teraz).IsSuccess.ShouldBeTrue();

        (wpis.Status, wpis.Lp, wpis.LpMiesiac, wpis.ZaksiegowanoO).ShouldBe((StatusWpisuKpir.Zaksiegowany, 7, 3, Teraz));
        wpis.DomainEvents.OfType<WpisKpirZaksiegowany>().Single().ShouldBe(new WpisKpirZaksiegowany(Tenant.Value, wpis.Id.Value, 2026, 7));
        wpis.Zmien(Wzor2026, Sprzedaz(), null).Error.Code.ShouldBe("kpir.wpis_zaksiegowany");
        wpis.MoznaUsunac().Error.Code.ShouldBe("kpir.wpis_zaksiegowany");
        wpis.Zaksieguj(8, 4, Teraz).Error.Code.ShouldBe("kpir.wpis_zaksiegowany");
    }

    [Fact]
    public void Korekta_tresci_zmienia_tylko_tresc_zachowuje_migawke_i_podnosi_wersje()
    {
        var wpis = Utworz(Sprzedaz());
        var nowaTresc = new TrescWpisuKpir(
            new Dictionary<string, string?> { ["numer_dowodu"] = "FV 1/03/2026", ["kontrahent_nazwa"] = "ABC sp. z o.o.", ["kontrahent_adres"] = "Warszawa", ["opis_zdarzenia"] = "Sprzedaż usług IT" },
            null);
        wpis.KorygujTresc(Wzor2026, nowaTresc, null, "Literówka").Error.Code.ShouldBe("kpir.wpis_roboczy");
        wpis.Zaksieguj(1, 1, Teraz);

        wpis.KorygujTresc(Wzor2026, nowaTresc, null, null).Error.Code.ShouldBe("kpir.uzasadnienie");
        var migawka = wpis.KorygujTresc(Wzor2026, nowaTresc, null, "Błędny kontrahent na zapisie");

        migawka.IsSuccess.ShouldBeTrue();
        migawka.Value.Wersja.ShouldBe(1);
        migawka.Value.Teksty["identyfikator_podatkowy"].ShouldBe("5261040828");
        wpis.WersjaTresci.ShouldBe(2);
        wpis.KodKrajuIdentyfikatora.ShouldBeNull();
        wpis.Teksty["opis_zdarzenia"].ShouldBe("Sprzedaż usług IT");
        wpis.Kwoty["przychod_razem"].ShouldBe(1230m);
        wpis.KorygujTresc(Wzor2026, nowaTresc, null, "Bez zmian w treści").Error.Code.ShouldBe("kpir.korekta_bez_zmian");
        wpis.KorygujTresc(Wzor2026 with { Wersja = "inna" }, nowaTresc, null, "Inny wzór").Error.Code.ShouldBe("kpir.wzor_inny");
    }

    [Fact]
    public void Storno_odwraca_kwoty_i_jest_od_razu_zaksiegowane()
    {
        var wpis = Utworz(Sprzedaz() with
        {
            Kwoty = new Dictionary<string, decimal> { ["przychod_sprzedaz"] = 1000m, ["przychod_pozostaly"] = 30m },
        });
        WpisKpir.Storno(new WpisKpirId(Guid.CreateVersion7()), wpis, Wzor2026, new DateOnly(2026, 3, 20), "Błąd", 2, 2, Teraz)
            .Error.Code.ShouldBe("kpir.wpis_roboczy");
        wpis.Zaksieguj(1, 1, Teraz);

        WpisKpir.Storno(new WpisKpirId(Guid.CreateVersion7()), wpis, Wzor2026, new DateOnly(2026, 3, 1), "Błędny zapis", 2, 2, Teraz)
            .Error.Code.ShouldBe("kpir.storno_data");
        WpisKpir.Storno(new WpisKpirId(Guid.CreateVersion7()), wpis, Wzor2026, new DateOnly(2026, 3, 20), " ", 2, 2, Teraz)
            .Error.Code.ShouldBe("kpir.uzasadnienie");
        var storno = WpisKpir.Storno(new WpisKpirId(Guid.CreateVersion7()), wpis, Wzor2026, new DateOnly(2026, 4, 2), "Zapis zdublowany", 2, 1, Teraz);

        storno.IsSuccess.ShouldBeTrue();
        var s = storno.Value;
        (s.Rodzaj, s.Status, s.Lp, s.Miesiac, s.PowiazanyWpisId).ShouldBe((RodzajWpisuKpir.Storno, StatusWpisuKpir.Zaksiegowany, 2, 4, wpis.Id.Value));
        s.Kwoty.ShouldBe(new Dictionary<string, decimal> { ["przychod_sprzedaz"] = -1000m, ["przychod_pozostaly"] = -30m, ["przychod_razem"] = -1030m }, ignoreOrder: true);
        foreach (var (kod, kwota) in wpis.Kwoty)
        {
            (kwota + s.Kwoty[kod]).ShouldBe(0m);
        }

        s.Teksty["opis_zdarzenia"].ShouldBe("Storno zapisu Lp 1/2026: Sprzedaż usług");
        s.Teksty["numer_dowodu"].ShouldBe("FV 1/03/2026");
        s.Uzasadnienie.ShouldBe("Zapis zdublowany");
        WpisKpir.Storno(new WpisKpirId(Guid.CreateVersion7()), s, Wzor2026, new DateOnly(2026, 4, 3), "Storno storna", 3, 2, Teraz)
            .Error.Code.ShouldBe("kpir.storno_storna");
        s.KorygujTresc(Wzor2026, new TrescWpisuKpir(null, null), null, "Zmiana storna").Error.Code.ShouldBe("kpir.storno_niezmienne");
    }

    [Fact]
    public void Storno_wg_innego_wzoru_bez_pol_zrodla_jest_odrzucane()
    {
        var wpis = Utworz(Sprzedaz());
        wpis.Zaksieguj(1, 1, Teraz);
        var bezIdentyfikatora = Wzor2026 with { Wersja = "x", Pola = [.. Wzor2026.Pola.Where(p => p.Kod != "identyfikator_podatkowy")] };

        WpisKpir.Storno(new WpisKpirId(Guid.CreateVersion7()), wpis, bezIdentyfikatora, new DateOnly(2026, 4, 2), "Zmiana wzoru", 2, 1, Teraz)
            .Error.Code.ShouldBe("kpir.storno_wzor");
    }
}

public sealed class OkresKpirTests
{
    private static readonly DateTimeOffset Teraz = new(2026, 4, 10, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Przejscia_stanow_okresu()
    {
        OkresKpir.Utworz(new OkresKpirId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), 2026, 13, Teraz).Error.Code.ShouldBe("kpir.okres");
        var okres = OkresKpir.Utworz(new OkresKpirId(Guid.CreateVersion7()), new TenantId(Guid.CreateVersion7()), 2026, 3, Teraz).Value;
        (okres.Poczatek, okres.Koniec).ShouldBe((new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31)));

        okres.Zablokuj(Teraz).Error.Code.ShouldBe("kpir.okres_nie_zamkniety");
        okres.Odblokuj("Powód", Teraz).Error.Code.ShouldBe("kpir.okres_otwarty");
        okres.Zamknij(Teraz).IsSuccess.ShouldBeTrue();
        okres.Zamknij(Teraz).Error.Code.ShouldBe("kpir.okres_nie_otwarty");
        okres.Odblokuj("", Teraz).Error.Code.ShouldBe("kpir.uzasadnienie");
        okres.Zablokuj(Teraz).IsSuccess.ShouldBeTrue();
        okres.Status.ShouldBe(StatusOkresuKpir.Zablokowany);

        okres.Odblokuj("Korekta po kontroli", Teraz).IsSuccess.ShouldBeTrue();

        (okres.Status, okres.Uzasadnienie).ShouldBe((StatusOkresuKpir.Otwarty, "Korekta po kontroli"));
        okres.DomainEvents.OfType<OkresKpirOdblokowany>().Single().ZZablokowanego.ShouldBeTrue();
    }
}
