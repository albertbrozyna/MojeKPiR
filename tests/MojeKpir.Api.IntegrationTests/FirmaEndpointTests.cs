using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class FirmaEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly object Dane = new
    {
        nip = "5260250274",
        nazwaPelna = "ACME sp. z o.o.",
        adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        kodyPkd = new[] { "62.01.Z" },
        dataRozpoczeciaEwidencji = "2026-01-01",
    };

    private async Task<(AuthApi Api, string Owner, string Viewer, Guid TenantId)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        return (api, token, viewer.AccessToken, tenantId);
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_brak_firmy()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var bezFirmy = (await api.RegisterAndLoginAsync()).AccessToken;

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/firma", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/firma", bezFirmy)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/firma", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", viewer, Dane)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/status-vat", viewer, new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }))
            .ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", owner, Dane)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Pusty_kraj_w_adresie_firmy_to_Polska()
    {
        var (api, owner, _, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", owner, new { nazwaPelna = "ACME", adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "" } })).ShouldBe(HttpStatusCode.OK);

        (await api.GetJsonAsync("/api/v1/firma", owner)).GetProperty("adresSiedziby").GetProperty("kraj").GetString().ShouldBe("PL");
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", owner, new { nazwaPelna = "ACME", adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "XX" } })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Walidacja_danych_i_ustawien()
    {
        var (api, owner, _, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", owner, new { nazwaPelna = "", nip = "1234567890" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/status-vat", owner, new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity); // brak profilu
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", owner, Dane)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", owner, new { odDnia = "2026-01-01", wartosc = "Ryczalt" }))
            .ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/stawka-ryczaltu", owner, new { odDnia = "2026-01-01", wartosc = "13" }))
            .ShouldBe(HttpStatusCode.BadRequest); // stawki nie ma w regułach
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/stawka-ryczaltu", owner, new { odDnia = "2026-01-01", wartosc = "12" }))
            .ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", owner, new { odDnia = "2025-12-31", wartosc = "Skala" }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity); // przed ewidencją
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", owner, new { odDnia = "2026-01-01", wartosc = "Nieznana" }))
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Profil_i_os_czasu_happy_path_z_izolacja_miedzy_firmami()
    {
        var (api, owner, _, tenantId) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", owner, Dane)).ShouldBe(HttpStatusCode.OK);
        foreach (var (od, wartosc) in new[] { ("2026-01-01", "Skala"), ("2027-01-01", "Liniowy") })
        {
            (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", owner, new { odDnia = od, wartosc }))
                .ShouldBe(HttpStatusCode.OK);
        }

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", owner, new { odDnia = "2027-01-01", wartosc = "Skala" }))
            .ShouldBe(HttpStatusCode.Conflict);

        var firma = await api.GetJsonAsync("/api/v1/firma", owner);
        firma.GetProperty("id").GetGuid().ShouldBe(tenantId);
        firma.GetProperty("nip").GetString().ShouldBe("5260250274");
        firma.GetProperty("adresSiedziby").GetProperty("miejscowosc").GetString().ShouldBe("Warszawa");
        firma.GetProperty("kompletna").GetBoolean().ShouldBeTrue();

        var naDzien = await api.GetJsonAsync("/api/v1/firma/ustawienia-podatkowe?naDzien=2026-06-01", owner);
        naDzien.GetProperty("ustawienia").GetProperty("FormaOpodatkowania").GetProperty("wartosc").GetString().ShouldBe("Skala");
        var pozniej = await api.GetJsonAsync("/api/v1/firma/ustawienia-podatkowe?naDzien=2027-06-01", owner);
        pozniej.GetProperty("ustawienia").GetProperty("FormaOpodatkowania").GetProperty("wartosc").GetString().ShouldBe("Liniowy");
        (await api.GetJsonAsync("/api/v1/firma/ustawienia-podatkowe/historia", owner)).GetArrayLength().ShouldBe(2);

        // Izolacja: inna firma nie widzi cudzego profilu ani ustawień.
        var inny = await api.RegisterAndLoginAsync();
        var (innyTenant, innyToken) = await api.CreateFirmAsync(inny.AccessToken, "Inna");
        var cudza = await api.GetJsonAsync("/api/v1/firma", innyToken);
        cudza.GetProperty("id").GetGuid().ShouldBe(innyTenant);
        cudza.GetProperty("nip").ValueKind.ShouldBe(JsonValueKind.Null);
        (await api.GetJsonAsync("/api/v1/firma/ustawienia-podatkowe/historia", innyToken)).GetArrayLength().ShouldBe(0);
    }
}

public sealed class FirmaMetadataTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Metadane_formularza_i_slownik_ustawien_z_authz_i_edytowalnoscia_wg_uprawnien()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/firma/metadane-formularza", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);

        var pola = (await api.GetJsonAsync("/api/v1/firma/metadane-formularza", token)).GetProperty("pola").EnumerateArray().ToList();
        pola.Select(p => p.GetProperty("name").GetString()).ShouldContain("nazwaPelna");
        pola.All(p => p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
        (await api.GetJsonAsync("/api/v1/firma/metadane-formularza", viewer.AccessToken)).GetProperty("pola").EnumerateArray()
            .All(p => !p.GetProperty("editable").GetBoolean()).ShouldBeTrue();

        var slownik = await api.GetJsonAsync("/api/v1/firma/ustawienia-podatkowe/slownik", viewer.AccessToken);
        slownik.GetProperty("FormaOpodatkowania").EnumerateArray().Select(v => v.GetString()).ShouldBe(["Skala", "Liniowy", "Ryczalt"]);
        slownik.GetProperty("StawkaRyczaltu").EnumerateArray().Select(v => v.GetString()).ShouldBe(["17", "15", "14", "12", "10", "8_5_12_5", "8_5", "5_5", "3"]);
        slownik.GetProperty("KasowyVat").GetArrayLength().ShouldBe(2);
    }
}
