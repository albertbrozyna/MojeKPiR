using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Kalendarz;

public sealed class KalendarzDomainTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static TerminWlasny Termin(
        DateOnly data, Powtarzanie? p = null, PrzesuniecieNaDzienRoboczy przesuniecie = PrzesuniecieNaDzienRoboczy.Brak, int[]? przypomnienia = null) =>
        TerminWlasny.Utworz(new TerminWlasnyId(Guid.CreateVersion7()), Tenant, "Termin", null, data, p ?? Powtarzanie.Brak, przesuniecie, przypomnienia ?? [], null, true, Teraz).Value;

    [Fact]
    public void Termin_jednorazowy_ma_jedno_wystapienie_w_przedziale()
    {
        var t = Termin(new DateOnly(2026, 3, 10));

        t.Wystapienia(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), _ => false).ShouldBe([new DateOnly(2026, 3, 10)]);
        t.Wystapienia(new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 30), _ => false).ShouldBeEmpty();
    }

    [Fact]
    public void Powtarzanie_miesieczne_nie_dryfuje_po_krotszych_miesiacach()
    {
        var p = new Powtarzanie(CzestotliwoscPowtarzania.Miesiecznie);

        p.Wystapienia(new DateOnly(2026, 1, 31), new DateOnly(2026, 1, 1), new DateOnly(2026, 4, 30)).ShouldBe(
            [new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31), new DateOnly(2026, 4, 30)]);
    }

    [Fact]
    public void Powtarzanie_dziala_dla_wszystkich_czestotliwosci_z_interwalem()
    {
        var start = new DateOnly(2026, 1, 5);
        var koniec = new DateOnly(2026, 12, 31);

        new Powtarzanie(CzestotliwoscPowtarzania.Dziennie, 10).Wystapienia(start, start, start.AddDays(25)).ShouldBe([start, start.AddDays(10), start.AddDays(20)]);
        new Powtarzanie(CzestotliwoscPowtarzania.Tygodniowo, 2).Wystapienia(start, start, start.AddDays(30)).ShouldBe([start, start.AddDays(14), start.AddDays(28)]);
        new Powtarzanie(CzestotliwoscPowtarzania.Rocznie).Wystapienia(new DateOnly(2024, 2, 29), new DateOnly(2024, 1, 1), new DateOnly(2028, 12, 31)).ShouldBe(
            [new DateOnly(2024, 2, 29), new DateOnly(2025, 2, 28), new DateOnly(2026, 2, 28), new DateOnly(2027, 2, 28), new DateOnly(2028, 2, 29)]);
        new Powtarzanie(CzestotliwoscPowtarzania.Miesiecznie, 3).Wystapienia(start, start, koniec).Count().ShouldBe(4);
    }

    [Fact]
    public void Powtarzanie_konczy_sie_data_albo_liczba_wystapien()
    {
        var start = new DateOnly(2026, 1, 1);

        new Powtarzanie(CzestotliwoscPowtarzania.Miesiecznie, 1, Liczba: 3).Wystapienia(start, start, start.AddYears(5)).Count().ShouldBe(3);
        new Powtarzanie(CzestotliwoscPowtarzania.Miesiecznie, 1, Do: new DateOnly(2026, 4, 1)).Wystapienia(start, start, start.AddYears(5)).Count().ShouldBe(4);
    }

    [Fact]
    public void Okno_pozno_w_serii_pomija_wczesniejsze_wystapienia_ale_zachowuje_liczbe()
    {
        var p = new Powtarzanie(CzestotliwoscPowtarzania.Tygodniowo, 1, Liczba: 10);
        var start = new DateOnly(2026, 1, 1);

        // Liczba obejmuje całą serię od początku: wystąpienia 0..9 (do 5 marca), więc okno od kwietnia jest puste.
        p.Wystapienia(start, new DateOnly(2026, 4, 1), new DateOnly(2026, 5, 1)).ShouldBeEmpty();
        p.Wystapienia(start, new DateOnly(2026, 2, 20), new DateOnly(2026, 5, 1)).ShouldBe([new DateOnly(2026, 2, 26), new DateOnly(2026, 3, 5)]);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(367, 1)]
    public void Niepoprawny_interwal_jest_odrzucony(int interwal, int liczba) =>
        new Powtarzanie(CzestotliwoscPowtarzania.Dziennie, interwal, Liczba: liczba).Waliduj(new DateOnly(2026, 1, 1)).IsFailure.ShouldBeTrue();

    [Fact]
    public void Koniec_przed_poczatkiem_jest_odrzucony() =>
        new Powtarzanie(CzestotliwoscPowtarzania.Dziennie, 1, Do: new DateOnly(2025, 1, 1)).Waliduj(new DateOnly(2026, 1, 1)).IsFailure.ShouldBeTrue();

    [Fact]
    public void Przesuniecie_na_nastepny_dzien_roboczy_omija_weekend_i_dni_wolne()
    {
        var sobota = new DateOnly(2026, 3, 7);
        var poniedzialek = new DateOnly(2026, 3, 9);

        DzienRoboczy.Przesun(sobota, PrzesuniecieNaDzienRoboczy.Nastepny, _ => false).ShouldBe(poniedzialek);
        DzienRoboczy.Przesun(sobota, PrzesuniecieNaDzienRoboczy.Poprzedni, _ => false).ShouldBe(new DateOnly(2026, 3, 6));
        DzienRoboczy.Przesun(sobota, PrzesuniecieNaDzienRoboczy.Brak, _ => false).ShouldBe(sobota);
        DzienRoboczy.Przesun(sobota, PrzesuniecieNaDzienRoboczy.Nastepny, d => d == poniedzialek).ShouldBe(new DateOnly(2026, 3, 10));
        DzienRoboczy.Przesun(poniedzialek, PrzesuniecieNaDzienRoboczy.Nastepny, _ => false).ShouldBe(poniedzialek);
    }

    [Fact]
    public void Przesuniecie_jest_ograniczone_gdy_wszystkie_dni_sa_wolne() =>
        DzienRoboczy.Przesun(new DateOnly(2026, 3, 7), PrzesuniecieNaDzienRoboczy.Nastepny, _ => true).ShouldBe(new DateOnly(2026, 4, 7));

    [Fact]
    public void Wystapienia_terminu_sa_przesuwane_i_filtrowane_po_przesunieciu()
    {
        // 31 stycznia 2026 to sobota → poniedziałek 2 lutego; okno obejmuje tylko luty.
        var t = Termin(new DateOnly(2026, 1, 31), przesuniecie: PrzesuniecieNaDzienRoboczy.Nastepny);

        t.Wystapienia(new DateOnly(2026, 2, 1), new DateOnly(2026, 2, 28), _ => false).ShouldBe([new DateOnly(2026, 2, 2)]);
        t.Wystapienia(new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31), _ => false).ShouldBeEmpty();
    }

    [Fact]
    public void Wylaczony_i_ukonczony_termin_nie_ma_wystapien()
    {
        var t = Termin(new DateOnly(2026, 3, 10));
        t.Ukoncz(Teraz).IsSuccess.ShouldBeTrue();
        t.Wystapienia(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), _ => false).ShouldBeEmpty();

        var wylaczony = TerminWlasny.Utworz(new TerminWlasnyId(Guid.CreateVersion7()), Tenant, "T", null, new DateOnly(2026, 3, 10), Powtarzanie.Brak, PrzesuniecieNaDzienRoboczy.Brak, [], null, false, Teraz).Value;
        wylaczony.Wystapienia(new DateOnly(2026, 3, 1), new DateOnly(2026, 3, 31), _ => false).ShouldBeEmpty();
    }

    [Fact]
    public void Termin_cykliczny_nie_moze_byc_ukonczony_a_zmiana_wznawia_jednorazowy()
    {
        Termin(new DateOnly(2026, 3, 10), new Powtarzanie(CzestotliwoscPowtarzania.Miesiecznie)).Ukoncz(Teraz).IsFailure.ShouldBeTrue();

        var t = Termin(new DateOnly(2026, 3, 10));
        t.Ukoncz(Teraz);
        t.Zmien("Termin", null, new DateOnly(2026, 3, 12), Powtarzanie.Brak, PrzesuniecieNaDzienRoboczy.Brak, [], null, true).IsSuccess.ShouldBeTrue();
        t.UkonczonoO.ShouldBeNull();
    }

    [Fact]
    public void Przypomnienia_sa_normalizowane_malejaco_i_ograniczone()
    {
        Termin(new DateOnly(2026, 3, 10), przypomnienia: [1, 7, 7, 30]).PrzypomnijDniWczesniej.ShouldBe([30, 7, 1]);

        foreach (var zle in new[] { new[] { -1 }, [366], [1, 2, 3, 4, 5, 6] })
        {
            TerminWlasny.Utworz(new TerminWlasnyId(Guid.CreateVersion7()), Tenant, "T", null, new DateOnly(2026, 3, 10), Powtarzanie.Brak, PrzesuniecieNaDzienRoboczy.Brak, zle, null, true, Teraz).IsFailure.ShouldBeTrue();
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Pusty_tytul_jest_odrzucony(string tytul) =>
        TerminWlasny.Utworz(new TerminWlasnyId(Guid.CreateVersion7()), Tenant, tytul, null, new DateOnly(2026, 3, 10), Powtarzanie.Brak, PrzesuniecieNaDzienRoboczy.Brak, [], null, true, Teraz).IsFailure.ShouldBeTrue();

    [Theory]
    [InlineData("/kalendarz", true)]
    [InlineData("/kalendarz?x=1", true)]
    [InlineData("//evil.example", false)]
    [InlineData("https://evil.example", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("/a\\b", false)]
    [InlineData("kalendarz", false)]
    public void Link_powiadomienia_to_tylko_sciezka_wzgledna(string link, bool oczekiwane) =>
        ReguliPowiadomien.PoprawnyLink(link).ShouldBe(oczekiwane);

    [Fact]
    public void Powiadomienie_waliduje_pola_i_oznacza_przeczytane_jednokrotnie()
    {
        var id = new PowiadomienieId(Guid.CreateVersion7());
        Powiadomienie.Utworz(id, Tenant, Guid.CreateVersion7(), "Zly Typ", "T", "t", PoziomPowiadomienia.Info, null, "k", Teraz).IsFailure.ShouldBeTrue();
        Powiadomienie.Utworz(id, Tenant, Guid.CreateVersion7(), "kalendarz.termin", "T", "t", PoziomPowiadomienia.Info, "https://x", "k", Teraz).IsFailure.ShouldBeTrue();
        Powiadomienie.Utworz(id, Tenant, Guid.CreateVersion7(), "kalendarz.termin", "T", "t", PoziomPowiadomienia.Info, null, "", Teraz).IsFailure.ShouldBeTrue();

        var p = Powiadomienie.Utworz(id, Tenant, Guid.CreateVersion7(), "kalendarz.termin", "T", "t", PoziomPowiadomienia.Pilne, "/kalendarz", "k", Teraz).Value;
        p.Przeczytane.ShouldBeFalse();
        p.OznaczPrzeczytane(Teraz);
        p.OznaczPrzeczytane(Teraz.AddHours(1));
        p.PrzeczytanoO.ShouldBe(Teraz);
        p.DomainEvents.Single().ShouldBeOfType<PowiadomienieUtworzone>();
    }

    [Fact]
    public void Preferencje_normalizuja_listy_i_odrzucaja_niepoprawne_kody()
    {
        var p = PreferencjePowiadomien.Utworz(new PreferencjePowiadomienId(Guid.CreateVersion7()), Tenant, Guid.CreateVersion7(), ["email", "in-app", "email"], TrybPowiadomienPocztowych.Zestawienie, ["b.typ", "a.typ"]).Value;

        p.Kanaly.ShouldBe(["email", "in-app"]);
        p.WyciszoneTypy.ShouldBe(["a.typ", "b.typ"]);
        p.Ustaw(["ZLY KANAL"], TrybPowiadomienPocztowych.Natychmiast, []).IsFailure.ShouldBeTrue();
        p.Ustaw([], (TrybPowiadomienPocztowych)99, []).IsFailure.ShouldBeTrue();
    }
}
