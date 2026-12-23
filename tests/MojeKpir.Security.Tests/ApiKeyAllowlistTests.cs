using System.Reflection;
using MojeKpir.Application.Tenancy.Abstractions;

namespace MojeKpir.Security.Tests;

/// <summary>
/// Manifest allowlisty kluczy API (ADR-020, ADR-058). Jawna lista: dodanie <c>[AllowApiKey]</c> do nowego żądania wymaga świadomej zmiany tego testu
/// (przegląd bezpieczeństwa), a obszary „tylko człowiek / step-up” muszą pozostać poza listą.
/// </summary>
public sealed class ApiKeyAllowlistTests
{
    private static readonly string[] Expected =
    [
        "AnulujZakup",
        "ArchiwizujDefinicjePola",
        "ArchiwizujPozycjeKatalogu",
        "DodajOdliczeniePit",
        "DodajRachunekKontrahenta",
        "DodajWersjeZalacznika",
        "DodajZalacznik",
        "DokumentyZamowienia",
        "EksportKalendarza",
        "EksportujRaport",
        "EwidencjaSrodkowTrwalych",
        "HistoriaUstawien",
        "InformacjeVatUeRoku",
        "KanalyPowiadomien",
        "KatalogAkcji",
        "KatalogRaportow",
        "KatalogTypowPol",
        "KatalogUprawnien",
        "KatalogWymiany",
        "KorektyFaktury",
        "LiczbaNieprzeczytanychPowiadomien",
        "ListaCzlonkow",
        "ListaDefinicjiPol",
        "ListaDostosowanAkcji",
        "ListaImportowWyciagow",
        "ListaImportowWymiany",
        "ListaKategoriiKosztow",
        "ListaOdliczenPit",
        "ListaParserowWyciagow",
        "ListaPlatnosciZus",
        "ListaPowiadomien",
        "ListaProfiliCsv",
        "ListaProfiliWymiany",
        "ListaRachunkowFirmy",
        "ListaRol",
        "ListaScenariuszyPit",
        "ListaSeriiNumeracji",
        "ListaStratPit",
        "ListaTerminowWlasnych",
        "ListaTypowDokumentow",
        "ListaUlg",
        "ListaUstawienZus",
        "ListaWpisowKpir",
        "ListaWplatPit",
        "ListaZadanEksportu",
        "ListaZadanOcr",
        "ListaZalacznikow",
        "ListaZaproszen",
        "ListaZrodelTerminow",
        "MetadaneDochoduRocznegoKpir",
        "MetadaneEwidencjiSrodkowTrwalych",
        "MetadaneFormularzaEwidencjiSprzedazy",
        "MetadaneFormularzaFakturKasowych",
        "MetadaneFormularzaFaktury",
        "MetadaneFormularzaKatalogu",
        "MetadaneFormularzaKontrahenta",
        "MetadaneFormularzaKpir",
        "MetadaneFormularzaSpisuKpir",
        "MetadaneFormularzaSrodkaTrwalego",
        "MetadaneFormularzaVatUe",
        "MetadaneFormularzaZakupu",
        "MetadaneGenerowaniaJpkPkpir",
        "MetadaneGenerowaniaJpkV7",
        "MetadaneKategoriiKosztu",
        "MetadaneListyEwidencjiSprzedazy",
        "MetadaneListyFaktur",
        "MetadaneListyFakturKasowych",
        "MetadaneListyKatalogu",
        "MetadaneListyKontrahentow",
        "MetadaneListyKpir",
        "MetadaneListyOdliczenPit",
        "MetadaneListyPlatnosciZus",
        "MetadaneListyPlikowJpk",
        "MetadaneListyRozliczenVat",
        "MetadaneListySkladekZus",
        "MetadaneListySpisowKpir",
        "MetadaneListyStratPit",
        "MetadaneListyUstawienZus",
        "MetadaneListyVatUe",
        "MetadaneListyWplatPit",
        "MetadaneListyZakupow",
        "MetadaneListyZaliczekPit",
        "MetadaneListyZapisowVat",
        "MetadaneOdliczeniaPit",
        "MetadaneOznaczenJpk",
        "MetadanePlatnosciZus",
        "MetadaneRozliczeniaVat",
        "MetadaneSkladekZus",
        "MetadaneSymulacjiPit",
        "MetadaneUjeciaVat",
        "MetadaneUstawienZus",
        "MetadaneWplatyPit",
        "MetadaneZaliczkiPit",
        "MetadaneZamknieciaRokuKpir",
        "MozliwosciOcr",
        "NaliczOdpisyAmortyzacyjne",
        "OkresyKpir",
        "OznaczNieDuplikat",
        "OznaczPowiadomieniePrzeczytane",
        "OznaczTerminKalendarza",
        "OznaczWszystkiePowiadomieniaPrzeczytane",
        "OznaczZapisVat",
        "PlanAmortyzacjiRoku",
        "PobierzDefinicjePola",
        "PobierzFakture",
        "PobierzPdfFaktury",
        "PobierzFirme",
        "PobierzImportWyciagu",
        "PobierzImportWymiany",
        "PobierzInformacjeVatUe",
        "PobierzKontrahenta",
        "PobierzKursWaluty",
        "PobierzPozycjeKatalogu",
        "PobierzPreferencjePowiadomien",
        "PobierzProfilCsv",
        "PobierzProfilWymiany",
        "PobierzRole",
        "PobierzRozliczenieVat",
        "PobierzSkladkiZus",
        "PobierzSlownikiKpir",
        "PobierzSrodekTrwaly",
        "PobierzStanPoczatkowy",
        "PobierzTerminWlasny",
        "PobierzTrescZalacznika",
        "PobierzWpisKpir",
        "PobierzWzorKpir",
        "PobierzZadanieEksportu",
        "PobierzZadanieOcr",
        "PobierzZakup",
        "PobierzZalacznik",
        "PobierzZaliczkePit",
        "PobierzZapisVat",
        "PodgladImportuWyciagu",
        "PodgladKalendarza",
        "PodgladNastepnegoNumeru",
        "PodsumowanieKpir",
        "PrzeliczFakture",
        "PrzeliczZakup",
        "PrzestawDefinicjePol",
        "PrzyjmijSrodekTrwaly",
        "PrzywrocDefinicjePola",
        "PrzywrocKategorieKosztu",
        "PrzywrocKontrahenta",
        "PrzywrocPozycjeKatalogu",
        "PrzywrocZalacznik",
        "RozliczeniaVatRoku",
        "RozliczenieRocznePit",
        "RozliczenieRoczneZdrowotnej",
        "SkladkiZusRoku",
        "SlownikJednostekKatalogu",
        "StanLimituZwolnienia",
        "SymulujFormyOpodatkowania",
        "SzukajFaktur",
        "SzukajKontrahentow",
        "SzukajKst",
        "SzukajPozycjiKatalogu",
        "SzukajZakupow",
        "SzukajZapisowVat",
        "TransakcjeBankowe",
        "UjmijZapisVat",
        "UkonczTerminWlasny",
        "UstawieniaNaDzien",
        "UsunDostosowanieAkcji",
        "UsunPowiadomienie",
        "UsunProfilWymiany",
        "UsunRachunekKontrahenta",
        "UsunSzkicFaktury",
        "UsunSzkicZakupu",
        "UsunTerminWlasny",
        "UsunWpisKpir",
        "UsunZalacznik",
        "UtworzDefinicjePola",
        "UtworzDostosowanieAkcji",
        "UtworzFakture",
        "UtworzFaktureKoncowa",
        "UtworzFaktureZProformy",
        "UtworzKategorieKosztu",
        "UtworzKontrahenta",
        "UtworzKorekteFaktury",
        "UtworzNastepnaZaliczke",
        "UtworzPozycjeKatalogu",
        "UtworzProfilWymiany",
        "UtworzTerminWlasny",
        "UtworzWpisKpir",
        "UtworzZakup",
        "UzupelnijEwidencjeVat",
        "WersjeWpisuKpir",
        "WykonajRaport",
        "WystawFakture",
        "ZaksiegujWpisyKpir",
        "ZaliczkiPitRoku",
        "ZapiszScenariuszPit",
        "ZapiszUstawieniaZus",
        "ZarchiwizujKontrahenta",
        "ZarejestrujPlatnoscZus",
        "ZarejestrujWplatePit",
        "ZatwierdzImportWyciagu",
        "ZatwierdzInformacjeVatUe",
        "ZatwierdzRozliczenieVat",
        "ZatwierdzSkladkiZus",
        "ZatwierdzZakup",
        "ZatwierdzZaliczkePit",
        "ZlecOcr",
        "ZmienDefinicjePola",
        "ZmienDostosowanieAkcji",
        "ZmienFakture",
        "ZmienKategorieKosztu",
        "ZmienKontrahenta",
        "ZmienPozycjeKatalogu",
        "ZmienProfilWymiany",
        "ZmienSrodekTrwaly",
        "ZmienTerminWlasny",
        "ZmienWpisKpir",
        "ZmienZakup",
    ];

