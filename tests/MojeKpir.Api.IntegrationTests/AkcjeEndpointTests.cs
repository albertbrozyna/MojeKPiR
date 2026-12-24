using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class AkcjeEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Dostosowania = "/api/v1/akcje/dostosowania";
    private const string Wlasne = "/api/v1/akcje/wlasne";

    private static object Dane(bool ukryta = false, string? etykieta = null, int? kolejnosc = null, string? grupa = null, string? ikona = null,
        string? potwierdzenie = null, string? skrot = null, string? styl = null) =>
        new { ukryta, etykieta, kolejnosc, grupa, ikona, potwierdzenie, skrot, styl };

    private static object Nowe(string zakres, string kod, object dane, string typ = "kontrahent") => new { zakres, typZasobu = typ, kodAkcji = kod, dane };

    private static object Webhook(string kod, string url = "https://hooks.example.com/mojekpir", bool wlaczona = true, string typ = "kontrahent") => new
    {
        typZasobu = typ, kod, etykieta = "Wyślij do systemu", typHandlera = "webhook", konfiguracja = new Dictionary<string, string> { ["url"] = url }, wlaczona,
    };

    private async Task<(AuthApi Api, string Owner, string Accountant, string Viewer, string NoPerms, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, accountant.AccessToken, viewer.AccessToken, none.AccessToken, otherToken);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        r.StatusCode.ShouldBe(expected, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> CreateKontrahentAsync(AuthApi api, string token)
    {
        var dane = new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "5260250274", nazwa = "ACME", kraj = "PL", dostawca = true, odbiorca = false };
        using var r = await api.PostAsync("/api/v1/kontrahenci", dane, token);
        return (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> ActionsAsync(AuthApi api, Guid kontrahent, string token) =>
        (await api.GetJsonAsync($"/api/v1/kontrahenci/{kontrahent}", token)).GetProperty("_actions");

    private static string[] Ids(JsonElement actions) => [.. actions.EnumerateArray().Select(a => a.GetProperty("id").GetString()!)];

    private static JsonElement Action(JsonElement actions, string id) => actions.EnumerateArray().Single(a => a.GetProperty("id").GetString() == id);

    [Fact]
    public async Task Authz_katalog_dostosowania_i_akcje_wlasne()
    {
        var (api, owner, accountant, viewer, none, _) = await SetupAsync();
        var id = Guid.CreateVersion7();

        // Brak tokena.
        foreach (var (m, p) in new[] { (HttpMethod.Get, "/api/v1/akcje/katalog"), (HttpMethod.Get, Dostosowania), (HttpMethod.Post, Dostosowania), (HttpMethod.Put, $"{Dostosowania}/{id}"),
                     (HttpMethod.Delete, $"{Dostosowania}/{id}"), (HttpMethod.Get, Wlasne), (HttpMethod.Post, Wlasne), (HttpMethod.Post, $"{Wlasne}/{id}/uruchom") })
        {
            (await api.StatusOfAsync(m, p, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
        }

        // Członek bez uprawnień.
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/akcje/katalog", none)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, Dostosowania, none)).ShouldBe(HttpStatusCode.Forbidden);

        // Viewer: odczyt katalogu i dostosowań tak; zapis, akcje własne i uruchamianie nie.
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/akcje/katalog", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, Dostosowania, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, viewer, Nowe("ja", "edytuj", Dane(ukryta: true)))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, Wlasne, viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, viewer, Webhook("wlasna.x"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wlasne}/{id}/uruchom", viewer)).ShouldBe(HttpStatusCode.Forbidden);

        // Księgowy: własne preferencje tak, ale nie firmowe ani akcje własne (tylko właściciel).
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, accountant, Nowe("firma", "edytuj", Dane(ukryta: true)))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, Wlasne, accountant)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, accountant, Webhook("wlasna.x"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, accountant, Nowe("ja", "edytuj", Dane(styl: "primary")))).ShouldBe(HttpStatusCode.Created);

        (await api.StatusOfAsync(HttpMethod.Get, Dostosowania, owner)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Katalog_zawiera_akcje_wbudowane_i_wlasne()
    {
        var (api, owner, _, viewer, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, owner, Webhook("wlasna.sync"))).ShouldBe(HttpStatusCode.Created);

        var katalog = await api.GetJsonAsync("/api/v1/akcje/katalog?typZasobu=kontrahent", viewer);

        var typ = katalog.EnumerateArray().Single();
        typ.GetProperty("kod").GetString().ShouldBe("kontrahent");
        var kody = typ.GetProperty("akcje").EnumerateArray().Select(a => a.GetProperty("kod").GetString()).ToArray();
        kody.ShouldBe(["archiwizuj", "dodaj-rachunek", "dodaj-zalacznik", "edytuj", "przywroc", "sprawdz-vies", "sprawdz-wykaz", "wlasna.sync", "zalaczniki"]);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/akcje/katalog?typZasobu=nie-ma", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Walidacja_dostosowania()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("wszyscy", "edytuj", Dane()))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "edytuj", Dane(), "nie-ma"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "nie-ma", Dane()))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "edytuj", Dane(ikona: "<script>")))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "edytuj", Dane(styl: "neon")))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "edytuj", Dane(skrot: "Win+K")))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "edytuj", Dane(kolejnosc: 99999)))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Dostosowania}/{Guid.CreateVersion7()}", owner, Dane())).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dostosowanie_firmy_zmienia_etykiete_ikone_kolejnosc_ukrywa_i_ma_pelny_cykl_crud()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var kontrahent = await CreateKontrahentAsync(api, owner);
        Ids(await ActionsAsync(api, kontrahent, owner)).ShouldBe(["zalaczniki", "dodaj-zalacznik", "edytuj", "archiwizuj", "dodaj-rachunek", "sprawdz-wykaz", "sprawdz-vies"]);

        using var utworzone = await api.PostAsync(Dostosowania, Nowe("firma", "archiwizuj",
            Dane(etykieta: "Do archiwum", kolejnosc: -5, grupa: "Więcej", ikona: "inventory_2", potwierdzenie: "Na pewno zarchiwizować?", skrot: "Ctrl+Shift+A", styl: "danger")), owner);
        var id = (await BodyAsync(utworzone, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "archiwizuj", Dane()))).ShouldBe(HttpStatusCode.Conflict);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "dodaj-rachunek", Dane(ukryta: true)))).ShouldBe(HttpStatusCode.Created);

        var akcje = await ActionsAsync(api, kontrahent, owner);
        Ids(akcje).ShouldBe(["archiwizuj", "zalaczniki", "dodaj-zalacznik", "edytuj", "sprawdz-wykaz", "sprawdz-vies"]); // dodaj-rachunek ukryta; archiwizuj przesunięta na początek
        var archiwizuj = Action(akcje, "archiwizuj");
        archiwizuj.GetProperty("label").GetString().ShouldBe("Do archiwum");
        archiwizuj.GetProperty("icon").GetString().ShouldBe("inventory_2");
        archiwizuj.GetProperty("group").GetString().ShouldBe("Więcej");
        archiwizuj.GetProperty("confirm").GetString().ShouldBe("Na pewno zarchiwizować?");
        archiwizuj.GetProperty("shortcut").GetString().ShouldBe("Ctrl+Shift+A");
        archiwizuj.GetProperty("style").GetString().ShouldBe("danger");
        archiwizuj.GetProperty("enabled").GetBoolean().ShouldBeTrue();
        archiwizuj.GetProperty("href").GetString().ShouldEndWith("/archiwizuj");

        (await api.StatusOfAsync(HttpMethod.Put, $"{Dostosowania}/{id}", owner, Dane(etykieta: "Archiwizuj teraz"))).ShouldBe(HttpStatusCode.OK);
        Action(await ActionsAsync(api, kontrahent, owner), "archiwizuj").GetProperty("label").GetString().ShouldBe("Archiwizuj teraz");

        var lista = await api.GetJsonAsync($"{Dostosowania}?typZasobu=kontrahent", owner);
        lista.GetArrayLength().ShouldBe(2);

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Dostosowania}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Dostosowania}/{id}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Dostosowanie_nigdy_nie_nadaje_uprawnien()
    {
        var (api, owner, _, viewer, _, _) = await SetupAsync();
        var kontrahent = await CreateKontrahentAsync(api, owner);
        // Właściciel „odsłania” edycję i zmienia jej wygląd — Viewer nadal nie ma uprawnienia kontrahenci.edycja.
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "edytuj", Dane(etykieta: "Popraw", styl: "primary", kolejnosc: -1)))).ShouldBe(HttpStatusCode.Created);

        var akcje = await ActionsAsync(api, kontrahent, viewer);

        var edytuj = Action(akcje, "edytuj");
        edytuj.GetProperty("label").GetString().ShouldBe("Popraw");
        edytuj.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        edytuj.GetProperty("disabledReason").GetString().ShouldBe("Brak uprawnienia.");
        Action(akcje, "archiwizuj").GetProperty("enabled").GetBoolean().ShouldBeFalse();
        // Samo serwerowe wywołanie nadal jest odrzucone.
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{kontrahent}/archiwizuj", viewer)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Dostosowanie_osobiste_jest_widoczne_tylko_dla_wlasciciela_i_nadpisuje_firmowe()
    {
        var (api, owner, accountant, _, _, _) = await SetupAsync();
        var kontrahent = await CreateKontrahentAsync(api, owner);
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "edytuj", Dane(etykieta: "Firmowa")))).ShouldBe(HttpStatusCode.Created);
        using var moje = await api.PostAsync(Dostosowania, Nowe("ja", "edytuj", Dane(etykieta: "Moja")), accountant);
        var mojeId = (await BodyAsync(moje, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, accountant, Nowe("ja", "dodaj-rachunek", Dane(ukryta: true)))).ShouldBe(HttpStatusCode.Created);

        var zKsiegowego = await ActionsAsync(api, kontrahent, accountant);
        Action(zKsiegowego, "edytuj").GetProperty("label").GetString().ShouldBe("Moja");
        Ids(zKsiegowego).ShouldNotContain("dodaj-rachunek");

        var zWlasciciela = await ActionsAsync(api, kontrahent, owner);
        Action(zWlasciciela, "edytuj").GetProperty("label").GetString().ShouldBe("Firmowa");
        Ids(zWlasciciela).ShouldContain("dodaj-rachunek");

        // Cudzych osobistych dostosowań nie widać na liście i nie można ich zmienić ani usunąć (404, nie 403).
        (await api.GetJsonAsync(Dostosowania, owner)).EnumerateArray().Select(d => d.GetProperty("zakres").GetString()).ShouldBe(["firma"]);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Dostosowania}/{mojeId}", owner, Dane(ukryta: true))).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Dostosowania}/{mojeId}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Ksiegowy_nie_moze_zmienic_ani_usunac_dostosowania_firmy()
    {
        var (api, owner, accountant, _, _, _) = await SetupAsync();
        using var r = await api.PostAsync(Dostosowania, Nowe("firma", "edytuj", Dane(etykieta: "Firmowa")), owner);
        var id = (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Put, $"{Dostosowania}/{id}", accountant, Dane(ukryta: true))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Dostosowania}/{id}", accountant)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Akcja_wlasna_walidacja_allowlista_i_ochrona_sekretu()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();

        foreach (var url in new[] { "http://hooks.example.com/x", "https://127.0.0.1/x", "https://169.254.169.254/x", "https://localhost/x", "https://user:p@hooks.example.com/x", "nie-url" })
        {
            (await api.StatusOfAsync(HttpMethod.Post, Wlasne, owner, Webhook("wlasna.zly", url))).ShouldBe(HttpStatusCode.BadRequest, url);
        }

        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, owner, Webhook("wlasna.obcy", "https://obcy.example.org/x"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, owner, Webhook("bez-prefiksu"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, owner, Webhook("wlasna.x", typ: "nie-ma"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, owner, new { typZasobu = "kontrahent", kod = "wlasna.x", etykieta = "X", typHandlera = "nieznany" })).ShouldBe(HttpStatusCode.BadRequest);

        using var r = await api.PostAsync(Wlasne, Webhook("wlasna.sync"), owner);
        r.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var utworzona = await BodyAsync(r, HttpStatusCode.Created);
        utworzona.GetProperty("sekret").GetString()!.ShouldStartWith("whsec_");
        var id = utworzona.GetProperty("akcja").GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, Wlasne, owner, Webhook("wlasna.sync"))).ShouldBe(HttpStatusCode.Conflict);

        // Odczyt nigdy nie zwraca sekretu.
        var odczyt = await api.GetJsonAsync($"{Wlasne}/{id}", owner);
        odczyt.TryGetProperty("sekret", out _).ShouldBeFalse();
        odczyt.GetProperty("maSekret").GetBoolean().ShouldBeTrue();
        (await api.GetJsonAsync(Wlasne, owner)).EnumerateArray().Single().TryGetProperty("sekret", out _).ShouldBeFalse();

        // Zmiana adresu na niedozwolony host jest odrzucona; kodu i typu zasobu zmienić nie można.
        (await api.StatusOfAsync(HttpMethod.Put, $"{Wlasne}/{id}", owner, Webhook("wlasna.sync", "https://obcy.example.org/x"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Wlasne}/{id}", owner, Webhook("wlasna.inny"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Wlasne}/{id}", owner, Webhook("wlasna.sync", "https://hooks.example.com/v2"))).ShouldBe(HttpStatusCode.OK);

        using var rotacja = await api.PostAsync($"{Wlasne}/{id}/rotacja-sekretu", null, owner);
        var nowy = (await BodyAsync(rotacja, HttpStatusCode.OK)).GetProperty("sekret").GetString();
        nowy.ShouldNotBe(utworzona.GetProperty("sekret").GetString());

        // Sekret nie wyciekł do logów.
        factory.LogSink.Texts.ShouldAllBe(t => !t.Contains(nowy!, StringComparison.Ordinal));

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Wlasne}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wlasne}/{id}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Akcja_wlasna_jest_w_actions_z_filtrem_uprawnien_i_uruchamia_podpisany_webhook_przez_outbox()
    {
        factory.Webhooks.Reset();
        var (api, owner, accountant, viewer, _, _) = await SetupAsync();
        var kontrahent = await CreateKontrahentAsync(api, owner);
        using var r = await api.PostAsync(Wlasne, Webhook("wlasna.sync"), owner);
        var utworzona = await BodyAsync(r, HttpStatusCode.Created);
        var sekret = utworzona.GetProperty("sekret").GetString()!;
        var akcjaId = utworzona.GetProperty("akcja").GetProperty("id").GetGuid();

        // Widoczność: właściciel i księgowy mogą uruchamiać, viewer widzi wyłączoną.
        var akcjeWlasciciela = await ActionsAsync(api, kontrahent, owner);
        var wlasna = Action(akcjeWlasciciela, "wlasna.sync");
        wlasna.GetProperty("enabled").GetBoolean().ShouldBeTrue();
        wlasna.GetProperty("method").GetString().ShouldBe("POST");
        wlasna.GetProperty("href").GetString().ShouldBe($"/api/v1/akcje/wlasne/{akcjaId}/uruchom?zasobId={kontrahent}");
        Action(await ActionsAsync(api, kontrahent, viewer), "wlasna.sync").GetProperty("enabled").GetBoolean().ShouldBeFalse();

        // Własną akcję można też dostosować (ukryć/ostylować) — kod pochodzi z katalogu.
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "wlasna.sync", Dane(ikona: "send", styl: "primary")))).ShouldBe(HttpStatusCode.Created);
        Action(await ActionsAsync(api, kontrahent, owner), "wlasna.sync").GetProperty("icon").GetString().ShouldBe("send");

        // Uruchomienie: 202, a webhook wychodzi dopiero po przetworzeniu outboxa.
        using var run = await api.PostAsync($"{Wlasne}/{akcjaId}/uruchom?zasobId={kontrahent}", null, accountant);
        var wywolanieId = (await BodyAsync(run, HttpStatusCode.Accepted)).GetProperty("wywolanieId").GetGuid();
        factory.Webhooks.Sent.ShouldBeEmpty();
        await factory.DrainOutboxAsync();

        var sent = factory.Webhooks.Sent.Single();
        sent.Url.ToString().ShouldBe("https://hooks.example.com/mojekpir");
        sent.Headers["X-MojeKpir-Delivery"].ShouldBe(wywolanieId.ToString());
        var oczekiwany = "v1=" + Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(sekret), Encoding.UTF8.GetBytes(sent.Headers["X-MojeKpir-Timestamp"] + "." + sent.Body)));
        sent.Headers["X-MojeKpir-Signature"].ShouldBe(oczekiwany);
        using var body = JsonDocument.Parse(sent.Body);
        body.RootElement.GetProperty("action").GetString().ShouldBe("wlasna.sync");
        body.RootElement.GetProperty("resourceId").GetString().ShouldBe(kontrahent.ToString());
        sent.Body.ShouldNotContain(sekret, Case.Sensitive);

        // Audyt: zlecenie (komenda) i wykonanie (outbox).
        var audyt = await api.GetJsonAsync("/api/v1/audyt?akcja=akcje.wlasna_wykonana", owner);
        audyt.GetProperty("items").EnumerateArray().Any(e => e.GetProperty("outcome").GetString() == "Success").ShouldBeTrue();
    }

    [Fact]
    public async Task Blad_trwaly_webhooka_nie_jest_ponawiany_a_przejsciowy_tak()
    {
        factory.Webhooks.Reset();
        var (api, owner, _, _, _, _) = await SetupAsync();
        using var r = await api.PostAsync(Wlasne, Webhook("wlasna.sync"), owner);
        var akcjaId = (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("akcja").GetProperty("id").GetGuid();

        factory.Webhooks.StatusCode = 400;
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wlasne}/{akcjaId}/uruchom", owner)).ShouldBe(HttpStatusCode.Accepted);
        await factory.DrainOutboxAsync();
        factory.Webhooks.Sent.Count.ShouldBe(1);
        var audyt = await api.GetJsonAsync("/api/v1/audyt?akcja=akcje.wlasna_wykonana", owner);
        audyt.GetProperty("items").EnumerateArray().Any(e => e.GetProperty("outcome").GetString() == "Failure" && e.GetProperty("outcomeCode").GetString() == "akcje.webhook_http_400").ShouldBeTrue();

        factory.Webhooks.Reset();
        factory.Webhooks.StatusCode = 503;
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wlasne}/{akcjaId}/uruchom", owner)).ShouldBe(HttpStatusCode.Accepted);
        await factory.DrainOutboxAsync();
        factory.Webhooks.Sent.Count.ShouldBe(1); // jedna próba; kolejne dopiero po backoffie
    }

    [Fact]
    public async Task Wylaczona_akcja_wlasna_nie_uruchamia_sie_i_nie_wystepuje_w_actions()
    {
        factory.Webhooks.Reset();
        var (api, owner, _, _, _, _) = await SetupAsync();
        var kontrahent = await CreateKontrahentAsync(api, owner);
        using var r = await api.PostAsync(Wlasne, Webhook("wlasna.sync", wlaczona: false), owner);
        var akcjaId = (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("akcja").GetProperty("id").GetGuid();

        Ids(await ActionsAsync(api, kontrahent, owner)).ShouldNotContain("wlasna.sync");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Wlasne}/{akcjaId}/uruchom", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        await factory.DrainOutboxAsync();
        factory.Webhooks.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task Usuniecie_akcji_wlasnej_usuwa_jej_dostosowania()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        using var r = await api.PostAsync(Wlasne, Webhook("wlasna.sync"), owner);
        var akcjaId = (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("akcja").GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, Dostosowania, owner, Nowe("firma", "wlasna.sync", Dane(styl: "primary")))).ShouldBe(HttpStatusCode.Created);

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Wlasne}/{akcjaId}", owner)).ShouldBe(HttpStatusCode.NoContent);

        (await api.GetJsonAsync($"{Dostosowania}?typZasobu=kontrahent", owner)).GetArrayLength().ShouldBe(0);
    }
}
