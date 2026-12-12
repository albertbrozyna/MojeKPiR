using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Domain.UnitTests.Wyciagi;

public sealed class WyciagiDomainTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);

    private static MapowanieCsv Poprawne() => new() { KolumnaDataKsiegowania = "Data", KolumnaKwota = "Kwota" };

    [Fact]
    public void Mapowanie_poprawne_przechodzi_walidacje() => Poprawne().Waliduj().IsSuccess.ShouldBeTrue();

    public static TheoryData<MapowanieCsv, string> Niepoprawne => new()
    {
        { Poprawne() with { Separator = 'x' }, "wyciagi.profil.separator" },
        { Poprawne() with { Kodowanie = "utf-16" }, "wyciagi.profil.kodowanie" },
        { Poprawne() with { PominWierszy = 101 }, "wyciagi.profil.pomin" },
        { Poprawne() with { SeparatorDziesietny = ';' }, "wyciagi.profil.dziesietny" },
        { Poprawne() with { FormatDaty = "dd/MM" }, "wyciagi.profil.format_daty" },
        { Poprawne() with { FormatDaty = "yyyy-MM-dd HH:mm" }, "wyciagi.profil.format_daty" },
        { Poprawne() with { KolumnaDataKsiegowania = " " }, "wyciagi.profil.data" },
        { Poprawne() with { KolumnaKwota = null }, "wyciagi.profil.kwota" },
        { Poprawne() with { KolumnaObciazenia = "O", KolumnaUznania = "U" }, "wyciagi.profil.kwota" },
        { Poprawne() with { KolumnaKwota = null, KolumnaObciazenia = "O" }, "wyciagi.profil.kwota" },
        { Poprawne() with { KolumnyTytulu = ["a", "b", "c", "d", "e", "f", "g"] }, "wyciagi.profil.tytul" },
        { Poprawne() with { KolumnaReferencja = new string('x', 81) }, "wyciagi.profil.kolumna" },
        { Poprawne() with { MaNaglowek = false }, "wyciagi.profil.kolumna" },
        { Poprawne() with { KolumnaReferencja = "#0" }, "wyciagi.profil.kolumna" },
    };

    [Theory]
    [MemberData(nameof(Niepoprawne))]
    public void Mapowanie_niepoprawne_jest_odrzucane(MapowanieCsv mapowanie, string kod)
    {
        var wynik = mapowanie.Waliduj();
        wynik.IsFailure.ShouldBeTrue();
        wynik.Error.Code.ShouldBe(kod);
    }

    [Fact]
    public void Mapowanie_bez_naglowka_wymaga_numerow_kolumn() =>
        (Poprawne() with { MaNaglowek = false, KolumnaDataKsiegowania = "#1", KolumnaKwota = "#2" }).Waliduj().IsSuccess.ShouldBeTrue();

    [Fact]
    public void Profil_wymaga_nazwy_i_poprawnego_mapowania()
    {
        ProfilCsv.Utworz(new ProfilCsvId(Guid.CreateVersion7()), Tenant, " ", Poprawne(), Teraz).IsFailure.ShouldBeTrue();
        ProfilCsv.Utworz(new ProfilCsvId(Guid.CreateVersion7()), Tenant, "Bank", Poprawne() with { Separator = '?' }, Teraz).IsFailure.ShouldBeTrue();
        var p = ProfilCsv.Utworz(new ProfilCsvId(Guid.CreateVersion7()), Tenant, " Bank ", Poprawne(), Teraz).Value;
        p.Nazwa.ShouldBe("Bank");
        p.Zmien("Inny", Poprawne() with { KolumnaKwota = null }).IsFailure.ShouldBeTrue();
        p.Nazwa.ShouldBe("Bank");
    }

    private static DaneImportuWyciagu Dane(DateOnly? od = null, DateOnly? @do = null) =>
        new("mt940", "wyciag.sta", new string('a', 64), "PLN", od ?? new DateOnly(2026, 12, 1), @do ?? new DateOnly(2026, 12, 31), 100m, 150m, 2, 0, false);

    [Fact]
    public void Import_rejestruje_zdarzenie_i_odrzuca_odwrocony_okres()
    {
        var rachunek = new RachunekFirmyId(Guid.CreateVersion7());
        var ok = ImportWyciagu.Utworz(new ImportWyciaguId(Guid.CreateVersion7()), Tenant, rachunek, Dane(), Guid.CreateVersion7(), Teraz);
        ok.IsSuccess.ShouldBeTrue();
        ok.Value.DomainEvents.OfType<ImportWyciaguZatwierdzony>().Single().LiczbaTransakcji.ShouldBe(2);
        ImportWyciagu.Utworz(new ImportWyciaguId(Guid.CreateVersion7()), Tenant, rachunek, Dane(new DateOnly(2026, 12, 31), new DateOnly(2026, 12, 1)), null, Teraz).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Transakcja_odrzuca_zerowa_kwote_i_zly_hash_oraz_przycina_pola()
    {
        var import = new ImportWyciaguId(Guid.CreateVersion7());
        var rachunek = new RachunekFirmyId(Guid.CreateVersion7());
        DaneTransakcjiBankowej Dane(decimal kwota, string hash, string? tytul = "t") =>
            new(new DateOnly(2026, 12, 2), null, kwota, "PLN", " ACME ", null, null, null, tytul, "ref", null, hash, 1);

        TransakcjaBankowa.Utworz(new TransakcjaBankowaId(Guid.CreateVersion7()), Tenant, import, rachunek, Dane(0m, new string('a', 64))).IsFailure.ShouldBeTrue();
        TransakcjaBankowa.Utworz(new TransakcjaBankowaId(Guid.CreateVersion7()), Tenant, import, rachunek, Dane(1m, "krotki")).IsFailure.ShouldBeTrue();
        var t = TransakcjaBankowa.Utworz(new TransakcjaBankowaId(Guid.CreateVersion7()), Tenant, import, rachunek, Dane(-5m, new string('a', 64), new string('x', 2000))).Value;
        t.KontrahentNazwa.ShouldBe("ACME");
        t.Tytul!.Length.ShouldBe(ReguliWyciagow.MaksTytul);
        t.Kwota.ShouldBe(-5m);
    }
}
