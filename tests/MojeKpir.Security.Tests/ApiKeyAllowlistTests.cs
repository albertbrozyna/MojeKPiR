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
        "ArchiwizujDefinicjePola",
        "ArchiwizujPozycjeKatalogu",
        "DodajRachunekKontrahenta",
        "DodajWersjeZalacznika",
        "DodajZalacznik",
        "EksportujRaport",
        "HistoriaUstawien",
        "KanalyPowiadomien",
        "KatalogAkcji",
        "KatalogRaportow",
        "KatalogTypowPol",
        "KatalogUprawnien",
        "KatalogWymiany",
        "LiczbaNieprzeczytanychPowiadomien",
        "ListaCzlonkow",
        "ListaDefinicjiPol",
        "ListaDostosowanAkcji",
        "ListaImportowWyciagow",
        "ListaImportowWymiany",
        "ListaParserowWyciagow",
        "ListaPowiadomien",
        "ListaProfiliCsv",
        "ListaProfiliWymiany",
        "ListaRachunkowFirmy",
        "ListaRol",
        "ListaSeriiNumeracji",
        "ListaTerminowWlasnych",
        "ListaUlg",
        "ListaWpisowKpir",
        "ListaZadanOcr",
        "ListaZadanEksportu",
        "ListaZalacznikow",
        "ListaZaproszen",
        "ListaZrodelTerminow",
        "MetadaneDochoduRocznegoKpir",
        "MetadaneFormularzaKatalogu",
        "MetadaneFormularzaKontrahenta",
        "MetadaneFormularzaKpir",
        "MetadaneFormularzaSpisuKpir",
        "MetadaneFormularzaEwidencjiSprzedazy",
        "MetadaneFormularzaFakturKasowych",
        "MetadaneGenerowaniaJpkPkpir",
        "MetadaneListyKatalogu",
        "MetadaneListyKontrahentow",
        "MetadaneListyKpir",
        "MetadaneListyPlikowJpk",
        "MetadaneListySpisowKpir",
        "MetadaneListyEwidencjiSprzedazy",
        "MetadaneListyFakturKasowych",
        "MetadaneZamknieciaRokuKpir",
        "MozliwosciOcr",
        "OkresyKpir",
        "OznaczPowiadomieniePrzeczytane",
        "OznaczWszystkiePowiadomieniaPrzeczytane",
        "PobierzDefinicjePola",
        "PobierzFirme",
        "PobierzImportWyciagu",
        "PobierzImportWymiany",
        "PobierzKontrahenta",
        "PobierzKursWaluty",
        "PobierzPozycjeKatalogu",
        "PobierzPreferencjePowiadomien",
        "PobierzProfilCsv",
        "PobierzProfilWymiany",
        "PobierzRole",
        "PobierzSlownikiKpir",
        "PobierzStanPoczatkowy",
        "PobierzTerminWlasny",
        "PobierzTrescZalacznika",
        "PobierzWpisKpir",
        "PobierzWzorKpir",
        "PobierzZadanieOcr",
        "PobierzZadanieEksportu",
        "PobierzZalacznik",
        "PodgladImportuWyciagu",
        "PodgladKalendarza",
        "PodgladNastepnegoNumeru",
        "PodsumowanieKpir",
        "PrzestawDefinicjePol",
        "PrzywrocDefinicjePola",
        "PrzywrocKontrahenta",
        "PrzywrocPozycjeKatalogu",
        "PrzywrocZalacznik",
        "SlownikJednostekKatalogu",
        "SzukajKontrahentow",
        "SzukajPozycjiKatalogu",
        "TransakcjeBankowe",
        "UkonczTerminWlasny",
        "UstawieniaNaDzien",
        "UsunDostosowanieAkcji",
        "UsunPowiadomienie",
        "UsunProfilWymiany",
        "UsunRachunekKontrahenta",
        "UsunTerminWlasny",
        "UsunWpisKpir",
        "UsunZalacznik",
        "UtworzDefinicjePola",
        "UtworzDostosowanieAkcji",
        "UtworzKontrahenta",
        "UtworzPozycjeKatalogu",
        "UtworzProfilWymiany",
        "UtworzTerminWlasny",
        "UtworzWpisKpir",
        "WersjeWpisuKpir",
        "WykonajRaport",
        "ZaksiegujWpisyKpir",
        "ZarchiwizujKontrahenta",
        "ZatwierdzImportWyciagu",
        "ZlecOcr",
        "ZmienDefinicjePola",
        "ZmienDostosowanieAkcji",
        "ZmienKontrahenta",
        "ZmienPozycjeKatalogu",
        "ZmienProfilWymiany",
        "ZmienTerminWlasny",
        "ZmienWpisKpir",
        "EwidencjaSrodkowTrwalych",
        "PobierzSrodekTrwaly",
        "PlanAmortyzacjiRoku",
        "SzukajKst",
        "PrzyjmijSrodekTrwaly",
        "ZmienSrodekTrwaly",
        "NaliczOdpisyAmortyzacyjne",
        "MetadaneFormularzaSrodkaTrwalego",
        "MetadaneEwidencjiSrodkowTrwalych",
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
