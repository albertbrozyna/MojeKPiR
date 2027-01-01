using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 10a-3: comiesięczne naliczanie odpisów bez udziału człowieka oraz raporty roczne środków trwałych.</summary>
public sealed class AutomatAmortyzacjiTests : IClassFixture<ApiFactory>
{
    private const string Srodki = "/api/v1/srodki-trwale";
    private const string Automat = $"{Srodki}/automat";
    private readonly ApiFactory _factory;

    public AutomatAmortyzacjiTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero));
    }

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other);

    private async Task<Stan> SetupAsync()
    {
        var api = new AuthApi(_factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(_factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        return new Stan(api, tenant, owner, viewer.AccessToken, other);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static decimal Dec(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDecimal() : decimal.Parse(e.GetString()!, CultureInfo.InvariantCulture);

    private static async Task<Guid> SrodekAsync(Stan s, string numer = "ST/1", string wprowadzono = "2026-03-15") => (await BodyAsync(
        await s.Api.PostAsync(Srodki, new
        {
            rodzaj = "SrodekTrwaly", numerInwentarzowy = numer, nazwa = "Laptop", symbolKst = "487", dataNabycia = "2026-03-01", dataPrzyjecia = "2026-03-10", dataWprowadzenia = wprowadzono,
            wartoscPoczatkowa = "12000", dowodNabycia = "FV 1/2026", metoda = "liniowa", stawkaWykazuProc = "30",
        }, s.Owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private static async Task<JsonElement> UstawAsync(Stan s, bool wlaczony) =>
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Automat, new { wlaczony }, s.Owner), HttpStatusCode.OK);

    private Task<int> UruchomAsync() => _factory.Services.GetRequiredService<AmortyzacjaAutomatRunner>().RunOnceAsync(TestContext.Current.CancellationToken);

    private static async Task<List<JsonElement>> SkrzynkaAsync(Stan s, string token) =>
        [.. (await s.Api.GetJsonAsync("/api/v1/powiadomienia", token)).EnumerateArray().Where(p => p.GetProperty("typ").GetString() == "amortyzacja-automat")];

    private static async Task<List<JsonElement>> OdpisyAsync(Stan s, Guid id) => [.. (await s.Api.GetJsonAsync($"{Srodki}/{id}", s.Owner)).GetProperty("data").GetProperty("odpisy").EnumerateArray()];

    [Fact]
    public async Task Ustawienie_wymaga_uprawnienia_i_nie_przecieka_miedzy_firmami()
    {
        var s = await SetupAsync();
        (await s.Api.GetJsonAsync(Automat, s.Owner)).GetProperty("wlaczony").GetBoolean().ShouldBeFalse();
        foreach (var metoda in new[] { HttpMethod.Get, HttpMethod.Put })
        {
            using var anonim = await s.Api.SendAsync(metoda, Automat, metoda == HttpMethod.Put ? new { wlaczony = true } : null);
            anonim.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await s.Api.StatusOfAsync(HttpMethod.Get, Automat, s.Viewer)).ShouldBe(HttpStatusCode.OK);
        (await s.Api.StatusOfAsync(HttpMethod.Put, Automat, s.Viewer, new { wlaczony = true })).ShouldBe(HttpStatusCode.Forbidden);

        (await UstawAsync(s, true)).GetProperty("wlaczony").GetBoolean().ShouldBeTrue();
        (await s.Api.GetJsonAsync(Automat, s.Viewer)).GetProperty("wlaczony").GetBoolean().ShouldBeTrue();
        (await s.Api.GetJsonAsync(Automat, s.Other)).GetProperty("wlaczony").GetBoolean().ShouldBeFalse();
        (await UstawAsync(s, false)).GetProperty("wlaczony").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Nalicza_poprzedni_miesiac_raz_i_tylko_gdy_jest_wlaczony()
    {
        var s = await SetupAsync();
        var id = await SrodekAsync(s);
        await UruchomAsync();
        (await OdpisyAsync(s, id)).ShouldBeEmpty("automat jest domyślnie wyłączony");

        // Zaległy kwiecień zostaje dla człowieka: automat mówi o nim raz, nie codziennie.
        await UstawAsync(s, true);
        await UruchomAsync();
        await UruchomAsync();
        (await OdpisyAsync(s, id)).ShouldBeEmpty();
        (await SkrzynkaAsync(s, s.Owner)).ShouldHaveSingleItem().GetProperty("tresc").GetString()!.ShouldContain("ST/1");

        await BodyAsync(await s.Api.PostAsync($"{Srodki}/odpisy", new { rok = 2026, miesiac = 4 }, s.Owner), HttpStatusCode.OK);
        await UruchomAsync();
        await UruchomAsync();
        var odpisy = await OdpisyAsync(s, id);
        odpisy.Select(o => o.GetProperty("miesiac").GetInt32()).ShouldBe([4, 5]);
        var wpis = odpisy[^1].GetProperty("wpisKpirId").GetGuid();
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kpir/wpisy/{wpis}", s.Owner)).ShouldBe(HttpStatusCode.OK);

        var powiadomienie = (await SkrzynkaAsync(s, s.Owner)).Where(p => p.GetProperty("tresc").GetString()!.Contains("300,00", StringComparison.Ordinal)).ShouldHaveSingleItem();
        powiadomienie.GetProperty("tytul").GetString().ShouldBe("Odpisy amortyzacyjne za 05/2026");
        (await SkrzynkaAsync(s, s.Viewer)).ShouldBeEmpty("podgląd nie może naliczać odpisów");
        (await SkrzynkaAsync(s, s.Other)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Staje_gdy_osoba_ktora_go_wlaczyla_stracila_uprawnienie()
    {
        var s = await SetupAsync();
        var id = await SrodekAsync(s);
        var ksiegowy = await s.Api.AddMemberAsync(_factory, s.Owner, s.Tenant, "Accountant");
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, Automat, new { wlaczony = true }, ksiegowy.AccessToken), HttpStatusCode.OK);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{ksiegowy.UserId}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);

        await UruchomAsync();
        await UruchomAsync();
        (await OdpisyAsync(s, id)).ShouldBeEmpty();
        (await SkrzynkaAsync(s, s.Owner)).ShouldHaveSingleItem().GetProperty("tresc").GetString()!.ShouldContain("włącz ponownie");
    }

    [Fact]
    public async Task Raporty_ewidencji_i_planu()
    {
        var s = await SetupAsync();
        var id = await SrodekAsync(s);
        await BodyAsync(await s.Api.PostAsync($"{Srodki}/odpisy", new { rok = 2026, miesiac = 4 }, s.Owner), HttpStatusCode.OK);

        async Task<JsonElement> RaportAsync(string kod, int rok, string token) =>
            await BodyAsync(await s.Api.PostAsync($"/api/v1/raporty/{kod}/wykonaj", new { parametry = new { rok = rok.ToString(CultureInfo.InvariantCulture) } }, token), HttpStatusCode.OK);
        static decimal Komorka(JsonElement raport, JsonElement wiersz, string klucz) =>
            Dec(wiersz[raport.GetProperty("kolumny").EnumerateArray().Select(k => k.GetProperty("klucz").GetString()).ToList().IndexOf(klucz)]);

        var ewidencja = await RaportAsync("srodki-trwale.ewidencja", 2026, s.Owner);
        var wiersz = ewidencja.GetProperty("wiersze").EnumerateArray().ShouldHaveSingleItem();
        (Komorka(ewidencja, wiersz, "wartoscPoczatkowa"), Komorka(ewidencja, wiersz, "odpisyRoku"), Komorka(ewidencja, wiersz, "umorzenie"), Komorka(ewidencja, wiersz, "wartoscNetto"))
            .ShouldBe((12000m, 300m, 300m, 11700m));
        (await RaportAsync("srodki-trwale.ewidencja", 2025, s.Owner)).GetProperty("wiersze").GetArrayLength().ShouldBe(0);
        (await RaportAsync("srodki-trwale.ewidencja", 2026, s.Other)).GetProperty("wiersze").GetArrayLength().ShouldBe(0);

        var plan = await RaportAsync("srodki-trwale.plan", 2026, s.Viewer);
        var p = plan.GetProperty("wiersze").EnumerateArray().ShouldHaveSingleItem();
        (Komorka(plan, p, "m03"), Komorka(plan, p, "m04"), Komorka(plan, p, "razem")).ShouldBe((0m, 300m, 2700m));

        // Zbyty w roku: wiersz zostaje w tym roku z datą, a w następnym znika.
        await BodyAsync(await s.Api.PostAsync($"{Srodki}/{id}/likwidacja", new { data = "2026-06-10", opis = "Zniszczony" }, s.Owner), HttpStatusCode.OK);
        (await RaportAsync("srodki-trwale.ewidencja", 2026, s.Owner)).GetProperty("wiersze")[0].EnumerateArray().Last().GetString().ShouldBe("Zlikwidowany");
        (await RaportAsync("srodki-trwale.ewidencja", 2027, s.Owner)).GetProperty("wiersze").GetArrayLength().ShouldBe(0);
    }
}
