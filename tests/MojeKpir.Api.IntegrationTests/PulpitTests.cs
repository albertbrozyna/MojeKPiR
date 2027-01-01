using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Pulpit;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Pulpit (ADR-119): karty według uprawnień i formy opodatkowania, układ osobisty i firmowy, izolacja firm, karta z błędem.</summary>
public sealed class PulpitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Adres = "/api/v1/me/pulpit";
    private const string Uklady = "/api/v1/uklady";

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static async Task<List<JsonElement>> KartyAsync(AuthApi api, string token) => [.. (await api.GetJsonAsync(Adres, token)).EnumerateArray()];

    private static async Task<List<string?>> KodyAsync(AuthApi api, string token) => [.. (await KartyAsync(api, token)).Select(k => Tekst(k, "kod"))];

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task RozrachunekAsync(AuthApi api, string token, string rodzaj, string numer, string termin, string kwota, string waluta = "PLN") =>
        await BodyAsync(
            await api.PostAsync("/api/v1/rozrachunki", new { rodzaj, numer, kontrahentNazwa = "ACME", dataDokumentu = "2026-11-01", termin, waluta, kwota }, token), HttpStatusCode.Created);

    [Fact]
    public async Task Karty_z_danymi_firmy_wg_uprawnien()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var bezUprawnien = (await api.AddMemberWithoutPermissionsAsync(factory, owner, tenant)).AccessToken;
        var (_, inna) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        using (var anonim = await api.Client.GetAsync(new Uri(Adres, UriKind.Relative), TestContext.Current.CancellationToken))
        {
            anonim.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        await RozrachunekAsync(api, owner, "Naleznosc", "N/1", "2026-12-01", "100.50");
        await RozrachunekAsync(api, owner, "Naleznosc", "N/2", "2026-11-20", "20.00", "EUR");
        await RozrachunekAsync(api, owner, "Naleznosc", "N/3", "2026-12-10", "7.00"); // termin dziś: jeszcze nie po terminie
        await RozrachunekAsync(api, owner, "Zobowiazanie", "Z/1", "2026-12-24", "40.00");
        await RozrachunekAsync(api, owner, "Zobowiazanie", "Z/2", "2026-12-25", "50.00"); // za ponad dwa tygodnie

        var karty = await KartyAsync(api, owner);
        karty.Select(k => Tekst(k, "kod")).ShouldBe(["terminy", "naleznosci", "zobowiazania", "ksiega", "moduly"]);
        var naleznosci = karty[1];
        naleznosci.GetProperty("pozycje").EnumerateArray().Select(p => (Tekst(p, "tekst"), Tekst(p, "waluta"), p.GetProperty("pilne").GetBoolean()))
            .ShouldBe([("N/2 — ACME", "EUR", true), ("N/1 — ACME", "PLN", true)]);
        Tekst(naleznosci, "podsumowanie")!.ShouldContain("100,50");
        var zobowiazanie = karty[2].GetProperty("pozycje").EnumerateArray().ShouldHaveSingleItem();
        (Tekst(zobowiazanie, "tekst"), zobowiazanie.GetProperty("pilne").GetBoolean()).ShouldBe(("Z/1 — ACME", false));
        (Tekst(karty[3], "pusto"), Tekst(karty[3], "link")).ShouldBe(("Nie ma jeszcze zaksięgowanych zapisów w tym roku.", "/kpir"));

        (await KodyAsync(api, bezUprawnien)).ShouldBe(["moduly"]);
        (await KartyAsync(api, inna))[1].GetProperty("pozycje").GetArrayLength().ShouldBe(0);
        (await KartyAsync(api, (await api.RegisterAndLoginAsync()).AccessToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Ksiega_albo_ewidencja_zalezy_od_formy_opodatkowania()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 10, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (_, kpir) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        async Task WpisAsync(string adres, object dane, string token)
        {
            var id = (await BodyAsync(await api.PostAsync(adres, dane, token), HttpStatusCode.Created)).GetProperty("id").GetGuid();
            await BodyAsync(await api.PostAsync($"{adres}/zaksieguj", new { ids = new[] { id } }, token), HttpStatusCode.OK);
        }

        object Zapis(string numer, object kwoty) => new
        {
            dataZdarzenia = "2026-11-10",
            teksty = new { numer_dowodu = numer, identyfikator_podatkowy = "1234563218", opis_zdarzenia = "Zapis" },
            kwoty,
            kodKrajuIdentyfikatora = "PL",
        };
        await WpisAsync("/api/v1/kpir/wpisy", Zapis("S/1", new { przychod_sprzedaz = "1000.00" }), kpir);
        await WpisAsync("/api/v1/kpir/wpisy", Zapis("K/1", new { pozostale_wydatki = "250.00" }), kpir);
        Kwoty(await KartyAsync(api, kpir), "ksiega").ShouldBe([1000m, 250m]);

        var (_, ryczalt) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-10-01", dataRozpoczeciaDzialalnosci = "2026-10-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, ryczalt), HttpStatusCode.OK);
        await BodyAsync(await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-10-01", wartosc = "Ryczalt" }, ryczalt), HttpStatusCode.OK);
        foreach (var (data, kwota) in new[] { ("2026-11-10", "300.00"), ("2026-12-05", "80.00") })
        {
            await WpisAsync("/api/v1/ewidencja-przychodow", new { dataPrzychodu = data, numerDowodu = data, kwoty = new Dictionary<string, string> { ["12"] = kwota } }, ryczalt);
        }

        var karty = await KartyAsync(api, ryczalt);
        karty.Select(k => Tekst(k, "kod")).ShouldNotContain("ksiega");
        Kwoty(karty, "ewidencja").ShouldBe([80m, 380m]);

        static List<decimal> Kwoty(List<JsonElement> karty, string kod) =>
            [.. karty.Single(k => Tekst(k, "kod") == kod).GetProperty("pozycje").EnumerateArray().Select(p => decimal.Parse(Tekst(p, "kwota")!, CultureInfo.InvariantCulture))];
    }

    [Fact]
    public async Task Uklad_osobisty_jest_wazniejszy_niz_firmowy()
    {
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var ksiegowy = (await api.AddMemberAsync(factory, owner, tenant, "Accountant")).AccessToken;
        Task<HttpResponseMessage> UkladAsync(string token, string zakres, params object[] kolumny) =>
            api.PostAsync(Uklady, new { zasob = "pulpit", zakres, nazwa = "Układ", aktywuj = true, uklad = new { kolumny } }, token);

        await BodyAsync(await UkladAsync(owner, "firma", new { klucz = "nieznana", widoczna = true, kolejnosc = 10 }), HttpStatusCode.BadRequest);
        await BodyAsync(
            await UkladAsync(
                owner, "firma", new { klucz = "moduly", widoczna = true, kolejnosc = 10 }, new { klucz = "terminy", widoczna = true, etykieta = "Co dalej", kolejnosc = 20 },
                new { klucz = "ksiega", widoczna = false, kolejnosc = 30 }),
            HttpStatusCode.Created);

        // Karty spoza układu (np. z nowego dodatku) dochodzą na końcu.
        var karty = await KartyAsync(api, ksiegowy);
        karty.Select(k => Tekst(k, "kod")).ShouldBe(["moduly", "terminy", "naleznosci", "zobowiazania"]);
        Tekst(karty[1], "tytul").ShouldBe("Co dalej");

        await BodyAsync(await UkladAsync(ksiegowy, "ja", new { klucz = "ksiega", widoczna = true, kolejnosc = 10 }, new { klucz = "moduly", widoczna = false, kolejnosc = 20 }), HttpStatusCode.Created);
        (await KodyAsync(api, ksiegowy)).ShouldBe(["ksiega", "terminy", "naleznosci", "zobowiazania"]);
        (await KodyAsync(api, owner))[0].ShouldBe("moduly");
    }

    [Fact]
    public async Task Karta_z_bledem_nie_psuje_pozostalych()
    {
        await using var zepsuta = factory.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddScoped<IKartaPulpitu, KartaZBledem>()));
        using var client = zepsuta.CreateClient();
        var api = new AuthApi(factory);
        var (_, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        client.DefaultRequestHeaders.Authorization = new("Bearer", owner);
        var karty = JsonDocument.Parse(await client.GetStringAsync(new Uri(Adres, UriKind.Relative), TestContext.Current.CancellationToken)).RootElement.EnumerateArray().ToList();
        karty.Where(k => k.GetProperty("blad").GetBoolean()).Select(k => Tekst(k, "kod")).ShouldBe(["zepsuta"]);
        karty.Count.ShouldBeGreaterThan(4);
    }

    private sealed class KartaZBledem : IKartaPulpitu
    {
        public string Kod => "zepsuta";

        public int Kolejnosc => 1;

        public string? WymaganeUprawnienie => null;

        public Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken) => throw new InvalidOperationException("test");
    }
}