    /// <summary>Nigdy dla klucza API: klucze, role/członkowie/zaproszenia (zmiany), backup/restore, RODO, webhooki i akcje własne, administracja, konto/MFA.</summary>
    private static readonly string[] MustNotBeAllowed =
    [
        "UtworzKluczApi", "UnieważKluczApi", "UtworzRole", "ZmienRole", "UsunRole", "DodajCzlonka", "UsunCzlonka", "UtworzZaproszenie",
        "UtworzKopieZapasowa", "PrzywrocKopieZapasowa", "AnonimizujKontrahenta", "ZleceUsuniecieFirmy",
        "UtworzAkcjeWlasna", "ZmienAkcjeWlasna", "UsunAkcjeWlasna", "RotujSekretAkcjiWlasnej", "UruchomAkcjeWlasna",
        "UstawRetencjeZalacznika", "WycofajImportWyciagu", "UstawZrodloTerminow", "UstawPreferencjePowiadomien", "HistoriaKontrahenta", "AkceptujZadanieOcr", "OdrzucZadanieOcr",
    ];

    private static string[] Actual() =>
        typeof(AllowApiKeyAttribute).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<AllowApiKeyAttribute>() is not null)
            .Select(t => t.Name).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void Allowlista_kluczy_api_jest_dokladnie_taka_jak_w_manifescie()
    {
        Actual().ShouldBe(Expected.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void Obszary_tylko_dla_czlowieka_nie_sa_na_allowliscie()
    {
        var actual = Actual();
        foreach (var name in MustNotBeAllowed)
        {
            actual.ShouldNotContain(name);
        }

        // Ochrona przed literówką w liście zakazanych: te typy faktycznie istnieją, więc test sprawdza realny kod.
        var all = typeof(AllowApiKeyAttribute).Assembly.GetTypes().Select(t => t.Name).ToHashSet();
        MustNotBeAllowed.Count(all.Contains).ShouldBeGreaterThan(10);
    }

    [Fact]
    public void Kazde_zadanie_z_allowlisty_wymaga_uprawnienia()
    {
        foreach (var type in typeof(AllowApiKeyAttribute).Assembly.GetTypes().Where(t => t.GetCustomAttribute<AllowApiKeyAttribute>() is not null))
        {
            type.GetCustomAttribute<RequiresPermissionAttribute>().ShouldNotBeNull(type.Name);
        }
    }
}
