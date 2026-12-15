using MojeKpir.Domain.Kpir;

namespace MojeKpir.Domain.UnitTests.Kpir;

public sealed class WzorKpirTests
{
    private static List<PoleKpir> Minimalne() =>
    [
        new(1, "lp", RodzajPolaKpir.LiczbaPorzadkowa, GrupaPolaKpir.Ewidencyjna, PolaJpk: ["K_1"]),
        new(2, "data_zdarzenia", RodzajPolaKpir.Data, GrupaPolaKpir.Ewidencyjna, PolaJpk: ["K_2"]),
        new(3, "identyfikator", RodzajPolaKpir.IdentyfikatorPodatkowy, GrupaPolaKpir.Kontrahent, PolaJpk: ["K_4A", "K_4B"]),
        new(4, "nazwa", RodzajPolaKpir.Tekst, GrupaPolaKpir.Kontrahent, PustyGdyIdentyfikator: true),
        new(5, "sprzedaz", RodzajPolaKpir.Kwota, GrupaPolaKpir.Przychod, SumowaniePolaKpir.Miesieczne),
        new(6, "pozostale", RodzajPolaKpir.Kwota, GrupaPolaKpir.Przychod, SumowaniePolaKpir.Miesieczne),
        new(7, "razem", RodzajPolaKpir.Kwota, GrupaPolaKpir.Przychod, SumowaniePolaKpir.Miesieczne, ["sprzedaz", "pozostale"]),
        new(8, "br_opis", RodzajPolaKpir.Tekst, GrupaPolaKpir.BadaniaIRozwoj),
        new(8, "br_wartosc", RodzajPolaKpir.Kwota, GrupaPolaKpir.BadaniaIRozwoj, SumowaniePolaKpir.Roczne),
    ];

    private static WzorKpir Wzor(List<PoleKpir> pola, string? jpk = "JPK_TEST (1)") => new("test", jpk, pola);

    [Fact]
    public void Poprawny_wzor_przechodzi_walidacje_i_udostepnia_kolumny_oraz_pola()
    {
        var wzor = Wzor(Minimalne());

        wzor.Waliduj().IsSuccess.ShouldBeTrue();
        wzor.Kolumny.ShouldBe([1, 2, 3, 4, 5, 6, 7, 8]);
        wzor.Pole("razem")!.SumaZ.ShouldBe(["sprzedaz", "pozostale"]);
        wzor.Pole("brak").ShouldBeNull();
    }

    public static TheoryData<string, Func<List<PoleKpir>, List<PoleKpir>>> Bledy => new()
    {
        { "duplikat kodu", p => [.. p, p[4] with { Kolumna = 9 }] },
        { "zły kod", p => [.. p, new(9, "Zly-Kod", RodzajPolaKpir.Tekst, GrupaPolaKpir.Uwagi)] },
        { "luka w kolumnach", p => [.. p, new(10, "uwagi", RodzajPolaKpir.Tekst, GrupaPolaKpir.Uwagi)] },
        { "kolumna zero", p => [.. p, new(0, "uwagi", RodzajPolaKpir.Tekst, GrupaPolaKpir.Uwagi)] },
        { "dwie daty", p => [.. p, new(9, "data2", RodzajPolaKpir.Data, GrupaPolaKpir.Ewidencyjna)] },
        { "brak lp", p => [.. p.Where(x => x.Kod != "lp").Select(x => x with { Kolumna = x.Kolumna - 1 })] },
        { "suma tekstu", p => [.. p, new(9, "uwagi", RodzajPolaKpir.Tekst, GrupaPolaKpir.Uwagi, SumowaniePolaKpir.Miesieczne)] },
        { "suma z nieistniejacego", p => [.. p, new(9, "x", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumaZ: ["nie_ma"])] },
        { "suma z sumy", p => [.. p, new(9, "x", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumaZ: ["razem"])] },
        { "suma z tekstu", p => [.. p, new(9, "x", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumaZ: ["nazwa"])] },
        { "suma z siebie", p => [.. p, new(9, "x", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumaZ: ["x"])] },
        { "powtorzony skladnik", p => [.. p, new(9, "x", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, SumaZ: ["sprzedaz", "sprzedaz"])] },
        { "pusty gdy identyfikator bez identyfikatora", p => [.. p.Where(x => x.Kod != "identyfikator").Select(x => x.Kolumna > 3 ? x with { Kolumna = x.Kolumna - 1 } : x)] },
        { "zdublowane pole JPK", p => [.. p, new(9, "x", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, PolaJpk: ["K_1"])] },
        { "zła nazwa pola JPK", p => [.. p, new(9, "x", RodzajPolaKpir.Kwota, GrupaPolaKpir.Wydatki, PolaJpk: ["k 1"])] },
    };

    [Theory]
    [MemberData(nameof(Bledy))]
    public void Niespojny_wzor_jest_odrzucany(string przypadek, Func<List<PoleKpir>, List<PoleKpir>> zmiana)
    {
        var wynik = Wzor(zmiana(Minimalne())).Waliduj();

        wynik.IsFailure.ShouldBeTrue(przypadek);
        wynik.Error.Code.ShouldBe("kpir.wzor_niepoprawny");
    }

    [Fact]
    public void Mapowanie_JPK_wymaga_struktury_a_wzor_bez_struktury_moze_nie_miec_mapowania()
    {
        Wzor(Minimalne(), jpk: null).Waliduj().IsFailure.ShouldBeTrue();
        Wzor([.. Minimalne().Select(p => p with { PolaJpk = null })], jpk: null).Waliduj().IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Wzor_bez_wersji_lub_pol_jest_odrzucany()
    {
        new WzorKpir(" ", null, Minimalne()).Waliduj().IsFailure.ShouldBeTrue();
        new WzorKpir("x", null, []).Waliduj().IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Slowniki_wymagaja_unikalnych_kodow_podstawy_prawnej_i_poprawnych_terminow()
    {
        SlownikKpir.Waliduj<PrzyczynaSpisuZNatury>([new("a", "§ 1"), new("b", "§ 2")]).IsSuccess.ShouldBeTrue();
        SlownikKpir.Waliduj<PrzyczynaSpisuZNatury>([]).IsFailure.ShouldBeTrue();
        SlownikKpir.Waliduj<PrzyczynaSpisuZNatury>(null).IsFailure.ShouldBeTrue();
        SlownikKpir.Waliduj<PrzyczynaSpisuZNatury>([new("a", "§ 1"), new("a", "§ 2")]).IsFailure.ShouldBeTrue();
        SlownikKpir.Waliduj<PrzyczynaSpisuZNatury>([new("a", " ")]).IsFailure.ShouldBeTrue();
        SlownikKpir.Waliduj<TerminZapisuKpir>([new("t", RodzajTerminuZapisuKpir.DzienMiesiacaNastepnego, 20, "§ 11")]).IsSuccess.ShouldBeTrue();
        SlownikKpir.Waliduj<TerminZapisuKpir>([new("t", RodzajTerminuZapisuKpir.DzienMiesiacaNastepnego, null, "§ 11")]).IsFailure.ShouldBeTrue();
        SlownikKpir.Waliduj<TerminZapisuKpir>([new("t", RodzajTerminuZapisuKpir.DzienMiesiacaNastepnego, 31, "§ 11")]).IsFailure.ShouldBeTrue();
        SlownikKpir.Waliduj<TerminZapisuKpir>([new("t", RodzajTerminuZapisuKpir.PoZakonczeniuDnia, 1, "§ 11")]).IsFailure.ShouldBeTrue();
    }
}
