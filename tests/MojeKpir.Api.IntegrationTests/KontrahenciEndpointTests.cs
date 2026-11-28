using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class KontrahenciEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static object Dane(string nazwa, string? nip = "5260250274", bool dostawca = true, string kraj = "PL") => new
    {
        rodzaj = nip is null ? "osobaFizycznaNieprowadzacaDzialalnosci" : "firma",
        rodzajIdentyfikatora = nip is null ? "brak" : "nip",
        identyfikator = nip,
        nazwa,
        kraj,
        dostawca,
        odbiorca = !dostawca,
        domyslnyTerminPlatnosciDni = 14,
    };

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

    private static async Task<Guid> CreateAsync(AuthApi api, string token, object body)
    {
        using var r = await api.PostAsync("/api/v1/kontrahenci", body, token);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Authz_walidacja_i_unikalnosc_nip()
    {
        var (api, owner, viewer, other) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kontrahenci", viewer, Dane("X"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kontrahenci", owner, Dane("", "5260250274"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kontrahenci", owner, Dane("ACME", "1234567890"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?q=a", owner)).ShouldBe(HttpStatusCode.BadRequest);

        var id = await CreateAsync(api, owner, Dane("ACME sp. z o.o."));
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kontrahenci", owner, Dane("Duplikat"))).ShouldBe(HttpStatusCode.Conflict);
        // Ten sam NIP w innej firmie jest dozwolony; po archiwizacji w tej samej też.
        await CreateAsync(api, other, Dane("ACME inna firma"));
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        var drugi = await CreateAsync(api, owner, Dane("ACME nowy"));
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/przywroc", owner)).ShouldBe(HttpStatusCode.Conflict);
        drugi.ShouldNotBe(id);
    }

    [Fact]
    public async Task Wyszukiwanie_filtry_sortowanie_kursor_i_izolacja()
    {
        var (api, owner, _, other) = await SetupAsync();
        foreach (var (nazwa, nip, dostawca) in new[]
        {
            ("Żółw Sp. z o.o.", "5260250274", true), ("Alfa", "5252344078", false), ("Beta", "1234563218", true), ("Gamma", null, true),
        })
        {
            await CreateAsync(api, owner, Dane(nazwa, nip, dostawca));
        }

        await CreateAsync(api, other, Dane("Alfa cudza", "7740001454"));

        var wszyscy = await api.GetJsonAsync("/api/v1/kontrahenci?limit=2&sort=nazwa", owner);
        wszyscy.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nazwa").GetString()).ShouldBe(["Alfa", "Beta"]);
        var cursor = wszyscy.GetProperty("nextCursor").GetString()!;
        var dalej = await api.GetJsonAsync($"/api/v1/kontrahenci?limit=2&sort=nazwa&cursor={Uri.EscapeDataString(cursor)}", owner);
        dalej.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nazwa").GetString()).ShouldBe(["Gamma", "Żółw Sp. z o.o."]);
        dalej.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);

        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kontrahenci?sort=nazwa&cursor=bzdura", owner)).ShouldBe(HttpStatusCode.BadRequest);

        var zFraza = await api.GetJsonAsync("/api/v1/kontrahenci?q=ŻÓŁW", owner);
        zFraza.GetProperty("items").GetArrayLength().ShouldBe(1);
        var poNip = await api.GetJsonAsync("/api/v1/kontrahenci?q=525234", owner);
        poNip.GetProperty("items").EnumerateArray().Single().GetProperty("nazwa").GetString().ShouldBe("Alfa");
        var odbiorcy = await api.GetJsonAsync("/api/v1/kontrahenci?oznaczenie=odbiorca", owner);
        odbiorcy.GetProperty("items").GetArrayLength().ShouldBe(1);

        // Izolacja: wyszukiwanie firmy A nie zwraca kontrahentów B.
        var cudzy = await api.GetJsonAsync("/api/v1/kontrahenci?q=cudza", owner);
        cudzy.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Szczegoly_akcje_rachunki_historia_i_archiwizacja()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var id = await CreateAsync(api, owner, Dane("ACME"));

        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", owner, Dane("ACME zmieniony"))).ShouldBe(HttpStatusCode.OK);

        var szczegoly = await api.GetJsonAsync($"/api/v1/kontrahenci/{id}", viewer);
        szczegoly.GetProperty("data").GetProperty("kontrahent").GetProperty("nazwa").GetString().ShouldBe("ACME zmieniony");
        var akcje = szczegoly.GetProperty("_actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("enabled").GetBoolean());
        akcje["edytuj"].ShouldBeFalse(); // Viewer: brak uprawnienia
        (await api.GetJsonAsync($"/api/v1/kontrahenci/{id}", owner)).GetProperty("_actions").EnumerateArray()
            .Single(a => a.GetProperty("id").GetString() == "edytuj").GetProperty("enabled").GetBoolean().ShouldBeTrue();

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/rachunki", owner, new { numer = "PL00" })).ShouldBe(HttpStatusCode.BadRequest);
        using var rachunek = await api.PostAsync($"/api/v1/kontrahenci/{id}/rachunki", new { numer = "PL61 1090 1014 0000 0712 1981 2874" }, owner);
        rachunek.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rachunekId = (await rachunek.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/rachunki", owner, new { numer = "PL61109010140000071219812874" })).ShouldBe(HttpStatusCode.Conflict);
        var po = await api.GetJsonAsync($"/api/v1/kontrahenci/{id}", owner);
        po.GetProperty("data").GetProperty("rachunki").EnumerateArray().Single().GetProperty("numer").GetString().ShouldBe("PL61109010140000071219812874");

        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/kontrahenci/{id}/rachunki/{rachunekId}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/kontrahenci/{id}/rachunki/{rachunekId}", owner)).ShouldBe(HttpStatusCode.NotFound);

        var historia = await api.GetJsonAsync($"/api/v1/kontrahenci/{id}/historia", viewer);
        historia.GetArrayLength().ShouldBeGreaterThanOrEqualTo(2, historia.ToString());

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", owner, Dane("X"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.GetJsonAsync("/api/v1/kontrahenci", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync("/api/v1/kontrahenci?zarchiwizowani=true", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }
}
