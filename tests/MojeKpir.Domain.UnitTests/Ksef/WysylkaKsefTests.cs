using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Ksef;

/// <summary>Etap 06b (ADR-094): stany wysyłki i sesji KSeF.</summary>
public sealed class WysylkaKsefTests
{
    private const string Nip = "5265877635";
    private const string Numer = "5265877635-20250826-0100001AF629-AF";
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(new Guid("00000000-0000-0000-0000-000000000001"));

    private static SesjaKsef Sesja(SrodowiskoKsef srodowisko = SrodowiskoKsef.Test) =>
        SesjaKsef.Otworz(new SesjaKsefId(new Guid("00000000-0000-0000-0000-000000000002")), Tenant, srodowisko, "SESJA", Teraz.AddHours(12), Teraz);

    private static WysylkaKsef Wysylka() => WysylkaKsef.Zlec(
        new WysylkaKsefId(new Guid("00000000-0000-0000-0000-000000000003")), Tenant,
        new ZlecenieKsef(new Guid("00000000-0000-0000-0000-000000000004"), "FV/1", new DateOnly(2026, 12, 20), Nip, SrodowiskoKsef.Test, new FormularzKsef("FA (3)", "1-0E", "FA"), "skrot", 10, null), Teraz);

    private static WysylkaKsef Przetwarzana()
    {
        var w = Wysylka();
        w.RozpocznijPrzesylanie(Sesja(), Teraz);
        w.PotwierdzOdbior("FAKTURA", Teraz, Teraz);
        return w;
    }

    [Fact]
    public void Przyjecie_zapisuje_numer_i_czeka_na_upo()
    {
        var w = Przetwarzana();
        w.Przyjmij(Numer, Teraz, true, Teraz).IsSuccess.ShouldBeTrue();
        (w.Status, w.NumerKsef, w.Offline, w.NastepnaProbaO).ShouldBe((StatusWysylkiKsef.Przyjeta, Numer, true, Teraz));
        w.UpoNiedostepne(Teraz.AddMinutes(1), 1);
        w.NastepnaProbaO.ShouldBeNull();
        w.Status.ShouldBe(StatusWysylkiKsef.Przyjeta);
        w.Ponow(Teraz).IsSuccess.ShouldBeTrue();
        w.ZapiszUpo();
        (w.MaUpo, w.NastepnaProbaO).ShouldBe((true, null));
        w.Ponow(Teraz).Error.Code.ShouldBe("ksef.ponowienie_niedozwolone");
        w.DomainEvents.Select(e => e.GetType().Name).ShouldBe(["WysylkaKsefZlecona", "FakturaWyslanaDoKsef", "FakturaPrzyjetaPrzezKsef", "UpoPobrane"]);
    }

    [Fact]
    public void Numer_bledny_albo_obcego_sprzedawcy_nie_konczy_wysylki()
    {
        var w = Przetwarzana();
        w.Przyjmij("zly", Teraz, false, Teraz).IsFailure.ShouldBeTrue();
        w.Status.ShouldBe(StatusWysylkiKsef.Przetwarzana);
        w.NumerKsef.ShouldBeNull();
    }

    [Fact]
    public void Wstrzymana_wraca_do_przerwanego_stanu_zeby_najpierw_sprawdzic_ksef()
    {
        var niepewna = Wysylka();
        niepewna.RozpocznijPrzesylanie(Sesja(), Teraz);
        niepewna.Nierozstrzygnieta(500, "x", Teraz, 1);
        niepewna.Status.ShouldBe(StatusWysylkiKsef.Wstrzymana);
        niepewna.Ponow(Teraz).IsSuccess.ShouldBeTrue();
        niepewna.Status.ShouldBe(StatusWysylkiKsef.Przesylana);

        var przetwarzana = Przetwarzana();
        przetwarzana.Nierozstrzygnieta(500, "x", Teraz, 1);
        przetwarzana.Ponow(Teraz);
        przetwarzana.Status.ShouldBe(StatusWysylkiKsef.Przetwarzana);

        var nieprzeslana = Wysylka();
        nieprzeslana.NieOdebrano(500, "x", Teraz, 1);
        nieprzeslana.Ponow(Teraz);
        (nieprzeslana.Status, nieprzeslana.Proby).ShouldBe((StatusWysylkiKsef.Oczekuje, 0));
    }

    [Fact]
    public void Limit_i_blad_polaczenia_nie_zuzywaja_prob()
    {
        var w = Wysylka();
        for (var i = 0; i < 5; i++)
        {
            w.NieOdebrano(429, "x", Teraz.AddMinutes(1), 1, zuzyjProbe: false);
        }

        (w.Status, w.Proby, w.NastepnaProbaO).ShouldBe((StatusWysylkiKsef.Oczekuje, 0, Teraz.AddMinutes(1)));
    }

    [Fact]
    public void Niedozwolone_przejscia_sa_bledem_programu()
    {
        var w = Wysylka();
        Should.Throw<InvalidOperationException>(() => w.RozpocznijPrzesylanie(Sesja(SrodowiskoKsef.Produkcja), Teraz));
        Should.Throw<InvalidOperationException>(() => w.PotwierdzOdbior("F", Teraz, Teraz));
        Should.Throw<InvalidOperationException>(w.ZapiszUpo);
        w.RozpocznijPrzesylanie(Sesja(), Teraz);
        Should.Throw<InvalidOperationException>(() => w.RozpocznijPrzesylanie(Sesja(), Teraz));
        w.Odrzuc(450, "x", Teraz);
        Should.Throw<InvalidOperationException>(() => w.NieOdebrano(500, "x", Teraz, 3));
    }

    [Theory]
    [InlineData(100, StatusSesjiKsef.Otwarta)]
    [InlineData(170, StatusSesjiKsef.Zamknieta)]
    [InlineData(200, StatusSesjiKsef.Przetworzona)]
    [InlineData(440, StatusSesjiKsef.Nieudana)]
    public void Stan_sesji_wg_kodu(int kod, StatusSesjiKsef oczekiwany)
    {
        var s = Sesja();
        s.ZapiszStatus(kod, "x", Teraz);
        (s.Status, s.ZamknietaO is null).ShouldBe((oczekiwany, oczekiwany == StatusSesjiKsef.Otwarta));
    }
}
