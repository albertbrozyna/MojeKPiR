using System.Globalization;
using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Symulator zakupu (etap 21, ADR-110): authz, walidacja, metody i finansowania, pojazd, leasing za krótki.</summary>
public sealed class SymulacjaZakupuTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/symulacje/zakup";
    private static readonly string[] SamPit = ["pit.odczyt"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other);

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static List<JsonElement> Lista(JsonElement e, string pole) => [.. e.GetProperty(pole).EnumerateArray()];

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<Stan> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 21, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-01-01" }, owner), HttpStatusCode.OK);
        foreach (var (rodzaj, wartosc) in new[] { ("status-vat", "CzynnyPodatnik"), ("forma-opodatkowania", "Liniowy") })
        {
            await BodyAsync(await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{rodzaj}", new { odDnia = "2026-01-01", wartosc }, owner), HttpStatusCode.OK);
        }

        return new Stan(api, tenant, owner, viewer.AccessToken, other);
    }

    private static Dictionary<string, object?> Komputer(params (string Pole, object? Wartosc)[] zmiany)
    {
        var d = new Dictionary<string, object?>
        {
            ["data"] = "2026-06-10", ["cenaNetto"] = "20000", ["stawkaVat"] = "23", ["symbolKst"] = "487", ["lata"] = 5, ["przychod"] = "300000", ["koszty"] = "60000",
        };
        foreach (var (pole, wartosc) in zmiany)
        {
            d[pole] = wartosc;
        }

        return d;
    }

    private static async Task<JsonElement> SymulujAsync(Stan s, object dane, HttpStatusCode kod = HttpStatusCode.OK, string? token = null) => await BodyAsync(await s.Api.PostAsync(Url, dane, token ?? s.Owner), kod);

    private static async Task BladAsync(Stan s, string pole, params (string, object?)[] zmiany)
    {
        var bledy = (await SymulujAsync(s, Komputer(zmiany), HttpStatusCode.BadRequest)).GetProperty("errors");
        bledy.TryGetProperty(pole, out var teksty).ShouldBeTrue($"{pole}: {bledy}");
        teksty[0].GetString()!.ShouldNotStartWith("symzakup.");
    }

    [Fact]
    public async Task Porownuje_metody_i_finansowania_na_formie_firmy()
    {
        var s = await SetupAsync();
        var w = await SymulujAsync(s, Komputer(
            ("kredytRaty", 24), ("kredytOprocentowanie", "10"), ("leasingRaty", 24), ("leasingOprocentowanie", "10"), ("leasingWplata", "10"), ("leasingWykup", "1")), token: s.Viewer);
        (Tekst(w, "forma"), Dec(w, "cenaBrutto"), Dec(w, "stawkaAmortyzacji")).ShouldBe(("Liniowy", 24_600m, 30m));
        var warianty = Lista(w, "warianty");
        warianty.Select(x => Tekst(x, "finansowanie")).Distinct().ShouldBe(["gotowka", "kredyt", "leasing_operacyjny", "leasing_finansowy"], ignoreOrder: true);
        warianty.Select(x => Dec(x, "kosztPoPodatkach")).ShouldBeInOrder();

        // Jednorazowo: cały koszt w roku zakupu, 19% podatku i 4,9% składki zdrowotnej (pomniejszone o niższe odliczenie tej składki).
        var jednorazowo = warianty.Single(x => Tekst(x, "finansowanie") == "gotowka" && Tekst(x, "metoda") == "jednorazowa_art_22k_ust_14");
        (Dec(jednorazowo, "zaplata"), Dec(jednorazowo, "vatOdliczony"), Dec(jednorazowo, "koszt")).ShouldBe((24_600m, 4_600m, 20_000m));
        Dec(jednorazowo, "mniejZdrowotnej").ShouldBe(980m);
        Dec(Lista(jednorazowo, "lata")[0], "koszt").ShouldBe(20_000m);
        Lista(jednorazowo, "uwagi")[0].GetString()!.ShouldContain("Fabrycznie nowy");

        var liniowa = warianty.Single(x => Tekst(x, "finansowanie") == "gotowka" && Tekst(x, "metoda") == "liniowa");
        Dec(Lista(liniowa, "lata")[0], "koszt").ShouldBe(3_000m); // 20 000 × 30% / 12 × 6 miesięcy (lipiec–grudzień)
        Dec(liniowa, "koszt").ShouldBe(20_000m);

        var operacyjny = warianty.Single(x => Tekst(x, "finansowanie") == "leasing_operacyjny");
        operacyjny.GetProperty("metoda").ValueKind.ShouldBe(JsonValueKind.Null);
        Dec(operacyjny, "koszt").ShouldBe(Dec(operacyjny, "zaplata") - Dec(operacyjny, "vatOdliczony"));

        // Metoda do 10 000 zł odpada, a używanej rzeczy nie da się odpisać metodą dla nowych.
        Lista(w, "pominiete").ShouldContain(p => Tekst(p, "metoda") != null && Tekst(p, "powod")!.Length > 0);
        Lista(await SymulujAsync(s, Komputer(("uzywany", true))), "warianty").ShouldNotContain(x => Tekst(x, "metoda") == "jednorazowa_art_22k_ust_14");
    }

    [Fact]
    public async Task Za_krotki_leasing_operacyjny_jest_pominiety_z_powodem()
    {
        var s = await SetupAsync();

        // Stawka 30% → 40 miesięcy; 40% z nich to 16.
        var w = await SymulujAsync(s, Komputer(("leasingRaty", 15), ("leasingOprocentowanie", "0")));
        Lista(w, "warianty").ShouldNotContain(x => Tekst(x, "finansowanie") == "leasing_operacyjny");
        Lista(w, "pominiete").ShouldContain(p => Tekst(p, "powod")!.Contains("16", StringComparison.Ordinal));
        Lista(await SymulujAsync(s, Komputer(("leasingRaty", 16), ("leasingOprocentowanie", "0"))), "warianty").ShouldContain(x => Tekst(x, "finansowanie") == "leasing_operacyjny");
    }

    [Fact]
    public async Task Samochod_osobowy_ma_polowe_vat_i_limit_a_ryczalt_nie_obniza_podatku()
    {
        var s = await SetupAsync();
        await BladAsync(s, "rodzajPojazdu", ("symbolKst", "741"));
        await BladAsync(s, "naped", ("symbolKst", "741"), ("rodzajPojazdu", "osobowy"));
        var auto = new (string, object?)[] { ("symbolKst", "741"), ("rodzajPojazdu", "osobowy"), ("naped", "spalinowy_hybrydowy"), ("emisjaCo2", 120), ("cenaNetto", "200000"), ("lata", 6) };
        var w = await SymulujAsync(s, Komputer(auto));
        var liniowa = Lista(w, "warianty").Single(x => Tekst(x, "metoda") == "liniowa");
        (Dec(liniowa, "vatOdliczony"), Dec(liniowa, "koszt")).ShouldBe((23_000m, 100_000m), $"{liniowa}");
        var ryczalt = await SymulujAsync(s, Komputer([.. auto, ("forma", "Ryczalt")]));
        Lista(ryczalt, "warianty").ShouldAllBe(x => Dec(x, "mniejPodatku") == 0m && Dec(x, "mniejZdrowotnej") == 0m);
    }

    [Fact]
    public async Task Uprawnienia_walidacja_i_metadane()
    {
        var s = await SetupAsync();
        using (var bez = await s.Api.PostAsync(Url, Komputer()))
        {
            bez.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant);
        (await s.Api.StatusOfAsync(HttpMethod.Post, Url, czlonek.AccessToken, Komputer())).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/metadane-formularza", czlonek.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Bez dostępu do ewidencji środków trwałych powód pominięcia nie podaje kwot z ewidencji.
        var rola = (await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "Sam PIT", uprawnienia = SamPit }, s.Owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        Lista(await SymulujAsync(s, Komputer(), token: czlonek.AccessToken), "pominiete").ShouldAllBe(p => Tekst(p, "powod") == "Zakup nie spełnia warunków tej metody (wartość lub roczny limit).");

        // Ustawienia drugiej firmy są jej własne: bez formy i statusu VAT trzeba je podać.
        var obca = (await SymulujAsync(s, Komputer(), HttpStatusCode.BadRequest, s.Other)).GetProperty("errors");
        (obca.TryGetProperty("forma", out _), obca.TryGetProperty("odliczamVat", out _)).ShouldBe((true, true));

        await BladAsync(s, "cenaNetto", ("cenaNetto", "0"));
        await BladAsync(s, "symbolKst", ("symbolKst", "999"));
        await BladAsync(s, "stawkaAmortyzacji", ("stawkaAmortyzacji", "99"));
        await BladAsync(s, "lata", ("lata", 11));
        await BladAsync(s, "kredytRaty", ("kredytRaty", 55), ("kredytOprocentowanie", "5"));
        await BladAsync(s, "kredytOprocentowanie", ("kredytRaty", 12));
        await BladAsync(s, "leasingWykup", ("leasingRaty", 24), ("leasingOprocentowanie", "5"), ("leasingWplata", "60"), ("leasingWykup", "40"));
        await BladAsync(s, "przychod", ("przychod", null));

        var meta = await s.Api.GetJsonAsync($"{Url}/metadane-formularza", s.Viewer);
        (Tekst(meta, "forma"), meta.GetProperty("odliczamVat").GetBoolean(), Tekst(meta, "dzis")).ShouldBe(("Liniowy", true, "2026-12-21"));
        Lista(meta, "pola").Single(p => Tekst(p, "name") == "rodzajPojazdu").GetProperty("options").GetArrayLength().ShouldBeGreaterThan(2);
    }
}
