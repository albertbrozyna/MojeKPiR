using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Kpir;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>
/// Etap 07a-0: wzór KPiR i słowniki jako dane reguł (V-01, V-18). Wartości referencyjne wprost z rozporządzenia
/// (Dz.U. 2025 poz. 1299 — 19 kolumn; Dz.U. 2019 poz. 2544 — 17 kolumn dla roku 2025) i schematu JPK_PKPIR (3).
/// </summary>
public sealed class KpirWzorTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Wzor = "/api/v1/kpir/wzor";
    private const string Slowniki = "/api/v1/kpir/slowniki";

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, string Bezfirmy)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var bezFirmy = await api.RegisterAndLoginAsync();
        return (api, token, viewer.AccessToken, otherToken, bezFirmy.AccessToken);
    }

    private static async Task<JsonElement> GetAsync(AuthApi api, string path, string token, string language)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.AcceptLanguage.ParseAdd(language);
        using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Authz_i_walidacja()
    {
        var (api, owner, viewer, _, bezFirmy) = await SetupAsync();

        foreach (var url in new[] { Wzor, Slowniki })
        {
            (await api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await api.StatusOfAsync(HttpMethod.Get, url, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden, url);
            (await api.StatusOfAsync(HttpMethod.Get, $"{url}?naDzien=2026-03-01", viewer)).ShouldBe(HttpStatusCode.OK, url);
            (await api.StatusOfAsync(HttpMethod.Get, $"{url}?naDzien=1999-12-31", owner)).ShouldBe(HttpStatusCode.BadRequest, url);
            (await api.StatusOfAsync(HttpMethod.Get, $"{url}?naDzien=2201-01-01", owner)).ShouldBe(HttpStatusCode.BadRequest, url);
            (await api.StatusOfAsync(HttpMethod.Get, $"{url}?naDzien=nie-data", owner)).ShouldBe(HttpStatusCode.BadRequest, url);
            (await api.StatusOfAsync(HttpMethod.Post, url, owner, new { })).ShouldBe(HttpStatusCode.MethodNotAllowed, url);
        }

        // Przed pierwszym wzorem w danych (pokrycie: rok bieżący i poprzedni — Q-06) — brak reguły to błąd, nie wartość domyślna.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Wzor}?naDzien=2024-12-31", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Slowniki}?naDzien=2025-12-31", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wzor_2026_ma_19_kolumn_wg_rozporzadzenia_i_mapowanie_na_JPK_PKPIR_3()
    {
        var (api, owner, _, other, _) = await SetupAsync();

        var wzor = await GetAsync(api, $"{Wzor}?naDzien=2026-01-01", owner, "pl");
        wzor.GetProperty("wersja").GetString().ShouldBe("2026");
        wzor.GetProperty("strukturaJpk").GetString().ShouldBe("JPK_PKPIR (3)");
        wzor.GetProperty("obowiazujeOd").GetString().ShouldBe("2026-01-01");
        wzor.GetProperty("zrodlo").GetProperty("akt").GetString()!.ShouldContain("Dz.U. 2025 poz. 1299");
        var pola = wzor.GetProperty("pola").EnumerateArray().ToList();
        pola.Select(p => p.GetProperty("kolumna").GetInt32()).Distinct().ShouldBe(Enumerable.Range(1, 19));

        JsonElement Pole(string kod) => pola.Single(p => p.GetProperty("kod").GetString() == kod);
        string[] Jpk(string kod) => [.. Pole(kod).GetProperty("polaJpk").EnumerateArray().Select(j => j.GetString()!)];

        // Kolumny 3 i 5 nowe od 2026; numeracja JPK (wzór 2019) ≠ numery kolumn.
        Pole("numer_ksef").GetProperty("kolumna").GetInt32().ShouldBe(3);
        Jpk("numer_ksef").ShouldBe(["K_3B"]);
        Pole("numer_dowodu").GetProperty("kolumna").GetInt32().ShouldBe(4);
        Jpk("numer_dowodu").ShouldBe(["K_3A"]);
        Jpk("identyfikator_podatkowy").ShouldBe(["K_4A", "K_4B"]);
        Pole("kontrahent_nazwa").GetProperty("pustyGdyIdentyfikator").GetBoolean().ShouldBeTrue();
        Pole("przychod_razem").GetProperty("kolumna").GetInt32().ShouldBe(11);
        Pole("przychod_razem").GetProperty("sumaZ").EnumerateArray().Select(s => s.GetString()).ShouldBe(["przychod_sprzedaz", "przychod_pozostaly"]);
        Pole("wydatki_razem").GetProperty("kolumna").GetInt32().ShouldBe(16);
        Jpk("wydatki_razem").ShouldBe(["K_14"]);
        Jpk("kolumna_wolna").ShouldBe(["K_15"]);
        Pole("koszty_br_wartosc").GetProperty("kolumna").GetInt32().ShouldBe(18);
        Pole("koszty_br_wartosc").GetProperty("sumowanie").GetString().ShouldBe("Roczne");
        Jpk("uwagi").ShouldBe(["K_17"]);
        // Objaśnienie 1: przy zapisach zbiorczych nie wypełnia się kolumn 3–7.
        pola.Where(p => p.GetProperty("pustyDlaZapisowZbiorczych").GetBoolean()).Select(p => p.GetProperty("kolumna").GetInt32()).ShouldBe([3, 4, 5, 6, 7]);
        // Objaśnienie 19: po miesiącu sumuje się kolumny 9–16.
        pola.Where(p => p.GetProperty("sumowanie").GetString() == "Miesieczne").Select(p => p.GetProperty("kolumna").GetInt32()).ShouldBe(Enumerable.Range(9, 8));

        // Etykiety w języku użytkownika: brzmienie wzoru po polsku, angielskie robocze.
        Pole("numer_ksef").GetProperty("etykieta").GetString()!.ShouldContain("Krajowego Systemu e-Faktur");
        Pole("przychod_sprzedaz").GetProperty("grupaEtykieta").GetString().ShouldBe("Przychód");
        var en = await GetAsync(api, $"{Wzor}?naDzien=2026-01-01", owner, "en");
        en.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("kod").GetString() == "uwagi").GetProperty("etykieta").GetString().ShouldBe("Remarks");

        // Dane globalne (bez tenant_id): inna firma widzi ten sam wzór.
        (await GetAsync(api, $"{Wzor}?naDzien=2026-01-01", other, "pl")).GetProperty("pola").GetArrayLength().ShouldBe(pola.Count);
    }

    [Fact]
    public async Task Dla_roku_2025_obowiazuje_wzor_2019_z_17_kolumnami_bez_mapowania_JPK()
    {
        var (api, owner, _, _, _) = await SetupAsync();

        var wzor = await GetAsync(api, $"{Wzor}?naDzien=2025-12-31", owner, "pl");
        wzor.GetProperty("wersja").GetString().ShouldBe("2019");
        wzor.GetProperty("strukturaJpk").ValueKind.ShouldBe(JsonValueKind.Null);
        wzor.GetProperty("obowiazujeDo").GetString().ShouldBe("2025-12-31");
        var pola = wzor.GetProperty("pola").EnumerateArray().ToList();
        pola.Select(p => p.GetProperty("kolumna").GetInt32()).Distinct().Count().ShouldBe(17);
        pola.ShouldNotContain(p => p.GetProperty("kod").GetString() == "numer_ksef");
        pola.Single(p => p.GetProperty("kod").GetString() == "przychod_razem").GetProperty("kolumna").GetInt32().ShouldBe(9);
        pola.Where(p => p.GetProperty("pustyDlaZapisowZbiorczych").GetBoolean()).Select(p => p.GetProperty("kolumna").GetInt32()).ShouldBe([3, 4, 5]);
        pola.ShouldAllBe(p => p.GetProperty("polaJpk").GetArrayLength() == 0);
    }

    [Fact]
    public async Task Slowniki_2026_wg_rozporzadzenia()
    {
        var (api, owner, _, _, _) = await SetupAsync();

        var s = await GetAsync(api, $"{Slowniki}?naDzien=2026-06-30", owner, "pl");
        var podstawy = s.GetProperty("podstawyDowoduWewnetrznego").EnumerateArray().ToList();
        podstawy.Count.ShouldBe(8); // § 8 ust. 2 pkt 1–8 — zamknięta lista
        var podroz = podstawy.Single(p => p.GetProperty("kod").GetString() == "podroz_sluzbowa");
        podroz.GetProperty("wymaganePola").GetArrayLength().ShouldBe(7); // § 8 ust. 3
        podroz.GetProperty("jednostka").GetString()!.ShouldContain("§ 8 ust. 2 pkt 4");
        s.GetProperty("przyczynySpisuZNatury").GetArrayLength().ShouldBe(9); // § 20 ust. 1 i 3
        var termin = s.GetProperty("terminyZapisow").EnumerateArray().Single(t => t.GetProperty("kod").GetString() == "przychod_z_faktur_i_raportow_fiskalnych");
        termin.GetProperty("dzien").GetInt32().ShouldBe(20); // § 11 ust. 2
        termin.GetProperty("etykieta").GetString()!.ShouldContain("do 20. dnia");
        s.GetProperty("spisTerminWycenyDni").GetInt32().ShouldBe(14); // § 22 ust. 7
    }

    [Fact]
    public async Task Reguly_KPiR_sa_zweryfikowane_i_dzialaja_w_trybie_produkcyjnym()
    {
        using var scope = factory.Services.CreateScope();
        var store = scope.ServiceProvider.GetRequiredService<IRuleStore>();
        var kpir = await store.ListAsync("kpir.", TestContext.Current.CancellationToken);
        kpir.Count.ShouldBe(26); // 6 rekordów z 07a-0 + 6 z 07b-2 (metody wyceny, rozliczenie roczne, przyczyny i termin wyceny dla lat 2020–2025) + 1 z 07c (reguła kpir.jpk_pkpir) + 2 z 07b-1 (rodzaje pozycji ewidencji sprzedaży, metoda kasowa) + 1 z 07c-2 (metoda kasowa 2025) + 2 z 07a-2 (reguły księgowania: wzór 2019 i 2026) + 2 z 05b-1 (reguły księgowania korekt) + 1 z 05c (reguła księgowania zakupów 2026) + 1 z 05c-2 (reguła księgowania korekt zakupu) + 1 z 11a-2 (reguły księgowania różnic kursowych) + 1 z 10c-4 (kpir.jpk_pkpir_obowiazek) + 1 z 11k (reguły księgowania w dniu zapłaty) + 1 z 07b-3 (dni spisu z natury)
        kpir.ShouldAllBe(w => w.Status == MojeKpir.Domain.Reguly.StatusReguly.Zweryfikowana && w.ZweryfikowanoDnia != null);

        var resolver = scope.ServiceProvider.GetRequiredService<IRuleSetResolver>();
        var reguly = await resolver.ForAsync(new DateOnly(2026, 1, 1), TestContext.Current.CancellationToken);
        var wzor = reguly.Get(KpirRuleKeys.Wzor);
        wzor.IsSuccess.ShouldBeTrue();
        wzor.Value.Waliduj().IsSuccess.ShouldBeTrue();
        wzor.Value.Pole("numer_ksef")!.Rodzaj.ShouldBe(RodzajPolaKpir.NumerKsef);
        reguly.Get(KpirRuleKeys.TerminyZapisow).Value.ShouldContain(t => t.Rodzaj == RodzajTerminuZapisuKpir.PoZakonczeniuDnia);
        (await resolver.ForAsync(new DateOnly(2025, 6, 1), TestContext.Current.CancellationToken)).Get(KpirRuleKeys.Wzor).Value.Waliduj().IsSuccess.ShouldBeTrue();
    }
}
