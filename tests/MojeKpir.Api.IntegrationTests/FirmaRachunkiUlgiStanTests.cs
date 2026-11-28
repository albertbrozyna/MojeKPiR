using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class FirmaRachunkiUlgiStanTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Iban1 = "PL61109010140000071219812874";
    private const string Iban2 = "PL27114020040000300201355387";

    private static readonly object Stan = new
    {
        rok = 2026,
        wartosci = new
        {
            przychodNarastajaco = "1000.50", kosztyNarastajaco = "400", remanentPoczatkowy = "0", zaliczkiPitZaplacone = "50",
            nadwyzkaVatDoPrzeniesienia = "0", skladkiSpoleczneZaplacone = "100", skladkiZdrowotneZaplacone = "80",
            straty = new[] { new { rok = 2024, kwota = "300", odliczono = "0" } }, uwagi = "start",
        },
    };

    private async Task<(AuthApi Api, string Owner, string Viewer, string Accountant, Guid TenantId)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        return (api, token, viewer.AccessToken, accountant.AccessToken, tenantId);
    }

    [Fact]
    public async Task Rachunki_authz_walidacja_domyslny_i_szyfrowanie_w_bazie()
    {
        var (api, owner, viewer, _, tenantId) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/firma/rachunki", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/rachunki", viewer, new { iban = Iban1 })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/rachunki", owner, new { iban = "PL00123" })).ShouldBe(HttpStatusCode.BadRequest);

        using var first = await api.PostAsync("/api/v1/firma/rachunki", new { iban = Iban1, nazwaBanku = "Bank A" }, owner);
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        var firstJson = await first.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        firstJson.GetProperty("domyslny").GetBoolean().ShouldBeTrue();
        firstJson.GetProperty("iban").GetString().ShouldBe(Iban1);
        var firstId = firstJson.GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/rachunki", owner, new { iban = Iban1 })).ShouldBe(HttpStatusCode.Conflict);
        using var second = await api.PostAsync("/api/v1/firma/rachunki", new { iban = Iban2, domyslny = true }, owner);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        var secondId = (await second.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        var lista = await api.GetJsonAsync("/api/v1/firma/rachunki", viewer);
        lista.EnumerateArray().Count(r => r.GetProperty("domyslny").GetBoolean()).ShouldBe(1);
        lista.EnumerateArray().Single(r => r.GetProperty("id").GetGuid() == secondId).GetProperty("domyslny").GetBoolean().ShouldBeTrue();

        // Domyślnego nie usuniemy, dopóki w walucie są inne rachunki; po przełączeniu — tak.
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/firma/rachunki/{secondId}", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/firma/rachunki/{firstId}", owner, new { nazwaBanku = "Bank A", domyslny = true, rachunekVat = true }))
            .ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/firma/rachunki/{secondId}", owner)).ShouldBe(HttpStatusCode.NoContent);

        // W bazie nie ma jawnego IBAN-u.
        await using var conn = new NpgsqlConnection(factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", tenantId.ToString());
            await set.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        await using var cmd = new NpgsqlCommand("SELECT iban_zaszyfrowany, iban_indeks FROM firma_rachunki WHERE id = @id", conn);
        cmd.Parameters.AddWithValue("id", firstId);
        await using var reader = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        (await reader.ReadAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        reader.GetString(0).ShouldNotContain("1090");
        reader.GetString(1).ShouldNotContain(Iban1);
    }

    [Fact]
    public async Task Ulgi_rodzaje_nakladanie_i_zakonczenie()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ulgi", viewer, new { rodzaj = "UlgaNaStart", od = "2026-01-01" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ulgi", owner, new { rodzaj = "Nieznana", od = "2026-01-01" })).ShouldBe(HttpStatusCode.BadRequest);
        using var ok = await api.PostAsync("/api/v1/firma/ulgi", new { rodzaj = "UlgaNaStart", od = "2026-01-01" }, owner);
        ok.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await ok.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ulgi", owner, new { rodzaj = "UlgaNaStart", od = "2026-06-01" })).ShouldBe(HttpStatusCode.Conflict);

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/firma/ulgi/{id}/zakoncz", owner, new { @do = "2026-06-30" })).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ulgi", owner, new { rodzaj = "UlgaNaStart", od = "2026-07-01" })).ShouldBe(HttpStatusCode.Created);
        (await api.GetJsonAsync("/api/v1/firma/ulgi", viewer)).GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Stan_poczatkowy_zapis_zatwierdzenie_korekta_i_uprawnienia()
    {
        var (api, owner, viewer, accountant, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/firma/stan-poczatkowy", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma/stan-poczatkowy", viewer, Stan)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma/stan-poczatkowy", accountant, Stan)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma/stan-poczatkowy", owner, new { rok = 2026, wartosci = new { przychodNarastajaco = "-1", straty = Array.Empty<object>() } }))
            .ShouldBe(HttpStatusCode.BadRequest);

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/stan-poczatkowy/zatwierdz?rok=2026", owner)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma/stan-poczatkowy", owner, Stan)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        var wartosci = new { przychodNarastajaco = "999", kosztyNarastajaco = "0", remanentPoczatkowy = "0", zaliczkiPitZaplacone = "0", nadwyzkaVatDoPrzeniesienia = "0", skladkiSpoleczneZaplacone = "0", skladkiZdrowotneZaplacone = "0", straty = Array.Empty<object>() };
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/stan-poczatkowy/korekta", owner, new { rok = 2026, wartosci, powod = "" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/stan-poczatkowy/korekta", owner, new { rok = 2026, wartosci, powod = "Poprawka" })).ShouldBe(HttpStatusCode.OK);

        var wynik = await api.GetJsonAsync("/api/v1/firma/stan-poczatkowy?rok=2026", viewer);
        wynik.GetProperty("status").GetString().ShouldBe("Zatwierdzony");
        wynik.GetProperty("liczbaKorekt").GetInt32().ShouldBe(1);
        wynik.GetProperty("wartosci").GetProperty("przychodNarastajaco").GetString().ShouldBe("999");
    }
}
