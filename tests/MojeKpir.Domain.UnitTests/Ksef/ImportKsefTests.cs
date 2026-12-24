using System.Text;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Domain.UnitTests.Ksef;

/// <summary>Etap 06c-1 (ADR-097): punkt pobierania, planowanie przebiegów i stany faktury zakupu z KSeF.</summary>
public sealed class ImportKsefTests
{
    private const string Nip = "5265877635";
    private const string Numer = "5265877635-20250826-0100001AF629-AF";
    private static readonly DateTimeOffset Teraz = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly TenantId Tenant = new(new Guid("00000000-0000-0000-0000-000000000001"));
    private static readonly Guid Osoba = new("00000000-0000-0000-0000-000000000009");
    private static readonly byte[] Tresc = Encoding.UTF8.GetBytes("<Faktura/>");

    private static ImportKsef Import(bool auto = false)
    {
        var i = ImportKsef.Utworz(new ImportKsefId(new Guid("00000000-0000-0000-0000-000000000002")), Tenant, SrodowiskoKsef.Test, Nip, new DateOnly(2026, 12, 1));
        i.Ustaw(auto, new DateOnly(2026, 12, 1), 60, null, Teraz).IsSuccess.ShouldBeTrue();
        return i;
    }

    private static FakturaZakupuKsef Faktura(string numer = Numer, string nip = Nip, string rodzaj = "Vat", string? skrot = null) => FakturaZakupuKsef.Wykryj(
        new FakturaZakupuKsefId(new Guid("00000000-0000-0000-0000-000000000003")), Tenant, SrodowiskoKsef.Test,
        new MetadaneFakturyKsef(numer, "FV/1", new DateOnly(2026, 12, 20), Teraz, Teraz, nip, "Dostawca", 100m, 23m, 123m, "PLN", rodzaj, "FA (3)", skrot ?? PlikKsef.SkrotPliku(Tresc), false, false), Teraz);

