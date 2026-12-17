using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07a-1d: metadane UI i układy spisu z natury oraz JPK_PKPIR, słownik przyczyn spisu, akcje i menu (BACKLOG O-07a1c-1/2/6).</summary>
public sealed class KpirSpisJpkMetadataTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string SpisFormularz = "/api/v1/kpir/spisy/metadane-formularza";
    private const string SpisyLista = "/api/v1/kpir/spisy/metadane-listy";
    private const string Przyczyny = "/api/v1/kpir/spisy/przyczyny";
    private const string JpkGenerowanie = "/api/v1/kpir/jpk/metadane-generowania";
    private const string JpkLista = "/api/v1/kpir/jpk/metadane-listy";
    private const string Uklady = "/api/v1/uklady";

    private static readonly string[] Adresy = [$"{SpisFormularz}?naDzien=2026-12-31", SpisyLista, $"{Przyczyny}?naDzien=2026-12-31", JpkGenerowanie, JpkLista];

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, string BezFirmy)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var bezFirmy = await api.RegisterAndLoginAsync();
        return (api, token, viewer.AccessToken, otherToken, bezFirmy.AccessToken);
    }

    private static Dictionary<string, JsonElement> WgNazwy(JsonElement tablica, string wlasciwosc = "name") =>
        tablica.EnumerateArray().ToDictionary(p => p.GetProperty(wlasciwosc).GetString()!);

    [Fact]
    public async Task Authz_brak_tokena_brak_firmy_i_odczyt_dla_podgladu()
    {
        var (api, owner, viewer, _, bezFirmy) = await SetupAsync();
        foreach (var adres in Adresy)
        {
            (await api.StatusOfAsync(HttpMethod.Get, adres, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, adres);
            (await api.StatusOfAsync(HttpMethod.Get, adres, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden, adres);
            (await api.StatusOfAsync(HttpMethod.Get, adres, viewer)).ShouldBe(HttpStatusCode.OK, adres);
            (await api.StatusOfAsync(HttpMethod.Get, adres, owner)).ShouldBe(HttpStatusCode.OK, adres);
        }
    }

    [Fact]
    public async Task Akcje_obcego_lub_nieistniejacego_zasobu_daja_404()
    {
        var (api, owner, _, other, _) = await SetupAsync();
        using var utworzony = await api.PostAsync("/api/v1/kpir/spisy", new { przyczyna = "koniec_roku", dataSpisu = "2026-12-31", wlasciciel = "Jan Kowalski", pozycje = Array.Empty<object>() }, owner);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created, await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = (await utworzony.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kpir/spisy/{id}/akcje", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kpir/spisy/{id}/akcje", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kpir/jpk/0190a3b2-0000-7000-8000-000000000001/akcje", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kpir/jpk/0190a3b2-0000-7000-8000-000000000001/akcje", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Walidacja_daty_poza_zakresem()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Get, $"{SpisFormularz}?naDzien=1999-12-31", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Przyczyny}?naDzien=2201-01-01", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Przyczyny}?naDzien=nie-data", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Przyczyny_spisu_pochodza_z_danych_regul_i_sa_tlumaczone()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var przyczyny = WgNazwy(await api.GetJsonAsync($"{Przyczyny}?naDzien=2026-12-31", owner), "kod");
        przyczyny.ShouldContainKey("koniec_roku");
        przyczyny["koniec_roku"].GetProperty("etykieta").GetString().ShouldBe("Na koniec roku podatkowego");
        przyczyny["koniec_roku"].GetProperty("jednostka").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task Formularz_spisu_naglowek_i_pozycja_ze_slownikami_i_warunkami()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();
        var meta = await api.GetJsonAsync($"{SpisFormularz}?naDzien=2026-12-31", owner);
        meta.GetProperty("naDzien").GetString().ShouldBe("2026-12-31");

        var pola = WgNazwy(meta.GetProperty("pola"));
        pola.Keys.ShouldBe(["przyczyna", "dataSpisu", "wlasciciel", "wskaznikKosztowUbocznychProc", "pomniejszenieArt22p", "pomniejszenieNieuregulowane", "uwagi"], ignoreOrder: true);
        pola["przyczyna"].GetProperty("required").GetBoolean().ShouldBeTrue();
        pola["przyczyna"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ShouldContain("koniec_roku");
        pola["przyczyna"].GetProperty("label").GetString().ShouldBe("Przyczyna sporządzenia spisu");
        pola["wskaznikKosztowUbocznychProc"].GetProperty("max").GetString().ShouldBe("100");

        var pozycja = WgNazwy(meta.GetProperty("polaPozycji"));
        pozycja["opis"].GetProperty("maxLength").GetInt32().ShouldBe(200);
        pozycja["wlasciciel"].GetProperty("requiredWhen").GetProperty("field").GetString().ShouldBe("obcy");
        pozycja["metodaWyceny"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ShouldContain("cena_zakupu_lub_nabycia");
        pozycja["cenaZakupu"].GetProperty("visibleWhen").GetProperty("values").EnumerateArray().Select(v => v.GetString()).ShouldContain("cena_rynkowa_nizsza");

        meta.GetProperty("pola").EnumerateArray().All(p => p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
        var podglad = await api.GetJsonAsync($"{SpisFormularz}?naDzien=2026-12-31", viewer);
        podglad.GetProperty("pola").EnumerateArray().Concat(podglad.GetProperty("polaPozycji").EnumerateArray())
            .All(p => !p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
    }

    [Fact]
    public async Task Spis_zgodny_z_metadanymi_jest_przyjmowany_i_ma_akcje_wg_stanu()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();
        using var utworzony = await api.PostAsync("/api/v1/kpir/spisy", new
        {
            przyczyna = "koniec_roku",
            dataSpisu = "2026-12-31",
            wlasciciel = "Jan Kowalski",
            pozycje = new object[] { new { opis = "Towar A", jednostkaMiary = "szt.", ilosc = "2", cena = "10.00", metodaWyceny = "cena_zakupu_lub_nabycia" } },
        }, owner);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created, await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = (await utworzony.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        var spis = await api.GetJsonAsync($"/api/v1/kpir/spisy/{id}/akcje", owner);
        spis.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldBe(["edytuj", "usun", "zatwierdz"], ignoreOrder: true);
        var podglad = await api.GetJsonAsync($"/api/v1/kpir/spisy/{id}/akcje", viewer);
        podglad.GetProperty("data").GetProperty("id").GetGuid().ShouldBe(id);
        podglad.GetProperty("_actions").EnumerateArray().All(a => !a.GetProperty("enabled").GetBoolean()).ShouldBeTrue();
    }

    [Fact]
    public async Task Listy_spisow_i_plikow_jpk_maja_kolumny_i_filtry_jak_zapytania()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var spisy = await api.GetJsonAsync(SpisyLista, owner);
        WgNazwy(spisy.GetProperty("columns")).Keys.ShouldContain("wartoscSpisu");
        WgNazwy(spisy.GetProperty("filters")).Keys.ShouldBe(["rok"]);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/spisy?rok=2026", owner)).ShouldBe(HttpStatusCode.OK);

        var jpk = await api.GetJsonAsync(JpkLista, owner);
        WgNazwy(jpk.GetProperty("columns")).Keys.ShouldContain("status");
        WgNazwy(jpk.GetProperty("filters")).Keys.ShouldBe(["rok", "rodzaj"], ignoreOrder: true);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/jpk?rok=2026&rodzaj=PKPIR", owner)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Formularz_generowania_jpk_z_warunkami_okresu_i_danymi_podatnika()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();
        var pola = WgNazwy((await api.GetJsonAsync(JpkGenerowanie, owner)).GetProperty("pola"));
        pola["celZlozenia"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ShouldBe(["1", "2", "0"]);
        pola["dataOd"].GetProperty("visibleWhen").GetProperty("operator").GetString().ShouldBe("eq");
        pola["rok"].GetProperty("requiredWhen").GetProperty("operator").GetString().ShouldBe("ne");
        pola["podatnik.kodUrzedu"].GetProperty("pattern").GetString().ShouldBe("^[0-9]{4}$");
        pola["podatnik.nazwisko"].GetProperty("required").GetBoolean().ShouldBeFalse(); // 07c-2: uzupełnia profil firmy (ADR-071)
        pola.ContainsKey("podatnik.kasowyPit").ShouldBeFalse(); // znacznik z ewidencji metody kasowej
        pola.Values.All(p => p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
        WgNazwy((await api.GetJsonAsync(JpkGenerowanie, viewer)).GetProperty("pola")).Values.All(p => !p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
    }

    [Fact]
    public async Task Uklady_nowych_zasobow_sa_dostepne_stosowane_i_odizolowane_miedzy_firmami()
    {
        var (api, owner, _, other, _) = await SetupAsync();
        var klucze = (await api.GetJsonAsync($"{Uklady}/zasoby", owner)).EnumerateArray().Select(z => z.GetProperty("klucz").GetString()).ToList();
        klucze.ShouldContain("kpir.spisy.lista");
        klucze.ShouldContain("kpir.spis.formularz");
        klucze.ShouldContain("kpir.spis.pozycja");
        klucze.ShouldContain("kpir.jpk.lista");
        klucze.ShouldContain("kpir.jpk.generowanie");

        using var utworzony = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.jpk.lista", zakres = "firma", nazwa = "Krótka lista", aktywuj = true,
            uklad = new { wersjaSchematu = 1, kolumny = new object[] { new { klucz = "status", widoczna = true, kolejnosc = 1 }, new { klucz = "dataOd", widoczna = true, kolejnosc = 2 } } },
        }, owner);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created, await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        (await api.GetJsonAsync(JpkLista, owner)).GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Object);
        (await api.GetJsonAsync(JpkLista, other)).GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Null);

        // Pozycja spisu: ukrycie opcjonalnego pola OK, ukrycie wymaganego opisu odrzucone.
        using var ukryte = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.spis.pozycja", zakres = "ja", nazwa = "Bez poza zakładem", aktywuj = true,
            uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "pozaZakladem", widoczne = false } } },
        }, owner);
        ukryte.StatusCode.ShouldBe(HttpStatusCode.Created, await ukryte.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var bezOpisu = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.spis.pozycja", zakres = "ja", nazwa = "Bez opisu", aktywuj = true,
            uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "opis", widoczne = false } } },
        }, owner);
        bezOpisu.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
