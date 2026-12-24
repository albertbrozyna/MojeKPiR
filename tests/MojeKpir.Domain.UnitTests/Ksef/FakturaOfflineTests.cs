using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Ksef;

/// <summary>Etap 06c-2 (ADR-099): terminy dosłania, stany faktury offline, komunikaty i certyfikat.</summary>
public sealed class FakturaOfflineTests
{
    private const string Nip = "5265877635";
    private const string Numer = "5265877635-20250826-0100001AF629-AF";
    private const string Adres = "https://qr/certificate";
    private static readonly DateTimeOffset Teraz = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Dzis = new(2026, 12, 23);
    private static readonly TenantId Tenant = new(new Guid("00000000-0000-0000-0000-000000000001"));
    private static readonly DniDoslania Dni = new(1, 1, 7);
    private static readonly HashSet<DateOnly> Swieta = [new(2025, 8, 15), new(2026, 12, 24), new(2026, 12, 25), new(2026, 12, 26), new(2027, 1, 1), new(2027, 1, 6)];
    private static int _id;

    private static bool CzyWolny(DateOnly d) => d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday || Swieta.Contains(d);

    private static Guid Id() => new(++_id, 0, 0, new byte[8]);

    private static DateOnly D(string data) => DateOnly.ParseExact(data, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static KomunikatKsef Komunikat(RodzajKomunikatuKsef rodzaj, string od, string? doDnia = null) =>
        KomunikatKsef.Wprowadz(new KomunikatKsefId(Id()), Tenant, rodzaj, D(od), doDnia is null ? null : D(doDnia), "BIP", D("2027-12-31"), null, Teraz).Value;

    private static WynikTerminuDoslania Termin(TrybOfflineKsef tryb, string data, KomunikatKsef? podstawa, params KomunikatKsef[] komunikaty) =>
        TerminDoslania.Policz(tryb, D(data), podstawa, podstawa is null ? komunikaty : [podstawa, .. komunikaty], Dni, CzyWolny);

    private static WysylkaKsef Wysylka(bool offline = true, string skrot = "skrot", string? korygowana = null) => WysylkaKsef.Zlec(
        new WysylkaKsefId(Id()), Tenant,
        new ZlecenieKsef(new Guid("00000000-0000-0000-0000-000000000004"), "FV/1", Dzis, Nip, SrodowiskoKsef.Test, new FormularzKsef("FA (3)", "1-0E", "FA"), skrot, 10, null, offline, korygowana), Teraz);

    private static FakturaOffline Faktura(WysylkaKsef w) =>
        FakturaOffline.Wystaw(new FakturaOfflineId(Id()), w, new WystawienieOffline(TrybOfflineKsef.Offline24, null, "brak internetu", Adres, null), Teraz);

    private static WysylkaKsef Przeslana(WysylkaKsef w)
    {
        w.RozpocznijPrzesylanie(SesjaKsef.Otworz(new SesjaKsefId(Id()), Tenant, SrodowiskoKsef.Test, "SESJA", Teraz.AddHours(12), Teraz), Teraz);
        w.PotwierdzOdbior("FAKTURA", Teraz, Teraz);
        return w;
    }

    private static WysylkaKsef Odrzucona(int kod)
    {
        var w = Przeslana(Wysylka());
        w.Odrzuc(kod, "błąd", Teraz);
        return w;
    }

    [Theory]
    [InlineData("2026-12-22", "2026-12-23")]
    [InlineData("2026-12-23", "2026-12-28")]
    [InlineData("2026-12-31", "2027-01-04")]
    [InlineData("2027-01-05", "2027-01-07")]
    [InlineData("2026-12-26", "2026-12-28")]
    public void Offline24_nastepny_dzien_roboczy(string data, string termin) =>
        Termin(TrybOfflineKsef.Offline24, data, null).ShouldBe(new WynikTerminuDoslania(D(termin), false));

    [Fact]
    public void Niedostepnosc_liczy_sie_od_jej_konca()
    {
        Termin(TrybOfflineKsef.Niedostepnosc, "2026-12-21", Komunikat(RodzajKomunikatuKsef.Niedostepnosc, "2026-12-21")).Termin.ShouldBeNull();
        Termin(TrybOfflineKsef.Niedostepnosc, "2026-12-21", Komunikat(RodzajKomunikatuKsef.Niedostepnosc, "2026-12-21", "2026-12-23")).Termin.ShouldBe(D("2026-12-28"));
    }

    /// <summary>Przykład z <c>tryby-offline.md</c>: koniec awarii w sobotę 12.07.2025, termin 22.07.2025.</summary>
    [Fact]
    public void Awaria_siedem_dni_roboczych_i_nastepna_awaria_liczy_od_nowa()
    {
        var awaria = Komunikat(RodzajKomunikatuKsef.Awaria, "2025-07-10", "2025-07-12");
        Termin(TrybOfflineKsef.Awaria, "2025-07-10", awaria).Termin.ShouldBe(D("2025-07-22"));
        Termin(TrybOfflineKsef.Awaria, "2025-07-10", awaria, Komunikat(RodzajKomunikatuKsef.Awaria, "2025-07-21")).Termin.ShouldBeNull();
        Termin(TrybOfflineKsef.Awaria, "2025-07-10", awaria, Komunikat(RodzajKomunikatuKsef.Awaria, "2025-07-22", "2025-07-23")).Termin.ShouldBe(D("2025-08-01"));
        Termin(TrybOfflineKsef.Awaria, "2025-07-10", awaria, Komunikat(RodzajKomunikatuKsef.Awaria, "2025-07-23", "2025-07-24")).Termin.ShouldBe(D("2025-07-22"));
        // Łańcuch: druga awaria mieści się w terminie dopiero po przesunięciu przez pierwszą.
        Termin(
            TrybOfflineKsef.Awaria, "2025-07-10", awaria, Komunikat(RodzajKomunikatuKsef.Awaria, "2025-07-30", "2025-08-08"), Komunikat(RodzajKomunikatuKsef.Awaria, "2025-07-22", "2025-07-23"))
            .Termin.ShouldBe(D("2025-08-20"));
    }

    [Fact]
    public void Awaria_wydluza_tez_offline24_a_krotka_w_dniu_wystawienia_i_uniewazniona_nie()
    {
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, Komunikat(RodzajKomunikatuKsef.Awaria, "2026-12-22")).Termin.ShouldBeNull();
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, Komunikat(RodzajKomunikatuKsef.Awaria, "2026-12-22", "2026-12-22")).Termin.ShouldBe(D("2027-01-05"));
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, Komunikat(RodzajKomunikatuKsef.Awaria, "2026-12-21", "2026-12-21")).Termin.ShouldBe(D("2026-12-22"));
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, Komunikat(RodzajKomunikatuKsef.Niedostepnosc, "2026-12-22", "2026-12-23")).Termin.ShouldBe(D("2026-12-22"));
        var cofnieta = Komunikat(RodzajKomunikatuKsef.Awaria, "2026-12-22");
        cofnieta.Uniewaznij().IsSuccess.ShouldBeTrue();
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, cofnieta).Termin.ShouldBe(D("2026-12-22"));
    }

    [Fact]
    public void Awaria_calkowita_w_terminie_zwalnia_z_doslania()
    {
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, Komunikat(RodzajKomunikatuKsef.AwariaCalkowita, "2026-12-22")).ShouldBe(new WynikTerminuDoslania(null, true));
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, Komunikat(RodzajKomunikatuKsef.AwariaCalkowita, "2026-12-23")).Zwolniona.ShouldBeFalse();
        Termin(TrybOfflineKsef.Offline24, "2026-12-21", null, Komunikat(RodzajKomunikatuKsef.AwariaCalkowita, "2026-12-20", "2026-12-20")).Zwolniona.ShouldBeFalse();
    }

    [Fact]
    public void Stany_od_wystawienia_do_przyjecia()
    {
        var w = Wysylka();
        var f = Faktura(w);
        var termin = new WynikTerminuDoslania(D("2026-12-28"), false);
        f.Odswiez(w, termin, null, Dzis);
        (f.Status, f.Termin, f.PoTerminie).ShouldBe((StatusFakturyOffline.Wystawiona, D("2026-12-28"), false));
        Przeslana(w);
        f.Odswiez(w, termin, Dzis, Dzis);
        f.Status.ShouldBe(StatusFakturyOffline.Oczekuje);
        w.Przyjmij(Numer, Teraz, true, Teraz).IsSuccess.ShouldBeTrue();

        // Dzień sprawdzenia nie ma znaczenia — liczy się dzień przesłania.
        f.Odswiez(w, termin, Dzis, D("2027-01-10"));
        (f.Status, f.PoTerminie).ShouldBe((StatusFakturyOffline.Przyjeta, false));
        f.DomainEvents.OfType<FakturaOfflinePrzeterminowana>().ShouldBeEmpty();
    }

    [Fact]
    public void Przeterminowana_zglasza_zdarzenie_raz_i_zostaje_oznaczona_po_przeslaniu()
    {
        var w = Wysylka();
        var f = Faktura(w);
        var termin = new WynikTerminuDoslania(D("2026-12-28"), false);
        f.Odswiez(w, termin, null, D("2026-12-28"));
        f.Status.ShouldBe(StatusFakturyOffline.Wystawiona);
        f.Odswiez(w, termin, null, D("2026-12-29"));
        f.Odswiez(w, termin, null, D("2026-12-30"));
        (f.Status, f.PoTerminie).ShouldBe((StatusFakturyOffline.Przeterminowana, true));
        f.DomainEvents.OfType<FakturaOfflinePrzeterminowana>().Count().ShouldBe(1);
        Przeslana(w);
        f.Odswiez(w, termin, D("2026-12-30"), D("2026-12-30"));
        (f.Status, f.PoTerminie).ShouldBe((StatusFakturyOffline.Oczekuje, true));
        f.DomainEvents.OfType<FakturaOfflinePrzeterminowana>().Count().ShouldBe(1);
    }

    [Fact]
    public void Zwolnienie_nie_dotyczy_przeslanej_a_cofniete_przywraca_termin()
    {
        var w = Wysylka();
        var f = Faktura(w);
        f.Odswiez(w, new WynikTerminuDoslania(null, true), null, Dzis);
        f.Status.ShouldBe(StatusFakturyOffline.Zwolniona);
        w.ZwolnijZDoslania();
        (w.Status, w.NastepnaProbaO).ShouldBe((StatusWysylkiKsef.Wstrzymana, null));
        w.Ponow(Teraz).IsSuccess.ShouldBeTrue();
        f.Odswiez(w, new WynikTerminuDoslania(D("2026-12-28"), false), null, Dzis);
        f.Status.ShouldBe(StatusFakturyOffline.Wystawiona);
        Przeslana(w);
        f.Odswiez(w, new WynikTerminuDoslania(null, true), Dzis, Dzis);
        f.Status.ShouldBe(StatusFakturyOffline.Oczekuje);
        Should.Throw<InvalidOperationException>(w.ZwolnijZDoslania);
    }

    [Theory]
    [InlineData(430, true, false)]
    [InlineData(440, true, false)]
    [InlineData(410, false, true)]
    [InlineData(415, false, true)]
    [InlineData(21166, false, false)]
    [InlineData(21167, false, false)]
    public void Po_odrzuceniu_korekta_albo_ten_sam_plik(int kod, bool korekta, bool ponownie)
    {
        var w = Odrzucona(kod);
        (FakturaOffline.DoKorektyTechnicznej(w), FakturaOffline.DoPonownegoDoslania(w)).ShouldBe((korekta, ponownie));
    }

    [Fact]
    public void Zastapic_mozna_tylko_odrzucona_wysylke()
    {
        var w = Odrzucona(430);
        var f = Faktura(w);
        var nowa = Wysylka(skrot: "nowy", korygowana: "skrot");
        f.ZastapWysylke(w, nowa, "https://qr/nowy");
        (f.WysylkaId, f.AdresCertyfikatu, f.SkrotPierwotny).ShouldBe((nowa.Id, "https://qr/nowy", "skrot"));
        f.DomainEvents.OfType<KorektaTechnicznaZlecona>().Count().ShouldBe(1);
        Should.Throw<InvalidOperationException>(() => f.ZastapWysylke(w, Wysylka(), Adres));
        Should.Throw<InvalidOperationException>(() => f.ZastapWysylke(nowa, Wysylka(), Adres));
    }

    [Fact]
    public void Offline_oznacza_sie_tylko_przed_przeslaniem()
    {
        var w = Wysylka(offline: false);
        Should.Throw<InvalidOperationException>(() => Faktura(w));
        w.OznaczOffline(Teraz);
        w.ZadeklarowanaOffline.ShouldBeTrue();
        var niepewna = Wysylka(offline: false);
        niepewna.RozpocznijPrzesylanie(SesjaKsef.Otworz(new SesjaKsefId(Id()), Tenant, SrodowiskoKsef.Test, "SESJA", Teraz.AddHours(12), Teraz), Teraz);
        niepewna.Nierozstrzygnieta(500, "x", Teraz, 1);
        niepewna.Status.ShouldBe(StatusWysylkiKsef.Wstrzymana);
        Should.Throw<InvalidOperationException>(() => niepewna.OznaczOffline(Teraz));
        Should.Throw<ArgumentException>(() => Wysylka(offline: false, korygowana: "x"));
    }

    [Fact]
    public void Komunikat_waliduje_daty_i_konczy_sie_raz_uniewazniony()
    {
        KomunikatKsef.Wprowadz(new KomunikatKsefId(Id()), Tenant, RodzajKomunikatuKsef.Awaria, Dzis.AddDays(1), null, "BIP", Dzis, null, Teraz).Error.Code.ShouldBe("ksef.komunikat_przyszly");
        KomunikatKsef.Wprowadz(new KomunikatKsefId(Id()), Tenant, RodzajKomunikatuKsef.Awaria, Dzis, null, " ", Dzis, null, Teraz).Error.Code.ShouldBe("ksef.komunikat_podstawa");
        KomunikatKsef.Wprowadz(new KomunikatKsefId(Id()), Tenant, RodzajKomunikatuKsef.Awaria, Dzis, Dzis.AddDays(-1), "BIP", Dzis, null, Teraz).Error.Code.ShouldBe("ksef.komunikat_koniec");
        var k = Komunikat(RodzajKomunikatuKsef.Awaria, "2026-12-20");
        k.Obejmuje(D("2027-05-01")).ShouldBeTrue();
        k.Zakoncz(D("2026-12-22"), Dzis).IsSuccess.ShouldBeTrue();
        (k.Obejmuje(D("2026-12-22")), k.Obejmuje(D("2026-12-23"))).ShouldBe((true, false));
        k.Uniewaznij().IsSuccess.ShouldBeTrue();
        k.Obejmuje(D("2026-12-22")).ShouldBeFalse();
        k.Uniewaznij().Error.Code.ShouldBe("ksef.komunikat_uniewazniony");
        k.Zakoncz(Dzis, Dzis).Error.Code.ShouldBe("ksef.komunikat_uniewazniony");
    }

    [Fact]
    public void Certyfikat_tylko_w_okresie_waznosci()
    {
        var c = CertyfikatOfflineKsef.Utworz(new CertyfikatOfflineKsefId(Id()), Tenant, SrodowiskoKsef.Test);
        c.Ustaw("01", "x", new OpisPoswiadczeniaKsef("o", null, Teraz.AddYears(-2), Teraz), Teraz).Error.Code.ShouldBe("ksef.certyfikat_wygasl");
        c.Ustaw("01", "x", new OpisPoswiadczeniaKsef("o", null, Teraz.AddDays(1), Teraz.AddYears(1)), Teraz).Error.Code.ShouldBe("ksef.certyfikat_jeszcze_niewazny");
        c.Ustaw("01", "x", new OpisPoswiadczeniaKsef("o", null, Teraz.AddDays(-1), Teraz.AddYears(1)), Teraz).IsSuccess.ShouldBeTrue();
        c.Wazny(Teraz.AddYears(2)).IsFailure.ShouldBeTrue();
    }
}