    [Fact]
    public void Domyslnie_nic_nie_jest_zaplanowane_a_poczatek_obejmuje_caly_dzien_w_polsce()
    {
        var i = Import();
        (i.Automatyczny, i.NastepnyO, i.CzasNaPrzebieg(Teraz)).ShouldBe((false, null, false));
        i.Punkt.ShouldBe(new DateTimeOffset(2026, 11, 30, 22, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void Punkt_nie_cofa_sie_i_jest_obcinany_do_mikrosekund()
    {
        var i = Import(auto: true);
        i.Rozpocznij(Teraz);
        var ostatnia = Teraz.AddTicks(19);
        i.ZapiszStrone(1, ostatnia, Teraz.AddHours(1), Teraz);
        i.Punkt.ShouldBe(Teraz.AddTicks(10));
        i.ZapiszStrone(0, Teraz.AddDays(-1), null, Teraz);
        i.ZamknijOkno(null);
        i.Punkt.ShouldBe(Teraz.AddTicks(10));
        i.Hwm.ShouldBe(Teraz.AddHours(1));
        i.ZamknijOkno(Teraz.AddHours(1));
        i.Punkt.ShouldBe(Teraz.AddHours(1));
    }

    [Fact]
    public void Zmiana_dnia_poczatkowego_i_nip()
    {
        var i = Import();
        i.ZamknijOkno(Teraz);
        i.Ustaw(false, new DateOnly(2026, 12, 10), 60, null, Teraz);
        i.Punkt.ShouldBe(Teraz);
        i.Ustaw(false, new DateOnly(2026, 11, 1), 60, null, Teraz);
        i.Punkt.ShouldBe(new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero));
        i.ZamknijOkno(Teraz);
        i.DopasujNip(Nip);
        i.Punkt.ShouldBe(Teraz);
        i.DopasujNip("1234563218");
        i.Punkt.ShouldBe(new DateTimeOffset(2026, 10, 31, 22, 0, 0, TimeSpan.Zero));
    }

    [Theory]
    [InlineData(14)]
    [InlineData(1441)]
    public void Interwal_ma_granice(int minuty) => Import().Ustaw(true, new DateOnly(2026, 12, 1), minuty, null, Teraz).Error.Code.ShouldBe("ksef.import_interwal");

    [Fact]
    public void Przebieg_blokuje_drugi_a_po_przerwaniu_mozna_wznowic()
    {
        var i = Import(auto: true);
        i.Rozpocznij(Teraz);
        i.CzasNaPrzebieg(Teraz.AddMinutes(9)).ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => i.Rozpocznij(Teraz));
        i.CzasNaPrzebieg(Teraz.AddMinutes(10)).ShouldBeTrue();
    }

    [Fact]
    public void Koniec_przebiegu_planuje_cykl_dalszy_ciag_albo_nic()
    {
        var auto = Import(auto: true);
        auto.Rozpocznij(Teraz);
        auto.Zakoncz(true, null, Teraz);
        (auto.NastepnyO, auto.KompletnyO).ShouldBe((Teraz.AddHours(1), Teraz));
        auto.Rozpocznij(Teraz.AddHours(1));
        auto.Zakoncz(false, Teraz.AddMinutes(75), Teraz.AddHours(1));
        (auto.NastepnyO, auto.KompletnyO).ShouldBe((Teraz.AddMinutes(75), Teraz));

        var reczny = Import();
        reczny.Zlec(Osoba, TimeSpan.FromMinutes(3), Teraz);
        reczny.Rozpocznij(Teraz);
        reczny.Zakoncz(true, null, Teraz);
        reczny.NastepnyO.ShouldBeNull();

        // Kolejne kliknięcie nie skraca odstępu między przebiegami.
        reczny.Zlec(Osoba, TimeSpan.FromMinutes(3), Teraz.AddMinutes(1));
        reczny.NastepnyO.ShouldBe(Teraz.AddMinutes(3));
    }

    [Fact]
    public void Limit_ksef_wstrzymuje_takze_reczne_zlecenie()
    {
        var i = Import();
        i.Zlec(Osoba, TimeSpan.Zero, Teraz);
        i.Rozpocznij(Teraz);
        i.Wstrzymaj("limit", Teraz.AddMinutes(40));
        i.Zlec(Osoba, TimeSpan.Zero, Teraz.AddMinutes(5));
        i.NastepnyO.ShouldBe(Teraz.AddMinutes(40));
        i.CzasNaPrzebieg(Teraz.AddMinutes(39)).ShouldBeFalse();
        i.CzasNaPrzebieg(Teraz.AddMinutes(40)).ShouldBeTrue();
    }

    [Fact]
    public void Nieudane_reczne_pobieranie_konczy_sie_po_wyczerpaniu_prob()
    {
        var i = Import();
        i.Zlec(Osoba, TimeSpan.Zero, Teraz);
        i.Niepowodzenie(500, "błąd", Teraz.AddMinutes(1), 2);
        i.NastepnyO.ShouldBe(Teraz.AddMinutes(1));
        i.Niepowodzenie(500, "błąd", Teraz.AddMinutes(2), 2);
        (i.NastepnyO, i.OpisBledu).ShouldBe((null, "błąd"));
    }

    [Fact]
    public void Powiadomienie_raz_na_przebieg_takze_po_przerwaniu()
    {
        var i = Import(auto: true);
        i.ClearDomainEvents();
        i.Rozpocznij(Teraz);
        i.ZapiszStrone(2, Teraz, null, Teraz);
        i.DomainEvents.ShouldBeEmpty();
        i.Rozpocznij(Teraz.AddMinutes(11));
        i.ZapiszStrone(1, Teraz, null, Teraz);
        i.Zakoncz(true, null, Teraz);
        i.DomainEvents.ShouldHaveSingleItem().ShouldBeOfType<NoweFakturyZakupuKsef>().Liczba.ShouldBe(3);
        i.Nowe.ShouldBe(0);
    }

    [Fact]
    public void Plik_tylko_ze_zgodnym_skrotem()
    {
        var f = Faktura();
        var plikId = new PlikFakturyZakupuKsefId(new Guid("00000000-0000-0000-0000-000000000004"));
        f.PrzyjmijPlik(plikId, Encoding.UTF8.GetBytes("<Inna/>"), Teraz, Teraz.AddMinutes(1), 2).ShouldBeNull();
        (f.StatusPliku, f.Problem, f.NastepnaProbaO).ShouldBe((StatusPlikuZakupuKsef.Oczekuje, FakturaZakupuKsef.ProblemSkrot, Teraz.AddMinutes(1)));
        f.PonowPobranie(Teraz).IsFailure.ShouldBeTrue();
        f.PrzyjmijPlik(plikId, [], Teraz, Teraz.AddMinutes(1), 2).ShouldBeNull();
        f.StatusPliku.ShouldBe(StatusPlikuZakupuKsef.Blad);
        f.PonowPobranie(Teraz).IsSuccess.ShouldBeTrue();
        f.PrzyjmijPlik(plikId, Tresc, Teraz, Teraz, 2)!.Skrot.ShouldBe(f.Skrot);
        (f.StatusPliku, f.Problem, f.NastepnaProbaO).ShouldBe((StatusPlikuZakupuKsef.Pobrany, null, null));
        Should.Throw<InvalidOperationException>(() => f.OdrzucPlik("x"));
    }

    [Theory]
    [InlineData(Numer, Nip, "Vat", true)]
    [InlineData("5265877635-20250826-0100001AF629-AE", Nip, "Vat", false)]
    [InlineData(Numer, "1234563218", "Vat", false)]
    [InlineData(Numer, "1234563218", "VatRr", true)]
    [InlineData("5265877635-20250826-0100001AF629-0AF", Nip, "Vat", true)]
    public void Numer_ksef_musi_sie_zgadzac(string numer, string nip, string rodzaj, bool poprawny)
    {
        var f = Faktura(numer, nip, rodzaj);
        f.StatusPliku.ShouldBe(poprawny ? StatusPlikuZakupuKsef.Oczekuje : StatusPlikuZakupuKsef.Blad);
        f.Problem.ShouldBe(poprawny ? null : FakturaZakupuKsef.ProblemNumer);
        f.PonowPobranie(Teraz).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Stany_import_pominiecie_przywrocenie()
    {
        var f = Faktura();
        f.Przywroc().IsFailure.ShouldBeTrue();
        f.Pomin("  ", Osoba, Teraz).Error.Code.ShouldBe("ksef.zakup_powod");
        f.Pomin("prywatna", Osoba, Teraz).IsSuccess.ShouldBeTrue();
        f.Zaimportuj(Osoba, false, Osoba, Teraz).Error.Code.ShouldBe("ksef.zakup_pominiety");
        f.Przywroc().IsSuccess.ShouldBeTrue();
        (f.Status, f.Powod).ShouldBe((StatusFakturyZakupuKsef.Wykryta, null));
        var dokument = new Guid("00000000-0000-0000-0000-000000000005");
        f.Zaimportuj(dokument, true, Osoba, Teraz).IsSuccess.ShouldBeTrue();
        f.Zaimportuj(dokument, true, Osoba, Teraz).Error.Code.ShouldBe("ksef.zakup_zaimportowany");
        f.Pomin("x", Osoba, Teraz).IsFailure.ShouldBeTrue();
        f.ZwolnijDokument(Osoba);
        f.Status.ShouldBe(StatusFakturyZakupuKsef.Zaimportowana);
        f.ZwolnijDokument(dokument);
        (f.Status, f.DokumentId, f.Powiazana).ShouldBe((StatusFakturyZakupuKsef.Wykryta, null, false));
    }
}
