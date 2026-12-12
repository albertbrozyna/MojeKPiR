using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class BackupRestoreTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/kopie-zapasowe";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    private async Task<(AuthApi Api, string Owner, Guid TenantId, string Viewer, Tokens OwnerLogin)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(login.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        return (api, token, tenantId, viewer.AccessToken, login);
    }

    private async Task RunJobsAsync()
    {
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var bledy = factory.LogSink.Events.Where(e => e.Exception is not null).Select(e => e.Exception!.ToString()).Distinct().ToList();
        if (bledy.Count > 0 && Environment.GetEnvironmentVariable("BACKUP_TEST_DEBUG") == "1")
        {
            Console.Error.WriteLine("BACKUPERR " + string.Join("\n---\n", bledy.Take(3)));
        }
    }

    private static async Task<Guid> CreateBackupAsync(AuthApi api, string token, string haslo = Haslo)
    {
        using var response = await api.PostAsync(Url, new { haslo }, token);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    private static async Task<byte[]> DownloadAsync(AuthApi api, string token, Guid id)
    {
        using var response = await api.SendAsync(HttpMethod.Get, $"{Url}/{id}/plik", null, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("X-Content-SHA256").Single().Length.ShouldBe(64);
        return await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    private async Task<Guid> RestoreAsync(AuthApi api, string token, byte[] archiwum, string haslo = Haslo)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(haslo), "haslo");
        var plik = new ByteArrayContent(archiwum);
        plik.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(plik, "plik", "kopia.mkbk");
        using var response = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/przywroc", form, token);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        await RunJobsAsync();
        return id;
    }

    private static async Task<(AuthApi Api, string Token)> NowaFirmaAsync(AuthApi api, Tokens login)
    {
        var (_, token) = await api.CreateFirmAsync(login.AccessToken, "Firma docelowa");
        return (api, token);
    }

    [Fact]
    public async Task Round_trip_dane_zalaczniki_i_lancuch_audytu_trafiaja_do_nowej_firmy()
    {
        var (api, owner, tenantA, _, login) = await SetupAsync();
        var kontrahent = await ZalacznikiTestData.CreateKontrahentAsync(api, owner, "Round Trip Sp. z o.o.");
        var pdf = ZalacznikiTestData.Pdf(4096, 3);
        await ZalacznikiTestData.UploadAsync(api, owner, kontrahent, pdf);

        var backup = await CreateBackupAsync(api, owner);
        await RunJobsAsync();
        var stan = await api.GetJsonAsync($"{Url}/{backup}", owner);
        stan.GetProperty("status").GetString().ShouldBe("Gotowy", stan.ToString());
        stan.GetProperty("wiersze").GetProperty("kontrahenci").GetInt64().ShouldBe(1);
        var archiwum = await DownloadAsync(api, owner, backup);

        // Archiwum nie zawiera jawnych danych (zaszyfrowane) ani nagłówka ZIP.
        archiwum.AsSpan(0, 4).SequenceEqual("MKBK"u8).ShouldBeTrue();
        System.Text.Encoding.UTF8.GetString(archiwum).ShouldNotContain("Round Trip");

        var (_, tokenB) = await NowaFirmaAsync(api, login);
        var restore = await RestoreAsync(api, tokenB, archiwum);
        var wynik = await api.GetJsonAsync($"{Url}/przywrocenia/{restore}", tokenB);
        wynik.GetProperty("status").GetString().ShouldBe("Gotowy", wynik.ToString());
        wynik.GetProperty("lancuchAudytuZweryfikowany").GetBoolean().ShouldBeTrue();
        wynik.GetProperty("zrodloTenantId").GetGuid().ShouldBe(tenantA);

        var lista = await api.GetJsonAsync("/api/v1/kontrahenci", tokenB);
        var przywrocony = lista.GetProperty("items").EnumerateArray().Single(k => k.GetProperty("nazwa").GetString() == "Round Trip Sp. z o.o.");
        var nowyId = przywrocony.GetProperty("id").GetGuid();
        nowyId.ShouldNotBe(kontrahent);

        var zalaczniki = await api.GetJsonAsync($"/api/v1/zalaczniki?wlascicielTyp=kontrahent&wlascicielId={nowyId}", tokenB);
        var zalacznik = zalaczniki.GetProperty("items").EnumerateArray().Single();
        using var tresc = await api.SendAsync(HttpMethod.Get, $"/api/v1/zalaczniki/{zalacznik.GetProperty("id").GetGuid()}/tresc", null, tokenB);
        tresc.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await tresc.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)).ShouldBe(pdf);

        // Firma źródłowa pozostaje nietknięta.
        var zrodlo = await api.GetJsonAsync("/api/v1/kontrahenci", owner);
        zrodlo.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid().ShouldBe(kontrahent);
    }

    [Fact]
    public async Task Wykrywanie_naruszen_zle_haslo_zmieniony_bajt_i_niepusta_firma()
    {
        var (api, owner, _, _, login) = await SetupAsync();
        await ZalacznikiTestData.CreateKontrahentAsync(api, owner, "Tamper");
        var backup = await CreateBackupAsync(api, owner);
        await RunJobsAsync();
        var archiwum = await DownloadAsync(api, owner, backup);

        var (_, tokenB) = await NowaFirmaAsync(api, login);
        var zleHaslo = await RestoreAsync(api, tokenB, archiwum, "zupelnie-inne-haslo-123");
        (await api.GetJsonAsync($"{Url}/przywrocenia/{zleHaslo}", tokenB)).GetProperty("blad").GetString().ShouldBe("backup.zle_haslo_lub_uszkodzone");

        var zmienione = (byte[])archiwum.Clone();
        zmienione[zmienione.Length / 2] ^= 0x55;
        var uszkodzone = await RestoreAsync(api, tokenB, zmienione);
        (await api.GetJsonAsync($"{Url}/przywrocenia/{uszkodzone}", tokenB)).GetProperty("status").GetString().ShouldBe("Blad");

        var obciete = await RestoreAsync(api, tokenB, archiwum[..(archiwum.Length - 40)]);
        (await api.GetJsonAsync($"{Url}/przywrocenia/{obciete}", tokenB)).GetProperty("status").GetString().ShouldBe("Blad");
        (await api.GetJsonAsync("/api/v1/kontrahenci", tokenB)).GetProperty("items").GetArrayLength().ShouldBe(0);

        // Poprawny restore, a potem drugi do tej samej (już niepustej) firmy.
        var dobry = await RestoreAsync(api, tokenB, archiwum);
        (await api.GetJsonAsync($"{Url}/przywrocenia/{dobry}", tokenB)).GetProperty("status").GetString().ShouldBe("Gotowy");
        var drugi = await RestoreAsync(api, tokenB, archiwum);
        (await api.GetJsonAsync($"{Url}/przywrocenia/{drugi}", tokenB)).GetProperty("blad").GetString().ShouldBe("backup.tenant_niepusty");
        (await api.GetJsonAsync("/api/v1/kontrahenci", tokenB)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_walidacja()
    {
        var (api, owner, _, viewer, _) = await SetupAsync();
        var backup = await CreateBackupAsync(api, owner);

        foreach (var (method, path) in new[]
        {
            (HttpMethod.Get, Url), (HttpMethod.Get, $"{Url}/{backup}"), (HttpMethod.Get, $"{Url}/{backup}/plik"), (HttpMethod.Get, $"{Url}/przywrocenia/{backup}"),
        })
        {
            (await api.StatusOfAsync(method, path, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
            (await api.StatusOfAsync(method, path, viewer)).ShouldBe(HttpStatusCode.Forbidden);
        }

        (await api.StatusOfAsync(HttpMethod.Post, Url, string.Empty, new { haslo = Haslo })).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Url, viewer, new { haslo = Haslo })).ShouldBe(HttpStatusCode.Forbidden);
        using var form = new MultipartFormDataContent { { new StringContent(Haslo), "haslo" } };
        (await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/przywroc", form, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var form2 = new MultipartFormDataContent { { new StringContent(Haslo), "haslo" } };
        (await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/przywroc", form2, viewer)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        // Walidacja: za krótkie hasło, brak pliku.
        using var krotkie = await api.PostAsync(Url, new { haslo = "krotkie" }, owner);
        krotkie.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var bezPliku = new MultipartFormDataContent { { new StringContent(Haslo), "haslo" } };
        (await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Url}/przywroc", bezPliku, owner)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Pobranie_pliku_jest_jednorazowe_wymaga_step_up_i_obca_firma_nie_widzi_kopii()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var backup = await CreateBackupAsync(api, owner);
        await RunJobsAsync();
        (await DownloadAsync(api, owner, backup)).Length.ShouldBeGreaterThan(100);
        using var drugi = await api.SendAsync(HttpMethod.Get, $"{Url}/{backup}/plik", null, owner);
        drugi.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await drugi.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("backup.juz_pobrana");

        var obcy = new AuthApi(factory);
        var obcyLogin = await obcy.RegisterAndLoginAsync();
        var (_, obcyToken) = await obcy.CreateFirmAsync(obcyLogin.AccessToken, "Obca");
        (await obcy.StatusOfAsync(HttpMethod.Get, $"{Url}/{backup}", obcyToken)).ShouldBe(HttpStatusCode.NotFound);
        (await obcy.GetJsonAsync(Url, obcyToken)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Operacje_krytyczne_wymagaja_swiezego_step_up()
    {
        var (api, _, tenantId, _, login) = await SetupAsync();
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(11));
        using var refresh = await api.PostAsync("/api/v1/auth/refresh", new { refreshToken = login.RefreshToken });
        var odswiezony = await AuthApi.ReadTokensAsync(refresh);
        var token = await api.SwitchAsync(odswiezony.AccessToken, tenantId);

        using var odmowa = await api.PostAsync(Url, new { haslo = Haslo }, token);
        odmowa.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await odmowa.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("auth.step_up_wymagany");
        (await api.StatusOfAsync(HttpMethod.Get, Url, token)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/rodo/konto/anonimizuj", token, new { potwierdzam = true })).ShouldBe(HttpStatusCode.Forbidden);
    }
}
