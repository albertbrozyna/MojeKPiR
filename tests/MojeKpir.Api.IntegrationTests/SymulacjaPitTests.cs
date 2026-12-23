using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Symulator form opodatkowania (09c, ADR-084): authz, walidacja, dane z księgi, rok bez ogłoszonych kwot, scenariusze, kopia.</summary>
public sealed class SymulacjaPitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/pit/symulacja";
    private const string Scenariusze = Url + "/scenariusze";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer);

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static List<string> Teksty(JsonElement e, string pole) => [.. e.GetProperty(pole).EnumerateArray().Select(x => x.GetString()!)];

    private static JsonElement Forma(JsonElement e, string forma) => e.GetProperty("formy").EnumerateArray().Single(f => f.GetProperty("forma").GetString() == forma);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<Stan> SetupAsync(bool profil = true)
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        if (profil)
        {
            await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
            {
                nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-10-01", dataRozpoczeciaDzialalnosci = "2026-07-01",
            }, owner), HttpStatusCode.OK);
        }

        return new Stan(api, tenantId, owner, viewer.AccessToken);
    }

    private static async Task<JsonElement> SymulujAsync(Stan s, object body, HttpStatusCode kod = HttpStatusCode.OK, string? token = null) =>
        await BodyAsync(await s.Api.PostAsync(Url, body, token ?? s.Owner), kod);

    private static async Task WpisAsync(Stan s, string data, string kolumna, string kwota)
    {
        var id = (await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy", new
        {
            dataZdarzenia = data, zbiorczy = false,
            teksty = new Dictionary<string, string>
            {
                ["numer_dowodu"] = $"D/{data}/{kwota}", ["opis_zdarzenia"] = "Zdarzenie", ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5, Warszawa",
            },
            kwoty = new Dictionary<string, string> { [kolumna] = kwota },
        }, s.Owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { ids = new[] { id } }, s.Owner), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Porownanie_trzech_form_bez_profilu_firmy()
    {
        var s = await SetupAsync(profil: false);
        var r = await SymulujAsync(s, new { rok = 2026, przychod = "240000.00", koszty = "30000.00", stawkaRyczaltu = "12", wariantZus = "Pelny" }, token: s.Viewer);
        r.GetProperty("formy").GetArrayLength().ShouldBe(3);
        Dec(r, "skladkiSpoleczne").ShouldBeGreaterThan(18_000m);
        var obciazenia = r.GetProperty("formy").EnumerateArray().Select(f => Dec(f, "obciazenie")).ToList();
        obciazenia.ShouldBe([.. obciazenia.Order()]);
        foreach (var f in r.GetProperty("formy").EnumerateArray())
        {
            Dec(f, "obciazenie").ShouldBe(Dec(f, "podatek") + Dec(f, "skladkaZdrowotna") + Dec(r, "skladkiSpoleczne") + Dec(r, "fundusze"));
        }

        r.GetProperty("zastrzezenie").GetString()!.ShouldContain("nie porada podatkowa");
        r.GetProperty("miesiaceKsiegi").GetInt32().ShouldBe(0);

        var dwie = await SymulujAsync(
            s, new { rok = 2026, przychod = "240000.00", koszty = "0.00", stawkaRyczaltu = "12", drugaStawkaRyczaltu = "3", udzialDrugiejStawki = "33.5", wariantZus = "Pelny" });
        Dec(Forma(dwie, "Ryczalt"), "podatek").ShouldBeLessThan(Dec(Forma(r, "Ryczalt"), "podatek"));

        // Bez stawki ryczałt się nie liczy; ulga na start nie ma składek społecznych.
        var bez = await SymulujAsync(s, new { rok = 2026, przychod = "240000.00", koszty = "30000.00", wariantZus = "UlgaNaStart" });
        bez.GetProperty("formy").GetArrayLength().ShouldBe(2);
        Dec(bez, "skladkiSpoleczne").ShouldBe(0m);
        Teksty(bez, "ostrzezenia").ShouldContain("pit.symulacja.wybierz_stawke");
    }

    [Fact]
    public async Task Rok_z_nieogloszonymi_kwotami_liczy_z_poprzednich_i_ostrzega()
    {
        var s = await SetupAsync(profil: false);
        var r = await SymulujAsync(s, new { rok = 2027, przychod = "240000.00", koszty = "30000.00", stawkaRyczaltu = "12" });
        Teksty(r, "ostrzezenia").ShouldContain("pit.symulacja.kwoty_poprzedniego_roku");
        Teksty(r, "ostrzezenia").ShouldContain("zus.ostrzezenie.fundusze_nieogloszone");
        Dec(Forma(r, "Ryczalt"), "podatek").ShouldBeGreaterThan(0m);
    }

    [Fact]
    public async Task Puste_kwoty_pochodza_z_ksiegi_proporcjonalnie_do_miesiecy()
    {
        var s = await SetupAsync();
        var brak = await SymulujAsync(s, new { rok = 2026 }, HttpStatusCode.BadRequest);
        brak.GetProperty("errors").TryGetProperty("przychod", out _).ShouldBeTrue();
        brak.GetProperty("errors").TryGetProperty("koszty", out _).ShouldBeTrue();

        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "10000.00");
        await WpisAsync(s, "2026-11-10", "przychod_sprzedaz", "20000.00");
        await WpisAsync(s, "2026-12-10", "przychod_sprzedaz", "99999.00");

        // Dwa pełne miesiące księgi (grudzień trwa), działalność 6 miesięcy: 30 000 / 2 × 6.
        var r = await SymulujAsync(s, new { rok = 2026, stawkaRyczaltu = "12" });
        (Dec(r, "przychod"), Dec(r, "koszty")).ShouldBe((90_000m, 0m));
        (r.GetProperty("miesiaceKsiegi").GetInt32(), r.GetProperty("prognoza").GetBoolean()).ShouldBe((2, true));

        var reczne = await SymulujAsync(s, new { rok = 2026, koszty = "12000.00" });
        (Dec(reczne, "przychod"), Dec(reczne, "koszty")).ShouldBe((90_000m, 12_000m));
        await SymulujAsync(s, new { rok = 2025, przychod = "1.00", koszty = "0.00" }, HttpStatusCode.UnprocessableEntity);
    }

    [Theory]
    [InlineData("rok", """{"rok":1999,"przychod":"1.00","koszty":"0.00"}""")]
    [InlineData("przychod", """{"rok":2026,"przychod":"-1.00","koszty":"0.00"}""")]
    [InlineData("koszty", """{"rok":2026,"przychod":"1.00","koszty":"0.001"}""")]
    [InlineData("wariantZus", """{"rok":2026,"przychod":"1.00","koszty":"0.00","wariantZus":"WakacjeSkladkowe"}""")]
    [InlineData("stawkaRyczaltu", """{"rok":2026,"przychod":"1.00","koszty":"0.00","stawkaRyczaltu":"99"}""")]
    [InlineData("drugaStawkaRyczaltu", """{"rok":2026,"przychod":"1.00","koszty":"0.00","stawkaRyczaltu":"12","drugaStawkaRyczaltu":"12","udzialDrugiejStawki":"10"}""")]
    [InlineData("udzialDrugiejStawki", """{"rok":2026,"przychod":"1.00","koszty":"0.00","stawkaRyczaltu":"12","drugaStawkaRyczaltu":"3"}""")]
    public async Task Walidacja(string pole, string json)
    {
        var s = await SetupAsync(profil: false);
        (await SymulujAsync(s, JsonDocument.Parse(json).RootElement, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty(pole, out _).ShouldBeTrue(pole);
        var zapis = await BodyAsync(await s.Api.PostAsync(Scenariusze, new { nazwa = "", zalozenia = new { rok = 2026 } }, s.Owner), HttpStatusCode.BadRequest);
        zapis.GetProperty("errors").TryGetProperty("nazwa", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Scenariusze_authz_zapis_usuwanie_metadane_i_kopia()
    {
        var s = await SetupAsync();
        var dane = new { nazwa = "Ryczałt 12%", zalozenia = new { rok = 2027, przychod = "240000.00", koszty = "10000.00", stawkaRyczaltu = "12" } };
        foreach (var (m, p) in new[] { (HttpMethod.Post, Url), (HttpMethod.Get, Url + "/metadane-formularza"), (HttpMethod.Get, Scenariusze), (HttpMethod.Post, Scenariusze), (HttpMethod.Delete, $"{Scenariusze}/{Guid.CreateVersion7()}") })
        {
            (await s.Api.StatusOfAsync(m, p, string.Empty, m == HttpMethod.Post ? dane : null)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
        }

        (await s.Api.StatusOfAsync(HttpMethod.Post, Scenariusze, s.Viewer, dane)).ShouldBe(HttpStatusCode.Forbidden);
        var id = (await BodyAsync(await s.Api.PostAsync(Scenariusze, dane, s.Owner), HttpStatusCode.OK)).GetProperty("id").GetGuid();
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Scenariusze}/{id}", s.Viewer)).ShouldBe(HttpStatusCode.Forbidden);

        var meta = await s.Api.GetJsonAsync(Url + "/metadane-formularza", s.Viewer);
        meta.ToString().ShouldNotContain("\"pit.");
        meta.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "stawkaRyczaltu").GetProperty("options").GetArrayLength().ShouldBe(9);

        var backup = (await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Owner);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted);
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var odtworzony = (await s.Api.GetJsonAsync(Scenariusze, docelowy)).GetProperty("items")[0];
        odtworzony.GetProperty("nazwa").GetString().ShouldBe("Ryczałt 12%");
        Dec(odtworzony.GetProperty("zalozenia"), "przychod").ShouldBe(240_000m);

        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Scenariusze}/{id}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await s.Api.GetJsonAsync(Scenariusze, s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }
}
