using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

/// <summary>Zapisy kluczem API (ADR-058): allowlista zapisów, uprawnienia klucza, kanał „ApiKey” w audycie, izolacja tenantów.</summary>
public sealed class ApiKeyWriteTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly int[] Dni1 = [1];
    private static readonly object Kontrahent = new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Klient agenta", kraj = "PL", dostawca = false, odbiorca = true };

    private static async Task<(string Id, string Key)> CreateKeyAsync(AuthApi api, string token, params string[] permissions)
    {
        using var create = await api.PostAsync("/api/v1/klucze-api", new { nazwa = "Agent", uprawnienia = permissions.ToList(), dniWaznosci = 30 }, token);
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return (json.GetProperty("klucz").GetProperty("id").GetString()!, json.GetProperty("sekret").GetString()!);
    }

    private static async Task<HttpResponseMessage> WithKeyAsync(AuthApi api, HttpMethod method, string path, string key, object? body = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("ApiKey", key);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Zapis_kluczem_bez_uprawnienia_403_a_z_uprawnieniem_dziala_i_audyt_ma_kanal_apikey()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        var (_, readOnly) = await CreateKeyAsync(api, token, "kontrahenci.odczyt");
        var (keyId, writer) = await CreateKeyAsync(api, token, "kontrahenci.edycja", "kontrahenci.odczyt");

        using var denied = await WithKeyAsync(api, HttpMethod.Post, "/api/v1/kontrahenci", readOnly, Kontrahent);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await denied.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.brak_uprawnienia");

        using var created = await WithKeyAsync(api, HttpMethod.Post, "/api/v1/kontrahenci", writer, Kontrahent);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        var audit = await api.GetJsonAsync($"/api/v1/audyt?akcja=UtworzKontrahenta&idZasobu={id}", token);
        var entry = audit.GetProperty("items").EnumerateArray().Single();
        entry.GetProperty("actorType").GetString().ShouldBe("ApiKey");
        entry.GetProperty("actorId").GetString().ShouldBe(keyId);
    }

    [Fact]
    public async Task Operacje_wykluczone_z_allowlisty_daja_klucz_api_niedozwolony_mimo_uprawnien_klucza()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        var (_, key) = await CreateKeyAsync(api, token, "akcje.dostosowanie", "backup.utworz", "backup.przywroc", "rodo.anonimizuj", "webhooki.zarzadzanie", "klucze-api.zarzadzaj", "zalaczniki.retencja");

        var forbidden = new (HttpMethod Method, string Path)[]
        {
            (HttpMethod.Post, "/api/v1/akcje/wlasne"),
            (HttpMethod.Post, $"/api/v1/akcje/wlasne/{Guid.CreateVersion7()}/rotacja-sekretu"),
            (HttpMethod.Post, "/api/v1/kopie-zapasowe"),
            (HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc"),
            (HttpMethod.Post, $"/api/v1/rodo/kontrahenci/{Guid.CreateVersion7()}/anonimizuj"),
            (HttpMethod.Post, "/api/v1/rodo/usuniecie-firmy"),
            (HttpMethod.Post, "/api/v1/klucze-api"),
            (HttpMethod.Put, $"/api/v1/zalaczniki/{Guid.CreateVersion7()}/retencja"),
        };
        foreach (var (method, path) in forbidden)
        {
            using var response = await WithKeyAsync(api, method, path, key, new { });
            response.StatusCode.ShouldBeOneOf([HttpStatusCode.Forbidden, HttpStatusCode.BadRequest, HttpStatusCode.UnsupportedMediaType], path);
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.klucz_api_niedozwolony", path);
            }
        }
    }

    [Fact]
    public async Task Zapisy_kluczem_na_dozwolonych_obszarach_dzialaja_a_obcy_tenant_daje_404()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        using var foreign = await api.PostAsync("/api/v1/kontrahenci", Kontrahent, otherToken);
        var foreignId = (await foreign.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var (_, key) = await CreateKeyAsync(api, token, "kontrahenci.edycja", "kontrahenci.odczyt", "kalendarz.zarzadzanie", "kalendarz.odczyt", "pola-wlasne.zarzadzanie", "pola-wlasne.odczyt", "numeracja.odczyt");

        using var termin = await WithKeyAsync(api, HttpMethod.Post, "/api/v1/kalendarz/terminy", key,
            new { tytul = "Termin agenta", data = "2026-03-10", czestotliwosc = "Brak", interwal = 1, przesuniecie = "Brak", przypomnijDniWczesniej = Dni1, aktywny = true });
        termin.StatusCode.ShouldBe(HttpStatusCode.Created, await termin.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var serie = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/serie-numeracji", key);
        using var typy = await WithKeyAsync(api, HttpMethod.Get, "/api/v1/pola-wlasne/typy", key);
        serie.StatusCode.ShouldBe(HttpStatusCode.OK);
        typy.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var foreignGet = await WithKeyAsync(api, HttpMethod.Get, $"/api/v1/kontrahenci/{foreignId}", key);
        using var foreignPut = await WithKeyAsync(api, HttpMethod.Put, $"/api/v1/kontrahenci/{foreignId}", key, Kontrahent);
        using var foreignArchive = await WithKeyAsync(api, HttpMethod.Post, $"/api/v1/kontrahenci/{foreignId}/archiwizuj", key);
        foreignGet.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreignPut.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        foreignArchive.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }
}
