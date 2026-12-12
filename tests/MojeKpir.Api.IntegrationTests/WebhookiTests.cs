using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Application.Webhooki;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

public sealed class WebhookiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Baza = "/api/v1/webhooki";
    private const string Adres = "https://hooks.example.com/mojekpir";

    private static object Dane(string nazwa = "ERP", string url = Adres, string[]? typy = null, bool aktywna = true) =>
        new { nazwa, url, typyZdarzen = typy ?? ["kontrahenci.created.v1"], aktywna };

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

    private static async Task<(Guid Id, string Sekret)> CreateAsync(AuthApi api, string token, object? dane = null)
    {
        using var r = await api.PostAsync(Baza, dane ?? Dane(), token);
        var json = await BodyAsync(r, HttpStatusCode.Created);
        return (json.GetProperty("subskrypcja").GetProperty("id").GetGuid(), json.GetProperty("sekret").GetString()!);
    }

    private static async Task CreateKontrahentAsync(AuthApi api, string token, string nip = "5260250274")
    {
        var dane = new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = nip, nazwa = "ACME", kraj = "PL", dostawca = true, odbiorca = false };
        using var r = await api.PostAsync("/api/v1/kontrahenci", dane, token);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    private static async Task<JsonElement[]> DostawyAsync(AuthApi api, Guid id, string token, string query = "") =>
        [.. (await api.GetJsonAsync($"{Baza}/{id}/dostawy{query}", token)).EnumerateArray()];

    /// <summary>Wymusza natychmiastowy termin kolejnej próby (zamiast przesuwać zegar, który unieważniłby tokeny).</summary>
    private async Task ForceRetryDueAsync()
    {
        await using var c = new NpgsqlConnection(factory.OwnerConnectionString);
        await c.OpenAsync(TestContext.Current.CancellationToken);
        await using var cmd = new NpgsqlCommand("UPDATE outbox_messages SET next_attempt_at = '2000-01-01' WHERE processed_at IS NULL AND dead_lettered_at IS NULL", c);
        await cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_obcy_tenant()
    {
        var (api, owner, accountant, viewer, none, other) = await SetupAsync();
        var (id, _) = await CreateAsync(api, owner);
        var dostawa = Guid.CreateVersion7();
        var wszystkie = new (HttpMethod, string)[]
        {
            (HttpMethod.Get, Baza), (HttpMethod.Get, $"{Baza}/typy-zdarzen"), (HttpMethod.Get, $"{Baza}/{id}"), (HttpMethod.Post, Baza), (HttpMethod.Put, $"{Baza}/{id}"),
            (HttpMethod.Delete, $"{Baza}/{id}"), (HttpMethod.Post, $"{Baza}/{id}/rotacja-sekretu"), (HttpMethod.Post, $"{Baza}/{id}/ping"), (HttpMethod.Get, $"{Baza}/{id}/dostawy"),
            (HttpMethod.Post, $"{Baza}/{id}/dostawy/{dostawa}/ponow"),
        };

        foreach (var (m, p) in wszystkie)
        {
            object? body = m == HttpMethod.Put || (m == HttpMethod.Post && p == Baza) ? Dane() : null;
            (await api.StatusOfAsync(m, p, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
            (await api.StatusOfAsync(m, p, none, body)).ShouldBe(HttpStatusCode.Forbidden, $"{m} {p} (bez uprawnień)");
        }

        // Viewer i księgowy: odczyt tak; zarządzanie (uprawnienie tylko dla właściciela) nie.
        foreach (var token in new[] { viewer, accountant })
        {
            (await api.StatusOfAsync(HttpMethod.Get, Baza, token)).ShouldBe(HttpStatusCode.OK);
            (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}/dostawy", token)).ShouldBe(HttpStatusCode.OK);
            (await api.StatusOfAsync(HttpMethod.Post, Baza, token, Dane())).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Put, $"{Baza}/{id}", token, Dane())).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{id}", token)).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/rotacja-sekretu", token)).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/ping", token)).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/dostawy/{dostawa}/ponow", token)).ShouldBe(HttpStatusCode.Forbidden);
        }

        // Obcy tenant nie widzi cudzej subskrypcji (404, nie 403) i nie może jej zmienić.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Baza}/{id}", other, Dane())).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/rotacja-sekretu", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/ping", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}/dostawy", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync(Baza, other)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Walidacja_adresu_nazwy_i_typow_zdarzen()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();

        // Składnia (400).
        foreach (var dane in new[]
                 {
                     Dane(nazwa: ""), Dane(url: ""), Dane(url: "to-nie-url"), Dane(typy: []), Dane(typy: ["zle"]), Dane(typy: ["kontrahenci.created"]),
                     Dane(nazwa: new string('x', 81)), Dane(typy: [new string('a', 120) + ".v1"]),
                 })
        {
            (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, dane)).ShouldBe(HttpStatusCode.BadRequest, JsonSerializer.Serialize(dane));
        }

        // Polityka adresu (SSRF/allowlista): http, IP, host lokalny, port, userinfo → 400; host spoza allowlisty → 422.
        foreach (var url in new[] { "http://hooks.example.com/x", "https://127.0.0.1/x", "https://localhost/x", "https://hooks.example.com:8443/x", "https://u:p@hooks.example.com/x", "https://169.254.169.254/" })
        {
            (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(url: url))).ShouldBe(HttpStatusCode.BadRequest, url);
        }

        (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(url: "https://obcy.example.org/x"))).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Typ spoza katalogu (nieistniejący i wewnętrzny) → 400.
        (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(typy: ["nie.istnieje.v1"]))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(typy: ["identity.account-registered.v1"]))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(typy: ["webhooki.delivery-requested.v1"]))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(typy: ["akcje.custom-invoked.v1"]))).ShouldBe(HttpStatusCode.BadRequest);

        // Zmiana też waliduje; nieistniejąca subskrypcja → 404.
        var (id, _) = await CreateAsync(api, owner);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Baza}/{id}", owner, Dane(url: "https://obcy.example.org/x"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Baza}/{Guid.CreateVersion7()}", owner, Dane())).ShouldBe(HttpStatusCode.NotFound);

        // Filtry listy dostaw.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}/dostawy?status=nieznany", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}/dostawy?limit=0", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}/dostawy?limit=201", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Happy_path_crud_sekret_raz_rotacja_i_katalog()
    {
        var (api, owner, _, viewer, _, _) = await SetupAsync();

        using var r = await api.PostAsync(Baza, Dane(typy: ["kontrahenci.created.v1", "kontrahenci.changed.v1"]), owner);
        r.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var utworzona = await BodyAsync(r, HttpStatusCode.Created);
        var id = utworzona.GetProperty("subskrypcja").GetProperty("id").GetGuid();
        var sekret = utworzona.GetProperty("sekret").GetString()!;
        sekret.ShouldStartWith("whsec_");

        // Sekret nie wraca w odczytach, w liście ani w dzienniku audytu.
        var odczyt = await api.GetJsonAsync($"{Baza}/{id}", owner);
        odczyt.GetProperty("nazwa").GetString().ShouldBe("ERP");
        odczyt.GetProperty("typyZdarzen").EnumerateArray().Select(t => t.GetString()).ShouldBe(["kontrahenci.changed.v1", "kontrahenci.created.v1"]);
        odczyt.ToString().ShouldNotContain(sekret, Case.Sensitive);
        (await api.GetJsonAsync(Baza, viewer)).ToString().ShouldNotContain(sekret, Case.Sensitive);
        (await api.GetJsonAsync("/api/v1/audyt?akcja=webhooki", owner)).ToString().ShouldNotContain(sekret, Case.Sensitive);

        // Katalog typów zawiera kontrakty publiczne, bez wewnętrznych.
        var katalog = (await api.GetJsonAsync($"{Baza}/typy-zdarzen", viewer)).EnumerateArray().Select(t => t.GetString()!).ToList();
        katalog.ShouldContain("kontrahenci.created.v1");
        katalog.ShouldNotContain(t => t.StartsWith("identity.", StringComparison.Ordinal) || t.StartsWith("webhooki.", StringComparison.Ordinal) || t.StartsWith("akcje.", StringComparison.Ordinal));

        // Zmiana (wyłączenie) i rotacja sekretu.
        using var put = await api.SendAsync(HttpMethod.Put, $"{Baza}/{id}", Dane(nazwa: "ERP v2", aktywna: false), owner);
        var zmieniona = await BodyAsync(put, HttpStatusCode.OK);
        zmieniona.GetProperty("nazwa").GetString().ShouldBe("ERP v2");
        zmieniona.GetProperty("aktywna").GetBoolean().ShouldBeFalse();
        using var rot = await api.PostAsync($"{Baza}/{id}/rotacja-sekretu", null, owner);
        rot.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var nowySekret = (await BodyAsync(rot, HttpStatusCode.OK)).GetProperty("sekret").GetString()!;
        nowySekret.ShouldNotBe(sekret);

        // Usunięcie.
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{id}", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync(Baza, owner)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Zdarzenie_jest_dostarczane_przez_outbox_z_podpisem_i_oknem_powtorzen()
    {
        factory.Webhooks.Reset();
        var (api, owner, _, _, _, other) = await SetupAsync();
        var (id, sekret) = await CreateAsync(api, owner);
        var (idObcy, _) = await CreateAsync(api, other, Dane(nazwa: "obcy"));
        var (idWylaczony, _) = await CreateAsync(api, owner, Dane(nazwa: "wyłączony", aktywna: false));
        var (idInnyTyp, _) = await CreateAsync(api, owner, Dane(nazwa: "inny typ", typy: ["kontrahenci.archived.v1"]));
        await factory.DrainOutboxAsync();
        factory.Webhooks.Reset();

        await CreateKontrahentAsync(api, owner);
        factory.Webhooks.Sent.ShouldBeEmpty(); // dostawa dopiero po przetworzeniu outboxa
        await factory.DrainOutboxAsync();

        var sent = factory.Webhooks.Sent.Single();
        sent.Url.ToString().ShouldBe(Adres);
        var teraz = factory.TimeProvider.GetUtcNow();
        WebhookSignature.Verify(sekret, sent.Headers["X-MojeKpir-Timestamp"], sent.Body, sent.Headers["X-MojeKpir-Signature"], teraz, TimeSpan.FromMinutes(5)).ShouldBeTrue();
        WebhookSignature.Verify("zly-sekret", sent.Headers["X-MojeKpir-Timestamp"], sent.Body, sent.Headers["X-MojeKpir-Signature"], teraz, TimeSpan.FromMinutes(5)).ShouldBeFalse();
        WebhookSignature.Verify(sekret, sent.Headers["X-MojeKpir-Timestamp"], sent.Body, sent.Headers["X-MojeKpir-Signature"], teraz.AddMinutes(10), TimeSpan.FromMinutes(5)).ShouldBeFalse();
        sent.Headers["X-MojeKpir-Event"].ShouldBe("kontrahenci.created.v1");
        using var koperta = JsonDocument.Parse(sent.Body);
        koperta.RootElement.GetProperty("type").GetString().ShouldBe("kontrahenci.created.v1");
        koperta.RootElement.GetProperty("id").GetGuid().ToString().ShouldBe(sent.Headers["X-MojeKpir-Delivery"]);
        koperta.RootElement.GetProperty("data").GetProperty("tenantId").GetGuid().ShouldBe(koperta.RootElement.GetProperty("tenantId").GetGuid());
        sent.Body.ShouldNotContain(sekret, Case.Sensitive);

        var dostawy = await DostawyAsync(api, id, owner);
        var d = dostawy.Single();
        d.GetProperty("status").GetString().ShouldBe("Dostarczona");
        d.GetProperty("proby").GetInt32().ShouldBe(1);
        d.GetProperty("kodHttp").GetInt32().ShouldBe(200);
        d.GetProperty("typZdarzenia").GetString().ShouldBe("kontrahenci.created.v1");
        d.ToString().ShouldNotContain("ladunek", Case.Insensitive);

        // Izolacja i filtry: wyłączona/inna subskrypcja i obcy tenant nic nie dostały.
        (await DostawyAsync(api, idWylaczony, owner)).ShouldBeEmpty();
        (await DostawyAsync(api, idInnyTyp, owner)).ShouldBeEmpty();
        (await DostawyAsync(api, idObcy, other)).ShouldBeEmpty();
        (await DostawyAsync(api, id, owner, "?status=Martwa")).ShouldBeEmpty();
        (await DostawyAsync(api, id, owner, "?status=dostarczona")).Length.ShouldBe(1);
    }

    [Fact]
    public async Task Blad_przejsciowy_jest_ponawiany_z_backoffem_potem_dead_letter_i_reczne_ponowienie()
    {
        factory.Webhooks.Reset();
        var (api, owner, _, _, _, _) = await SetupAsync();
        var (id, _) = await CreateAsync(api, owner);
        await factory.DrainOutboxAsync();
        factory.Webhooks.Reset();
        factory.Webhooks.StatusCode = 503;

        await CreateKontrahentAsync(api, owner);
        await factory.DrainOutboxAsync();
        factory.Webhooks.Sent.Count.ShouldBe(1);
        var d = (await DostawyAsync(api, id, owner)).Single();
        d.GetProperty("status").GetString().ShouldBe("Ponawianie");
        d.GetProperty("proby").GetInt32().ShouldBe(1);
        d.GetProperty("kodHttp").GetInt32().ShouldBe(503);

        // Backoff: bez upływu czasu kolejna próba się nie odbywa.
        await factory.DrainOutboxAsync();
        factory.Webhooks.Sent.Count.ShouldBe(1);

        // Kolejne próby aż do wyczerpania limitu (domyślnie 6) → dead-letter widoczny w API.
        for (var i = 0; i < 10; i++)
        {
            await ForceRetryDueAsync();
            await factory.DrainOutboxAsync();
        }

        factory.Webhooks.Sent.Count.ShouldBe(6);
        d = (await DostawyAsync(api, id, owner)).Single();
        d.GetProperty("status").GetString().ShouldBe("Martwa");
        d.GetProperty("proby").GetInt32().ShouldBe(6);
        var dostawaId = d.GetProperty("id").GetGuid();

        // Ręczne ponowienie po naprawie odbiorcy.
        factory.Webhooks.StatusCode = 200;
        using var ponow = await api.PostAsync($"{Baza}/{id}/dostawy/{dostawaId}/ponow", null, owner);
        (await BodyAsync(ponow, HttpStatusCode.Accepted)).GetProperty("status").GetString().ShouldBe("Oczekuje");
        await factory.DrainOutboxAsync();
        factory.Webhooks.Sent.Count.ShouldBe(7);
        factory.Webhooks.Sent.Last().Headers["X-MojeKpir-Delivery"].ShouldBe(dostawaId.ToString()); // ten sam identyfikator = deduplikacja po stronie odbiorcy
        d = (await DostawyAsync(api, id, owner)).Single();
        d.GetProperty("status").GetString().ShouldBe("Dostarczona");

        // Dostarczonej dostawy nie można ponowić.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/dostawy/{dostawaId}/ponow", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/dostawy/{Guid.CreateVersion7()}/ponow", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Blad_trwaly_4xx_nie_jest_ponawiany()
    {
        factory.Webhooks.Reset();
        var (api, owner, _, _, _, _) = await SetupAsync();
        var (id, _) = await CreateAsync(api, owner);
        await factory.DrainOutboxAsync();
        factory.Webhooks.Reset();
        factory.Webhooks.StatusCode = 410;

        await CreateKontrahentAsync(api, owner);
        await factory.DrainOutboxAsync();
        await ForceRetryDueAsync();
        await factory.DrainOutboxAsync();

        factory.Webhooks.Sent.Count.ShouldBe(1);
        var d = (await DostawyAsync(api, id, owner)).Single();
        d.GetProperty("status").GetString().ShouldBe("Niepowodzenie");
        d.GetProperty("kodHttp").GetInt32().ShouldBe(410);
    }

    [Fact]
    public async Task Test_ping_wysyla_podpisane_zdarzenie_zapisuje_dziennik_i_ma_limit()
    {
        factory.Webhooks.Reset();
        var (api, owner, _, _, _, _) = await SetupAsync();
        var (id, sekret) = await CreateAsync(api, owner);

        using var ok = await api.PostAsync($"{Baza}/{id}/ping", null, owner);
        var wynik = await BodyAsync(ok, HttpStatusCode.OK);
        wynik.GetProperty("status").GetString().ShouldBe("Dostarczona");
        wynik.GetProperty("test").GetBoolean().ShouldBeTrue();
        wynik.GetProperty("typZdarzenia").GetString().ShouldBe("webhooki.ping.v1");
        var sent = factory.Webhooks.Sent.Single();
        WebhookSignature.Verify(sekret, sent.Headers["X-MojeKpir-Timestamp"], sent.Body, sent.Headers["X-MojeKpir-Signature"], factory.TimeProvider.GetUtcNow(), TimeSpan.FromMinutes(5)).ShouldBeTrue();
        sent.Headers["X-MojeKpir-Event"].ShouldBe("webhooki.ping.v1");

        // Niepowodzenie odbiorcy: wynik w dzienniku, bez ponowień przez outbox.
        factory.Webhooks.StatusCode = 500;
        using var zle = await api.PostAsync($"{Baza}/{id}/ping", null, owner);
        (await BodyAsync(zle, HttpStatusCode.OK)).GetProperty("status").GetString().ShouldBe("Niepowodzenie");
        await factory.DrainOutboxAsync();
        factory.Webhooks.Sent.Count.ShouldBe(2);
        (await DostawyAsync(api, id, owner)).Length.ShouldBe(2);

        // Limit: 5 pingów na minutę na firmę.
        factory.Webhooks.StatusCode = 200;
        for (var i = 0; i < 3; i++)
        {
            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/ping", owner)).ShouldBe(HttpStatusCode.OK);
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/ping", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Test-pingu nie ponawia się.
        var pingId = (await DostawyAsync(api, id, owner))[0].GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/{id}/dostawy/{pingId}/ponow", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Limit_subskrypcji_na_firme_i_usuniecie_czysci_dziennik()
    {
        factory.Webhooks.Reset();
        var (api, owner, _, _, _, _) = await SetupAsync();
        var opcje = new WebhookiOptions();
        var pierwsza = Guid.Empty;
        for (var i = 0; i < opcje.MaksSubskrypcji; i++)
        {
            var (id, _) = await CreateAsync(api, owner, Dane(nazwa: $"hook {i}"));
            pierwsza = i == 0 ? id : pierwsza;
        }

        (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(nazwa: "ponad limit"))).ShouldBe(HttpStatusCode.UnprocessableEntity);

        using var ping = await api.PostAsync($"{Baza}/{pierwsza}/ping", null, owner);
        ping.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/{pierwsza}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/{pierwsza}/dostawy", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, Baza, owner, Dane(nazwa: "po usunięciu"))).ShouldBe(HttpStatusCode.Created);
    }
}
