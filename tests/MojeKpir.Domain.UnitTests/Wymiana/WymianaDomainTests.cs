using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Domain.UnitTests.Wymiana;

public sealed class WymianaDomainTests
{
    private static readonly TenantId Tenant = new(Guid.CreateVersion7());
    private static readonly DateTimeOffset Teraz = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    private static readonly Dictionary<string, string> Mapa = new() { ["Firma"] = "nazwa", ["NIP"] = "identyfikator" };

    private static ProfilWymianyId Id() => new(Guid.CreateVersion7());

    public static TheoryData<OpcjeFormatu, string> ZleOpcje => new()
    {
        { new OpcjeFormatu { Separator = "x" }, "wymiana.opcje.separator" },
        { new OpcjeFormatu { Kodowanie = "utf-16" }, "wymiana.opcje.kodowanie" },
        { new OpcjeFormatu { PominWierszy = 101 }, "wymiana.opcje.pomin" },
        { new OpcjeFormatu { SeparatorDziesietny = ";" }, "wymiana.opcje.dziesietny" },
        { new OpcjeFormatu { FormatDaty = "dd/MM" }, "wymiana.opcje.format_daty" },
        { new OpcjeFormatu { Arkusz = new string('a', 81) }, "wymiana.opcje.arkusz" },
    };

    [Theory]
    [MemberData(nameof(ZleOpcje))]
    public void Opcje_odrzucaja_niepoprawne_wartosci(OpcjeFormatu opcje, string kod) => opcje.Waliduj().Error.Code.ShouldBe(kod);

    [Fact]
    public void Opcje_domyslne_sa_poprawne() => new OpcjeFormatu().Waliduj().IsSuccess.ShouldBeTrue();

    [Fact]
    public void Profil_tworzy_sie_z_przycietymi_danymi_i_mapowaniem_niezaleznym_od_wielkosci_liter()
    {
        var p = ProfilWymiany.Utworz(Id(), Tenant, "  Mój profil ", " kontrahenci ", " csv ", new OpcjeFormatu(), Mapa, Teraz);

        p.IsSuccess.ShouldBeTrue();
        p.Value.Nazwa.ShouldBe("Mój profil");
        p.Value.Encja.ShouldBe("kontrahenci");
        p.Value.Format.ShouldBe("csv");
        p.Value.Mapowanie["firma"].ShouldBe("nazwa");
    }

    [Theory]
    [InlineData("", "kontrahenci", "csv", "wymiana.profil.nazwa")]
    [InlineData("a", "Zly Kod", "csv", "wymiana.profil.encja")]
    [InlineData("a", "kontrahenci", "", "wymiana.profil.format")]
    public void Profil_waliduje_nazwe_encje_i_format(string nazwa, string encja, string format, string kod) =>
        ProfilWymiany.Utworz(Id(), Tenant, nazwa, encja, format, new OpcjeFormatu(), Mapa, Teraz).Error.Code.ShouldBe(kod);

    [Fact]
    public void Mapowanie_odrzuca_puste_zdublowane_pola_i_zle_numery_kolumn()
    {
        ProfilWymiany.WalidujMapowanie(new Dictionary<string, string>(), true).Error.Code.ShouldBe("wymiana.mapowanie.liczba");
        ProfilWymiany.WalidujMapowanie(new Dictionary<string, string> { ["a"] = "nazwa", ["b"] = "nazwa" }, true).Error.Code.ShouldBe("wymiana.mapowanie.duplikat");
        ProfilWymiany.WalidujMapowanie(new Dictionary<string, string> { ["a"] = "nazwa" }, false).Error.Code.ShouldBe("wymiana.mapowanie.kolumna");
        ProfilWymiany.WalidujMapowanie(new Dictionary<string, string> { ["#0"] = "nazwa" }, true).Error.Code.ShouldBe("wymiana.mapowanie.kolumna");
        ProfilWymiany.WalidujMapowanie(new Dictionary<string, string> { [" "] = "nazwa" }, true).Error.Code.ShouldBe("wymiana.mapowanie.kolumna");
        ProfilWymiany.WalidujMapowanie(new Dictionary<string, string> { ["a"] = " " }, true).Error.Code.ShouldBe("wymiana.mapowanie.pole");
        ProfilWymiany.WalidujMapowanie(new Dictionary<string, string> { ["#1"] = "nazwa", ["#2"] = "identyfikator" }, false).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Profil_zmiana_waliduje_i_nadpisuje()
    {
        var p = ProfilWymiany.Utworz(Id(), Tenant, "A", "kontrahenci", "csv", new OpcjeFormatu(), Mapa, Teraz).Value;

        p.Zmien("B", "kontrahenci", "json", new OpcjeFormatu { Separator = ";" }, new Dictionary<string, string> { ["x"] = "nazwa" }).IsSuccess.ShouldBeTrue();
        p.Nazwa.ShouldBe("B");
        p.Format.ShouldBe("json");
        p.Mapowanie.Count.ShouldBe(1);
        p.Zmien("", "kontrahenci", "csv", new OpcjeFormatu(), Mapa).IsFailure.ShouldBeTrue();
        p.Nazwa.ShouldBe("B");
    }

    [Fact]
    public void Import_odrzuca_ujemne_liczniki_i_przycina_nazwe_pliku()
    {
        var dane = new DaneImportuWymiany("kontrahenci", "csv", new string('x', 500), "odcisk", null, "pomin", 10, 5, 2, 3, 0);

        var ok = ImportWymiany.Utworz(new ImportWymianyId(Guid.CreateVersion7()), Tenant, dane, null, Teraz);

        ok.IsSuccess.ShouldBeTrue();
        ok.Value.NazwaPliku.Length.ShouldBe(ReguliWymiany.MaksNazwaPliku);
        ImportWymiany.Utworz(new ImportWymianyId(Guid.CreateVersion7()), Tenant, dane with { Bledne = -1 }, null, Teraz).Error.Code.ShouldBe("wymiana.import.liczniki");
    }

    [Fact]
    public void Zadanie_eksportu_przechodzi_przez_statusy_i_zeruje_tresc_przy_bledzie()
    {
        var z = ZadanieEksportu.Utworz(new ZadanieEksportuId(Guid.CreateVersion7()), Tenant, "kontrahenci", "csv", "{}", null, Teraz);
        z.Status.ShouldBe(StatusZadaniaEksportu.Oczekuje);

        z.RozpocznijWToku();
        z.Status.ShouldBe(StatusZadaniaEksportu.WToku);
        z.Zakoncz("k.csv", "text/csv", [1, 2, 3], 7, Teraz, Teraz.AddHours(1));
        z.Status.ShouldBe(StatusZadaniaEksportu.Gotowy);
        z.Rozmiar.ShouldBe(3);
        z.Wiersze.ShouldBe(7);

        z.Niepowodzenie(new string('b', 500), Teraz, Teraz.AddHours(1));
        z.Status.ShouldBe(StatusZadaniaEksportu.Blad);
        z.Tresc.ShouldBeNull();
        z.Blad!.Length.ShouldBe(200);
    }
}
