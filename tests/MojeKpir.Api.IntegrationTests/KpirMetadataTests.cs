using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07a-1b: metadane formularza i listy księgi KPiR generowane z wzoru (dane <c>kpir.wzor</c>), układy interfejsu <c>kpir.*</c>.</summary>
public sealed class KpirMetadataTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Formularz = "/api/v1/kpir/metadane-formularza";
    private const string Lista = "/api/v1/kpir/metadane-listy";
    private const string Uklady = "/api/v1/uklady";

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

    private static List<string> Nazwy(JsonElement tablica, string wlasciwosc = "name") => [.. tablica.EnumerateArray().Select(p => p.GetProperty(wlasciwosc).GetString()!)];

    [Fact]
    public async Task Authz_brak_tokena_brak_firmy_i_odczyt_dla_podgladu()
    {
        var (api, owner, viewer, _, bezFirmy) = await SetupAsync();
        foreach (var adres in new[] { $"{Formularz}?naDzien=2026-03-01", $"{Lista}?naDzien=2026-03-01" })
        {
            (await api.StatusOfAsync(HttpMethod.Get, adres, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
            (await api.StatusOfAsync(HttpMethod.Get, adres, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Get, adres, viewer)).ShouldBe(HttpStatusCode.OK);
            (await api.StatusOfAsync(HttpMethod.Get, adres, owner)).ShouldBe(HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Walidacja_data_poza_zakresem_i_wzor_nieobowiazujacy()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Get, $"{Formularz}?naDzien=1999-12-31", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Lista}?naDzien=2201-01-01", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Formularz}?naDzien=nie-data", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Formularz_pola_z_wzoru_bez_pol_wyliczanych_i_z_ograniczeniami_domeny()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();
        var meta = await api.GetJsonAsync($"{Formularz}?naDzien=2026-03-05", owner);
        meta.GetProperty("wersjaWzoru").GetString().ShouldNotBeNullOrEmpty();
        var pola = meta.GetProperty("pola");
        var nazwy = Nazwy(pola);

        nazwy.ShouldContain("dataZdarzenia");
        nazwy.ShouldContain("zbiorczy");
        nazwy.ShouldContain("teksty.numer_dowodu");
        nazwy.ShouldContain("teksty.opis_zdarzenia");
        nazwy.ShouldContain("kwoty.przychod_sprzedaz");
        nazwy.ShouldContain("kodKrajuIdentyfikatora");
        nazwy.ShouldNotContain("kwoty.przychod_razem");
        nazwy.ShouldNotContain("kwoty.wydatki_razem");
        nazwy.ShouldNotContain("teksty.lp");
        nazwy.ShouldBeUnique();

        var wgNazwy = pola.EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
        wgNazwy["dataZdarzenia"].GetProperty("required").GetBoolean().ShouldBeTrue();
        wgNazwy["teksty.opis_zdarzenia"].GetProperty("required").GetBoolean().ShouldBeTrue();
        wgNazwy["teksty.opis_zdarzenia"].GetProperty("maxLength").GetInt32().ShouldBe(1000);
        wgNazwy["teksty.numer_ksef"].GetProperty("maxLength").GetInt32().ShouldBe(64);
        wgNazwy["teksty.kontrahent_nazwa"].GetProperty("visibleWhen").GetProperty("field").GetString().ShouldBe("zbiorczy");
        wgNazwy["kwoty.przychod_sprzedaz"].GetProperty("type").GetString().ShouldBe("money");
        wgNazwy["dataZdarzenia"].GetProperty("label").GetString().ShouldBe("Data zdarzenia gospodarczego");
        wgNazwy["teksty.numer_dowodu"].GetProperty("section").GetString().ShouldBe("Oznaczenie dowodu księgowego");

        // Dowód wewnętrzny: podstawa ze słownika reguł i dane wymagane dla podróży służbowej.
        wgNazwy["podstawaDowoduWewnetrznego"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ShouldContain("podroz_sluzbowa");
        var cel = wgNazwy["daneDowoduWewnetrznego.cel_podrozy"];
        cel.GetProperty("label").GetString().ShouldBe("Cel podróży");
        cel.GetProperty("requiredWhen").GetProperty("values").EnumerateArray().Select(v => v.GetString()).ShouldBe(["podroz_sluzbowa"]);

        pola.EnumerateArray().All(p => p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
        (await api.GetJsonAsync($"{Formularz}?naDzien=2026-03-05", viewer)).GetProperty("pola").EnumerateArray()
            .All(p => !p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
    }

    [Fact]
    public async Task Formularz_poprawny_wg_metadanych_jest_przyjmowany_przez_api()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var pola = Nazwy((await api.GetJsonAsync($"{Formularz}?naDzien=2026-03-05", owner)).GetProperty("pola"));
        pola.ShouldContain("teksty.numer_dowodu");

        using var utworzony = await api.PostAsync("/api/v1/kpir/wpisy", new
        {
            dataZdarzenia = "2026-03-05",
            zbiorczy = false,
            teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 1/2026", ["opis_zdarzenia"] = "Sprzedaż usług" },
            kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = "100.00" },
        }, owner);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created, await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Lista_kolumny_z_wzoru_filtry_jak_parametry_zapytania_bez_sortowania()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var meta = await api.GetJsonAsync($"{Lista}?naDzien=2026-03-05", owner);
        var lista = meta.GetProperty("lista");
        var kolumny = Nazwy(lista.GetProperty("columns"));

        kolumny[0].ShouldBe("lp");
        kolumny.ShouldContain("dataZdarzenia");
        kolumny.ShouldContain("teksty.numer_dowodu");
        kolumny.ShouldContain("kwoty.przychod_razem");
        kolumny.ShouldContain("status");
        kolumny.ShouldBeUnique();
        lista.GetProperty("sorts").GetArrayLength().ShouldBe(0);
        lista.GetProperty("columns").EnumerateArray().All(c => !c.GetProperty("sortable").GetBoolean()).ShouldBeTrue();

        var filtry = Nazwy(lista.GetProperty("filters"));
        filtry.ShouldBe(["rok", "miesiac", "status", "q"]);
        foreach (var filtr in filtry.Where(f => f != "rok"))
        {
            var wartosc = filtr switch { "rok" => "2026", "miesiac" => "3", "status" => "Roboczy", _ => "dowod" };
            (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kpir/wpisy?rok=2026&{filtr}={wartosc}", owner)).ShouldBe(HttpStatusCode.OK, filtr);
        }
    }

    [Fact]
    public async Task Uklad_listy_i_formularza_jest_zwracany_w_metadanych_i_odizolowany_miedzy_firmami()
    {
        var (api, owner, _, other, _) = await SetupAsync();

        var zasoby = await api.GetJsonAsync($"{Uklady}/zasoby", owner);
        var klucze = zasoby.EnumerateArray().Select(z => z.GetProperty("klucz").GetString()).ToList();
        klucze.ShouldContain("kpir.lista");
        klucze.ShouldContain("kpir.formularz");

        // Układ firmowy listy: tylko trzy kolumny.
        using var utworzony = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.lista",
            zakres = "firma",
            nazwa = "Skrócona księga",
            aktywuj = true,
            uklad = new
            {
                wersjaSchematu = 1,
                kolumny = new object[]
                {
                    new { klucz = "lp", widoczna = true, kolejnosc = 1 },
                    new { klucz = "dataZdarzenia", widoczna = true, kolejnosc = 2 },
                    new { klucz = "kwoty.przychod_razem", widoczna = true, kolejnosc = 3, etykieta = "Przychód" },
                },
            },
        }, owner);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created, await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var meta = await api.GetJsonAsync($"{Lista}?naDzien=2026-03-05", owner);
        var uklad = meta.GetProperty("lista").GetProperty("uklad");
        uklad.ValueKind.ShouldBe(JsonValueKind.Object);
        Nazwy(uklad.GetProperty("uklad").GetProperty("kolumny"), "klucz").Take(3).ShouldBe(["lp", "dataZdarzenia", "kwoty.przychod_razem"]);

        // Obca firma nie widzi układu ani nie może go ustawić na zasobie bez uprawnień (własny układ — tak, ale osobny).
        var obca = await api.GetJsonAsync($"{Lista}?naDzien=2026-03-05", other);
        obca.GetProperty("lista").GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Null);

        // Układ z nieznaną kolumną jest odrzucany.
        using var zly = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.lista", zakres = "ja", nazwa = "Zły", aktywuj = true,
            uklad = new { wersjaSchematu = 1, kolumny = new object[] { new { klucz = "kwoty.nie_ma" } } },
        }, owner);
        zly.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        // Układ formularza: ukrycie opcjonalnego pola OK, ukrycie wymaganej daty odrzucone.
        using var ukryte = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.formularz", zakres = "ja", nazwa = "Bez uwag", aktywuj = true,
            uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "teksty.uwagi", widoczne = false } } },
        }, owner);
        ukryte.StatusCode.ShouldBe(HttpStatusCode.Created, await ukryte.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var ukryjDate = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.formularz", zakres = "ja", nazwa = "Bez daty", aktywuj = true,
            uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "dataZdarzenia", widoczne = false } } },
        }, owner);
        ukryjDate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Etykiety_akcji_zapisu_sa_tlumaczone_wg_jezyka_zadania()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        using var utworzony = await api.PostAsync("/api/v1/kpir/wpisy", new
        {
            dataZdarzenia = "2026-03-05",
            zbiorczy = false,
            teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 1/2026", ["opis_zdarzenia"] = "Sprzedaż usług" },
            kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = "100.00" },
        }, owner);
        var id = (await utworzony.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        async Task<List<string>> EtykietyAsync(string jezyk)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/v1/kpir/wpisy/{id}", UriKind.Relative));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner);
            request.Headers.AcceptLanguage.ParseAdd(jezyk);
            using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
            return [.. body.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("label").GetString()!)];
        }

        (await EtykietyAsync("pl")).ShouldBe(["Edytuj", "Usuń z bufora", "Zaksięguj"]);
        (await EtykietyAsync("en")).ShouldBe(["Edit", "Remove from buffer", "Post"]);
    }
}
