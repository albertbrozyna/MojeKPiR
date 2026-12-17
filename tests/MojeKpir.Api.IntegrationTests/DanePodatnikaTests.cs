using System.Net;
using System.Text.Json;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07c-2: dane podatnika w profilu firmy (szyfrowane, oś czasu kodu urzędu) i ich użycie w nagłówku JPK_PKPIR (ADR-071).</summary>
public sealed class DanePodatnikaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Podatnik = "/api/v1/firma/podatnik";
    private const string Jpk = "/api/v1/kpir/jpk";

    private static readonly object Dane = new { imiePierwsze = "Bożydar", nazwisko = "Zażółćki", dataUrodzenia = "1977-03-14", kodUrzedu = "1471", kodUrzeduOd = "2026-01-01" };

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Accountant, string Other)> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        using var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nazwaPelna = "Firma Testowa", nip = "5260250274" }, token);
        await JsonAsync(firma, HttpStatusCode.OK);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, tenantId, token, viewer.AccessToken, accountant.AccessToken, otherToken);
    }

    private static async Task SprzedazAsync(AuthApi api, string token)
    {
        using var response = await api.PostAsync(
            "/api/v1/kpir/wpisy",
            new
            {
                dataZdarzenia = "2026-03-05",
                zbiorczy = false,
                teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 1/2026", ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5, Warszawa", ["opis_zdarzenia"] = "Sprzedaż usług" },
                kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = "100" },
            },
            token);
        var wpis = await JsonAsync(response, HttpStatusCode.Created);
        using var ksieguj = await api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { ids = new[] { wpis.GetProperty("id").GetGuid() } }, token);
        await JsonAsync(ksieguj, HttpStatusCode.OK);
    }

    private static async Task<string> XmlAsync(AuthApi api, string token, object zlecenie)
    {
        using var response = await api.PostAsync($"{Jpk}/pkpir", zlecenie, token);
        var id = (await JsonAsync(response, HttpStatusCode.Created)).GetProperty("plik").GetProperty("id").GetGuid();
        using var plik = await api.SendAsync(HttpMethod.Get, $"{Jpk}/{id}/plik", null, token);
        plik.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await plik.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_obca_firma()
    {
        var (api, _, owner, viewer, accountant, other) = await SetupAsync();
        foreach (var sciezka in new[] { Podatnik, $"{Podatnik}/metadane-formularza" })
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, viewer)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, accountant)).ShouldBe(HttpStatusCode.OK, sciezka);
        }

        (await api.StatusOfAsync(HttpMethod.Put, Podatnik, string.Empty, Dane)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Put, Podatnik, viewer, Dane)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, Podatnik, owner, Dane)).ShouldBe(HttpStatusCode.OK);

        // Formularz ma edytor układu (zasób firmy.podatnik.formularz) dostępny tylko z uprawnieniem do danych podatnika.
        (await api.GetJsonAsync("/api/v1/uklady/zasoby", owner)).EnumerateArray().Select(z => z.GetProperty("klucz").GetString()).ShouldContain("firma.podatnik.formularz");

        // Viewer (role „tylko odczyt”) nie widzi danych osobowych także w profilu firmy; obca firma widzi wyłącznie własny (pusty) profil.
        var profil = await api.GetJsonAsync("/api/v1/firma", viewer);
        profil.GetRawText().ShouldNotContain("Zażółćki");
        var obcy = await api.GetJsonAsync(Podatnik, other);
        obcy.GetProperty("kompletne").GetBoolean().ShouldBeFalse();
        obcy.GetRawText().ShouldNotContain("Zażółćki");
    }

    [Fact]
    public async Task Walidacja_os_czasu_kodu_i_szyfrowanie()
    {
        var (api, tenantId, owner, _, _, _) = await SetupAsync();
        foreach (var zle in new object[]
        {
            new { imiePierwsze = "", nazwisko = "K", dataUrodzenia = "1977-03-14" },
            new { imiePierwsze = new string('a', 31), nazwisko = "K", dataUrodzenia = "1977-03-14" },
            new { imiePierwsze = "J", nazwisko = "K", dataUrodzenia = "1850-01-01" },
            new { imiePierwsze = "J", nazwisko = "K" },
            new { imiePierwsze = "J", nazwisko = "K", dataUrodzenia = "1977-03-14", kodUrzedu = "14" },
        })
        {
            (await api.StatusOfAsync(HttpMethod.Put, Podatnik, owner, zle)).ShouldBe(HttpStatusCode.BadRequest, JsonSerializer.Serialize(zle));
        }

        using (var zapis = await api.SendAsync(HttpMethod.Put, Podatnik, Dane, owner))
        {
            var d = await JsonAsync(zapis, HttpStatusCode.OK);
            d.GetProperty("nazwisko").GetString().ShouldBe("Zażółćki");
            d.GetProperty("kodUrzedu").GetString().ShouldBe("1471");
            d.GetProperty("kompletne").GetBoolean().ShouldBeTrue();
        }

        // Oś czasu kodu: zmiana z datą nie późniejszą niż ostatnia — konflikt; późniejsza — dopisana, poprzednia zostaje w historii.
        using (var wstecz = await api.SendAsync(HttpMethod.Put, Podatnik, new { imiePierwsze = "Bożydar", nazwisko = "Zażółćki", dataUrodzenia = "1977-03-14", kodUrzedu = "1435", kodUrzeduOd = "2025-06-01" }, owner))
        {
            (await JsonAsync(wstecz, HttpStatusCode.Conflict)).GetProperty("code").GetString().ShouldBe("firma.podatnik_kod_chronologia");
        }

        (await api.StatusOfAsync(HttpMethod.Put, Podatnik, owner, new { imiePierwsze = "Bożydar", nazwisko = "Zażółćki", dataUrodzenia = "1977-03-14", kodUrzedu = "1435", kodUrzeduOd = "2027-01-01" }))
            .ShouldBe(HttpStatusCode.OK);
        var stan = await api.GetJsonAsync(Podatnik, owner);
        stan.GetProperty("kodUrzedu").GetString().ShouldBe("1435");
        stan.GetProperty("historiaKodowUrzedu").GetArrayLength().ShouldBe(2);

        // W bazie nie ma jawnych danych osobowych.
        await using var conn = new NpgsqlConnection(factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", tenantId.ToString());
            await set.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        await using var cmd = new NpgsqlCommand("SELECT dane_osobowe_zaszyfrowane FROM firma_dane_podatnika", conn);
        var szyfrogram = (string)(await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
        szyfrogram.ShouldNotContain("Zaż");
        szyfrogram.ShouldNotContain("1977");
    }

    [Fact]
    public async Task Jpk_z_danych_profilu_kasowy_pit_z_ewidencji_i_nadpisanie_ze_zlecenia()
    {
        var (api, _, owner, _, _, _) = await SetupAsync();
        await SprzedazAsync(api, owner);

        // Bez danych w profilu i w zleceniu — czytelny błąd z polami do uzupełnienia.
        using (var brak = await api.PostAsync($"{Jpk}/pkpir", new { celZlozenia = 0, rok = 2026 }, owner))
        {
            var problem = await JsonAsync(brak, HttpStatusCode.BadRequest);
            problem.GetProperty("code").GetString().ShouldBe("kpir.jpk_podatnik_brak");
            problem.GetRawText().ShouldContain("podatnik.kodUrzedu");
        }

        var meta = await api.GetJsonAsync($"{Jpk}/metadane-generowania", owner);
        meta.GetProperty("danePodatnikaZProfilu").GetBoolean().ShouldBeFalse();
        meta.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("podatnik.kodUrzedu");

        (await api.StatusOfAsync(HttpMethod.Put, Podatnik, owner, Dane)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/kpir/metoda-kasowa/2026", owner, new { przychodPoprzedniegoRoku = "1", kontynuacja = true })).ShouldBe(HttpStatusCode.OK);

        meta = await api.GetJsonAsync($"{Jpk}/metadane-generowania", owner);
        meta.GetProperty("danePodatnikaZProfilu").GetBoolean().ShouldBeTrue();
        meta.GetProperty("pola").EnumerateArray().ShouldNotContain(p => p.GetProperty("name").GetString()!.StartsWith("podatnik.", StringComparison.Ordinal));

        var zProfilu = await XmlAsync(api, owner, new { celZlozenia = 0, rok = 2026 });
        zProfilu.ShouldContain("Bożydar");
        zProfilu.ShouldContain("Zażółćki");
        zProfilu.ShouldContain("1977-03-14");
        zProfilu.ShouldContain(">1471<");
        zProfilu.ShouldContain("Kasowy_PIT");

        // Jawnie podane dane mają pierwszeństwo (pole po polu); kasowyPit=false wyłącza znacznik mimo ewidencji.
        var nadpisane = await XmlAsync(api, owner, new { celZlozenia = 0, rok = 2026, podatnik = new { imiePierwsze = "Adam", kodUrzedu = "1435", kasowyPit = false } });
        nadpisane.ShouldContain("Adam");
        nadpisane.ShouldNotContain("Bożydar");
        nadpisane.ShouldContain("Zażółćki");
        nadpisane.ShouldContain(">1435<");
        nadpisane.ShouldNotContain("Kasowy_PIT");
    }
}
