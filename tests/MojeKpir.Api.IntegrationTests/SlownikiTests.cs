using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Słowniki własne (ADR-068): authz, walidacja, pozycje (dezaktywacja zamiast usuwania, kolejność), tłumaczenia, typ pola własnego „slownik”, metadane.</summary>
public sealed class SlownikiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/slowniki";

    private static readonly string[] Niepelna = ["it", "handel"];
    private static readonly string[] Powtorzona = ["it", "it", "handel"];
    private static readonly string[] Nowa = ["budowa", "handel", "it"];

    private static object Slownik(string kod, string nazwa = "Branże", object? tlumaczenia = null, string? opis = null) =>
        new { kod, nazwa, nazwaTlumaczenia = tlumaczenia, opis };

    private static object Pozycja(string kod, string etykieta, object? tlumaczenia = null, string? kolor = null, string? wartosc = null) =>
        new { kod, etykieta, etykietaTlumaczenia = tlumaczenia, kolor, wartosc };

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage r, HttpStatusCode status)
    {
        r.StatusCode.ShouldBe(status, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> CreateAsync(AuthApi api, string token, object body)
    {
        using var r = await api.PostAsync(Url, body, token);
        return (await ReadAsync(r, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> SendJsonAsync(AuthApi api, HttpMethod method, string path, string token, object body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var r = await api.SendAsync(method, path, body, token);
        return await ReadAsync(r, expected);
    }

    private static async Task<JsonElement> PozycjeAsync(AuthApi api, string token, string kod, string? jezyk = null, string query = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{Url}/{kod}/pozycje{query}", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (jezyk is not null)
        {
            request.Headers.AcceptLanguage.ParseAdd(jezyk);
        }

        using var r = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        return await ReadAsync(r, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Authz_walidacja_i_unikalnosc_kodu()
    {
        var (api, owner, viewer, other) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, Url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Url, string.Empty, Slownik("branze"))).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/branze/pozycje", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, Url, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Url, viewer, Slownik("branze"))).ShouldBe(HttpStatusCode.Forbidden);

        foreach (var zle in new[]
        {
            Slownik(""), Slownik("Ma Spacje"), Slownik("-zly"), Slownik("branze", nazwa: ""), Slownik(new string('a', 65)),
            Slownik("branze", tlumaczenia: new Dictionary<string, string> { ["!!"] = "x" }), Slownik("branze", opis: new string('x', 1001)),
        })
        {
            (await api.StatusOfAsync(HttpMethod.Post, Url, owner, zle)).ShouldBe(HttpStatusCode.BadRequest);
        }

        var id = await CreateAsync(api, owner, Slownik("Branze"));
        var duplikat = await ReadAsync(await api.PostAsync(Url, Slownik("branze", "Inna"), owner), HttpStatusCode.Conflict);
        duplikat.GetProperty("code").GetString().ShouldBe("slownik.kod_zajety");

        // Ten sam kod w innej firmie jest dozwolony; obca firma nie widzi słownika.
        await CreateAsync(api, other, Slownik("branze"));
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}", viewer, new { nazwa = "X" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje", viewer, Pozycja("it", "IT"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/nieznany/pozycje", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Czlonek_bez_uprawnien_nie_ma_dostepu_do_zadnego_endpointu_slownikow()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var id = await CreateAsync(api, token, Slownik("rodzaje"));
        var bez = (await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId)).AccessToken;

        foreach (var sciezka in new[]
        {
            Url, $"{Url}/{id}", $"{Url}/{id}/historia", $"{Url}/rodzaje/pozycje", $"{Url}/metadane-formularza", $"{Url}/metadane-listy",
        })
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, bez)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }

        foreach (var (metoda, sciezka, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, Url, Slownik("x")), (HttpMethod.Put, $"{Url}/{id}", new { nazwa = "x" }), (HttpMethod.Post, $"{Url}/{id}/dezaktywuj", null),
            (HttpMethod.Post, $"{Url}/{id}/aktywuj", null), (HttpMethod.Post, $"{Url}/{id}/pozycje", Pozycja("a", "A")), (HttpMethod.Put, $"{Url}/{id}/pozycje/a", new { etykieta = "A" }),
            (HttpMethod.Post, $"{Url}/{id}/pozycje/a/dezaktywuj", null), (HttpMethod.Post, $"{Url}/{id}/pozycje/a/aktywuj", null), (HttpMethod.Put, $"{Url}/{id}/kolejnosc", new { kody = Niepelna }),
        })
        {
            (await api.StatusOfAsync(metoda, sciezka, bez, body)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }
    }

    [Fact]
    public async Task Pozycje_dezaktywacja_kolejnosc_i_tlumaczenia()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var id = await CreateAsync(api, owner, Slownik("branze", "Branże", new Dictionary<string, string> { ["en"] = "Industries" }, "Branże klientów"));

        await SendJsonAsync(api, HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("it", "Informatyka", new Dictionary<string, string> { ["en"] = "IT" }, "#00AAFF"));
        await SendJsonAsync(api, HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("handel", "Handel"));
        var dto = await SendJsonAsync(api, HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("budowa", "Budownictwo", wartosc: "41"));
        dto.GetProperty("pozycje").EnumerateArray().Select(p => p.GetProperty("kod").GetString()).ShouldBe(["it", "handel", "budowa"]);
        dto.GetProperty("pozycje")[0].GetProperty("kolor").GetString().ShouldBe("#00aaff");

        // Walidacja pozycji: duplikat (także po normalizacji), zły kolor, pusta etykieta, nieznana pozycja.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("IT", "Inne"))).ShouldBe(HttpStatusCode.Conflict);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("x", "X", kolor: "red"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("x", ""))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/pozycje/brak", owner, new { etykieta = "X" })).ShouldBe(HttpStatusCode.NotFound);

        // Zmiana pozycji i kolejności (lista musi być kompletna).
        await SendJsonAsync(api, HttpMethod.Put, $"{Url}/{id}/pozycje/handel", owner, new { etykieta = "Handel detaliczny", etykietaTlumaczenia = new Dictionary<string, string> { ["en"] = "Retail" } });
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/kolejnosc", owner, new { kody = Niepelna })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/kolejnosc", owner, new { kody = Powtorzona })).ShouldBe(HttpStatusCode.BadRequest);
        await SendJsonAsync(api, HttpMethod.Put, $"{Url}/{id}/kolejnosc", owner, new { kody = Nowa });

        // Dezaktywacja zamiast usuwania: pozycja znika z listy wyboru, ale zostaje w słowniku i można ją przywrócić.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje/it/dezaktywuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje/it/dezaktywuj", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        var aktywne = await PozycjeAsync(api, viewer, "branze");
        aktywne.EnumerateArray().Select(p => p.GetProperty("kod").GetString()).ShouldBe(["budowa", "handel"]);
        var wszystkie = await PozycjeAsync(api, viewer, "branze", query: "?wszystkie=true");
        wszystkie.EnumerateArray().Select(p => p.GetProperty("kod").GetString()).ShouldBe(["budowa", "handel", "it"]);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje/it/aktywuj", owner)).ShouldBe(HttpStatusCode.NoContent);

        // Etykiety wg Accept-Language z fallbackiem do tekstu domyślnego.
        var en = await PozycjeAsync(api, viewer, "BRANZE", "en");
        en.EnumerateArray().Select(p => p.GetProperty("etykieta").GetString()).ShouldBe(["Budownictwo", "Retail", "IT"]);
        var pl = await PozycjeAsync(api, viewer, "branze", "pl");
        pl.EnumerateArray().Select(p => p.GetProperty("etykieta").GetString()).ShouldBe(["Budownictwo", "Handel detaliczny", "Informatyka"]);

        // Szczegóły z akcjami; dezaktywowany słownik nie daje pozycji do wyboru.
        var szczegoly = await api.GetJsonAsync($"{Url}/{id}", owner);
        szczegoly.GetProperty("data").GetProperty("nazwaTlumaczenia").GetProperty("en").GetString().ShouldBe("Industries");
        szczegoly.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("dezaktywuj");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/dezaktywuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await PozycjeAsync(api, viewer, "branze")).GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync($"{Url}?aktywne=false", owner)).GetProperty("items").EnumerateArray().Select(s => s.GetProperty("kod").GetString()).ShouldContain("branze");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/aktywuj", owner)).ShouldBe(HttpStatusCode.NoContent);

        var historia = await api.GetJsonAsync($"{Url}/{id}/historia", owner);
        historia.GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Pole_wlasne_typu_slownik_przyjmuje_tylko_aktywne_pozycje()
    {
        var (api, owner, _, _) = await SetupAsync();
        var id = await CreateAsync(api, owner, Slownik("segmenty", "Segmenty"));
        await SendJsonAsync(api, HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("mala", "Mała firma"));
        await SendJsonAsync(api, HttpMethod.Post, $"{Url}/{id}/pozycje", owner, Pozycja("duza", "Duża firma"));

        const string Definicje = "/api/v1/pola-wlasne/definicje";
        object Def(object? opcje) => new { typEncji = "kontrahent", klucz = "segment", etykieta = "Segment", typ = "slownik", opcje, przeszukiwalne = true };
        (await api.StatusOfAsync(HttpMethod.Post, Definicje, owner, Def(null))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Definicje, owner, Def(new { slownik = "Zły Kod" }))).ShouldBe(HttpStatusCode.BadRequest);
        using (var created = await api.PostAsync(Definicje, Def(new { slownik = "segmenty" }), owner))
        {
            await ReadAsync(created, HttpStatusCode.Created);
        }

        object Kontrahent(string nazwa, string segment) => new
        {
            rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa, kraj = "PL", dostawca = true, odbiorca = false,
            polaWlasne = new { segment },
        };

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kontrahenci", owner, Kontrahent("Zły", "nieznana"))).ShouldBe(HttpStatusCode.BadRequest);
        var k = await ReadAsync(await api.PostAsync("/api/v1/kontrahenci", Kontrahent("Dobry", "MALA"), owner), HttpStatusCode.Created);
        k.GetProperty("polaWlasne").GetProperty("segment").GetString().ShouldBe("mala");

        // Dezaktywowana pozycja nie przyjmuje nowych wartości; filtr po wartości działa.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje/duza/dezaktywuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kontrahenci", owner, Kontrahent("Duży", "duza"))).ShouldBe(HttpStatusCode.BadRequest);
        var lista = await api.GetJsonAsync("/api/v1/kontrahenci?polaWlasne.segment=mala", owner);
        lista.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nazwa").GetString()).ShouldBe(["Dobry"]);

        // Metadane formularza kontrahenta: typ UI „slownik” ze źródłem = kod słownika (SPA pobiera opcje z /slowniki/{kod}/pozycje).
        var meta = await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", owner);
        var pole = meta.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "polaWlasne.segment");
        pole.GetProperty("type").GetString().ShouldBe("slownik");
        pole.GetProperty("lookupSource").GetString().ShouldBe("segmenty");
    }

    [Fact]
    public async Task Metadane_formularza_i_listy_z_ukladem()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var id = await CreateAsync(api, owner, Slownik("statusy", "Statusy"));

        var nowy = await api.GetJsonAsync($"{Url}/metadane-formularza", owner);
        var pola = nowy.GetProperty("pola").EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
        pola.Keys.ShouldBe(["kod", "nazwa", "opis", "aktywny"], ignoreOrder: true);
        pola["kod"].GetProperty("editable").GetBoolean().ShouldBeTrue();
        pola["kod"].GetProperty("label").GetString().ShouldBe("Kod");

        var istniejacy = await api.GetJsonAsync($"{Url}/metadane-formularza?id={id}", owner);
        istniejacy.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "kod").GetProperty("editable").GetBoolean().ShouldBeFalse();
        var podglad = await api.GetJsonAsync($"{Url}/metadane-formularza?id={id}", viewer);
        podglad.GetProperty("pola").EnumerateArray().ShouldAllBe(p => !p.GetProperty("editable").GetBoolean());
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/metadane-formularza?id={Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);

        var lista = await api.GetJsonAsync($"{Url}/metadane-listy", owner);
        lista.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ShouldContain("nazwaWyswietlana");

        // Zasoby edytora układu są zarejestrowane (ADR-062).
        var zasoby = await api.GetJsonAsync("/api/v1/uklady/zasoby", owner);
        zasoby.EnumerateArray().Select(z => z.GetProperty("klucz").GetString()).ShouldContain("slownik.formularz");
    }
}
