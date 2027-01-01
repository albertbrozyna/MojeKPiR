#pragma warning disable CA1861 // testy: jednorazowe tablice w treściach żądań
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Ekrany załączników: metadane list, karta z akcjami, filtr kwarantanny, stronicowanie i uprawnienia do typów właścicieli.</summary>
public sealed class ZalacznikiEkranyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/zalaczniki";

    private async Task<(AuthApi Api, string Email, string Owner, Guid TenantId, Guid Kontrahent)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var email = AuthApi.NewEmail();
        var tokens = await api.RegisterAndLoginAsync(email);
        var (tenantId, owner) = await api.CreateFirmAsync(tokens.AccessToken);
        return (api, email, owner, tenantId, await ZalacznikiTestData.CreateKontrahentAsync(api, owner, "ACME"));
    }

    private static async Task<Guid> DodajAsync(AuthApi api, string token, Guid kontrahent, byte ziarno, string nazwa) =>
        (await ZalacznikiTestData.UploadAsync(api, token, kontrahent, ZalacznikiTestData.Pdf(900, ziarno), nazwa)).GetProperty("id").GetGuid();

    private async Task<string> CzlonekAsync(AuthApi api, string owner, Guid tenantId, params string[] uprawnienia)
    {
        var czlonek = await api.AddMemberWithoutPermissionsAsync(factory, owner, tenantId);
        using var rola = await api.PostAsync("/api/v1/role", new { nazwa = "Rola " + Guid.CreateVersion7(), uprawnienia }, owner);
        rola.StatusCode.ShouldBe(HttpStatusCode.Created);
        var rolaId = (await rola.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rolaId}", owner)).ShouldBe(HttpStatusCode.NoContent);
        return await api.SwitchAsync((await api.LoginAsync(czlonek.Email)).AccessToken, tenantId);
    }

    private static JsonElement Akcja(JsonElement karta, string id) =>
        karta.GetProperty("_actions").EnumerateArray().Single(a => a.GetProperty("id").GetString() == id);

    private static List<string?> Opcje(JsonElement pola, string nazwa) =>
        [.. pola.EnumerateArray().Single(p => p.GetProperty("name").GetString() == nazwa).GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString())];

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_obcy_tenant()
    {
        var (api, _, owner, tenantId, kontrahent) = await SetupAsync();
        var id = await DodajAsync(api, owner, kontrahent, 1, "a.pdf");
        string[] adresy = [$"{Url}/metadane-listy", $"{Url}/retencja/kandydaci/metadane-listy", $"{Url}/{id}/karta"];
        var bezZalacznikow = await CzlonekAsync(api, owner, tenantId, "kontrahenci.odczyt");
        foreach (var adres in adresy)
        {
            (await api.StatusOfAsync(HttpMethod.Get, adres, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, adres);
            (await api.StatusOfAsync(HttpMethod.Get, adres, bezZalacznikow)).ShouldBe(HttpStatusCode.Forbidden, adres);
        }

        // Uprawnienie do załączników bez uprawnienia do właściciela nie wystarcza.
        var bezKontrahentow = await CzlonekAsync(api, owner, tenantId, "zalaczniki.odczyt");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/karta", bezKontrahentow)).ShouldBe(HttpStatusCode.Forbidden);

        var obcy = await api.RegisterAndLoginAsync();
        var (_, obcyToken) = await api.CreateFirmAsync(obcy.AccessToken, "Inna");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/karta", obcyToken)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Guid.CreateVersion7()}/karta", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Metadane_listy_maja_tylko_typy_wlascicieli_dostepne_dla_uzytkownika()
    {
        var (api, _, owner, tenantId, _) = await SetupAsync();
        var pelne = await api.GetJsonAsync($"{Url}/metadane-listy", owner);
        Opcje(pelne.GetProperty("filters"), "wlascicielTyp").ShouldContain("kontrahent");
        Opcje(pelne.GetProperty("filters"), "wlascicielTyp").ShouldContain("firma");
        Opcje(pelne.GetProperty("filters"), "typTresci").ShouldContain("application/pdf");

        var czlonek = await CzlonekAsync(api, owner, tenantId, "zalaczniki.odczyt", "kontrahenci.odczyt");
        Opcje((await api.GetJsonAsync($"{Url}/metadane-listy", czlonek)).GetProperty("filters"), "wlascicielTyp").ShouldBe(["kontrahent"]);
        (await api.GetJsonAsync($"{Url}/retencja/kandydaci/metadane-listy", owner)).GetProperty("columns").GetArrayLength().ShouldBeGreaterThan(2);
    }

    [Fact]
    public async Task Karta_opisuje_wlasciciela_i_blokuje_akcje_wedlug_stanu_i_uprawnien()
    {
        var (api, _, owner, tenantId, kontrahent) = await SetupAsync();
        var id = await DodajAsync(api, owner, kontrahent, 1, "umowa.pdf");

        var karta = await api.GetJsonAsync($"{Url}/{id}/karta", owner);
        var dane = karta.GetProperty("data");
        dane.GetProperty("wlascicielSciezka").GetString().ShouldBe($"/kontrahenci/{kontrahent}");
        dane.GetProperty("wlascicielEtykieta").GetString()!.ShouldContain("ACME");
        dane.GetProperty("zalacznik").GetProperty("wersje").GetArrayLength().ShouldBe(1);
        dane.GetProperty("dozwoloneTypy").EnumerateArray().Select(t => t.GetString()).ShouldContain("application/pdf");
        foreach (var akcja in new[] { "pobierz", "edytuj", "nowa-wersja", "skanuj", "retencja", "usun" })
        {
            Akcja(karta, akcja).GetProperty("enabled").GetBoolean().ShouldBeTrue(akcja);
        }

        // Uprawnienia załączników bez prawa zapisu kontrahenta: akcje zmieniające są zablokowane.
        var czlonek = await CzlonekAsync(api, owner, tenantId, "zalaczniki.odczyt", "zalaczniki.dodaj", "zalaczniki.usun", "kontrahenci.odczyt");
        var ograniczona = await api.GetJsonAsync($"{Url}/{id}/karta", czlonek);
        Akcja(ograniczona, "pobierz").GetProperty("enabled").GetBoolean().ShouldBeTrue();
        Akcja(ograniczona, "edytuj").GetProperty("enabled").GetBoolean().ShouldBeFalse();
        Akcja(ograniczona, "usun").GetProperty("enabled").GetBoolean().ShouldBeFalse();

        // Trwająca retencja blokuje usunięcie, a usunięty plik można przywrócić.
        var dzis = DateOnly.FromDateTime(factory.TimeProvider.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var drugi = await DodajAsync(api, owner, kontrahent, 2, "drugi.pdf");
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{drugi}/retencja", owner, new { retencjaDo = dzis })).ShouldBe(HttpStatusCode.OK);
        Akcja(await api.GetJsonAsync($"{Url}/{drugi}/karta", owner), "usun").GetProperty("enabled").GetBoolean().ShouldBeFalse();
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        var usunieta = await api.GetJsonAsync($"{Url}/{id}/karta", owner);
        Akcja(usunieta, "przywroc").GetProperty("enabled").GetBoolean().ShouldBeTrue();
        Akcja(usunieta, "edytuj").GetProperty("enabled").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Lista_przyjmuje_kursor_pod_nazwa_cursor_uzywana_przez_liste_dynamiczna()
    {
        var (api, _, owner, _, kontrahent) = await SetupAsync();
        for (byte i = 1; i <= 3; i++)
        {
            await DodajAsync(api, owner, kontrahent, i, $"plik{i}.pdf");
        }

        var pierwsza = await api.GetJsonAsync($"{Url}?limit=2", owner);
        var kursor = Uri.EscapeDataString(pierwsza.GetProperty("nextCursor").GetString()!);
        var druga = await api.GetJsonAsync($"{Url}?limit=2&cursor={kursor}", owner);
        var idy = pierwsza.GetProperty("items").EnumerateArray().Concat(druga.GetProperty("items").EnumerateArray()).Select(z => z.GetProperty("id").GetGuid()).ToList();
        idy.Count.ShouldBe(3);
        idy.Distinct().Count().ShouldBe(3);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?cursor=zly", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.GetJsonAsync($"{Url}?kwarantanna=true", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Kandydaci_nie_ujawniaja_plikow_wlascicieli_bez_uprawnienia_odczytu()
    {
        var (api, email, owner, tenantId, kontrahent) = await SetupAsync();
        var id = await DodajAsync(api, owner, kontrahent, 1, "poufna-umowa.pdf");
        var dzis = DateOnly.FromDateTime(factory.TimeProvider.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}/retencja", owner, new { retencjaDo = dzis })).ShouldBe(HttpStatusCode.OK);

        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        owner = await api.SwitchAsync((await api.LoginAsync(email)).AccessToken, tenantId);
        var bezKontrahentow = await CzlonekAsync(api, owner, tenantId, "zalaczniki.odczyt", "zalaczniki.usun");
        (await api.GetJsonAsync($"{Url}/retencja/kandydaci", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}/retencja/kandydaci", bezKontrahentow)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }
}
