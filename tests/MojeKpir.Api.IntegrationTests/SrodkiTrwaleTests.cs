using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 10a: ewidencja środków trwałych, plan amortyzacji i naliczenie odpisów do księgi (ADR-072).</summary>
public sealed class SrodkiTrwaleTests : IClassFixture<ApiFactory>
{
    private const string Srodki = "/api/v1/srodki-trwale";
    private readonly ApiFactory _factory;

    public SrodkiTrwaleTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.Zero));
    }

    private static object Karta(string numer = "ST/1", decimal stawka = 30m, string metoda = "liniowa", decimal wartosc = 12000m) => new
    {
        rodzaj = "SrodekTrwaly",
        numerInwentarzowy = numer,
        nazwa = "Laptop",
        symbolKst = "487",
        dataNabycia = "2026-03-01",
        dataPrzyjecia = "2026-03-10",
        dataWprowadzenia = "2026-03-15",
        wartoscPoczatkowa = K(wartosc),
        dowodNabycia = "FV 1/2026",
        metoda,
        stawkaWykazuProc = K(stawka),
    };

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync()
    {
        var api = new AuthApi(_factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(_factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static string K(decimal kwota) => kwota.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static decimal Dec(JsonElement e) => e.ValueKind == JsonValueKind.String ? decimal.Parse(e.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : e.GetDecimal();

    private static async Task<JsonElement> PostAsync(AuthApi api, string path, object body, string token, HttpStatusCode expected)
    {
        using var response = await api.PostAsync(path, body, token);
        return await JsonAsync(response, expected);
    }

    [Fact]
    public async Task Autoryzacja_i_izolacja_firm()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var srodek = await PostAsync(api, Srodki, Karta(), owner, HttpStatusCode.Created);
        var id = srodek.GetProperty("id").GetGuid();

        using (var anonim = await api.SendAsync(HttpMethod.Get, Srodki))
        {
            anonim.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        (await api.StatusOfAsync(HttpMethod.Get, Srodki, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Srodki, viewer, Karta("ST/2"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Srodki}/odpisy", viewer, new { rok = 2026, miesiac = 4 })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Srodki}/{id}/likwidacja", viewer, new { data = "2026-06-01", opis = "x" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Srodki}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Srodki}/{id}", other, Karta())).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Srodki}/{id}/zwieksz-wartosc", other, new { data = "2026-06-01", kwota = "10.00", opis = "x" })).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync(Srodki, other)).GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync($"{Srodki}/plan-amortyzacji?rok=2026", other)).GetProperty("pozycje").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Walidacja_karty_i_naliczenia()
    {
        var (api, owner, _, _) = await SetupAsync();

        var zlaStawka = await PostAsync(api, Srodki, Karta(stawka: 25m), owner, HttpStatusCode.BadRequest);
        zlaStawka.GetProperty("code").GetString().ShouldBe("st.karta_niepoprawna");
        await PostAsync(api, Srodki, Karta(metoda: "nieznana"), owner, HttpStatusCode.BadRequest);
        await PostAsync(api, $"{Srodki}/odpisy", new { rok = 1900, miesiac = 4 }, owner, HttpStatusCode.BadRequest);
        await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 13 }, owner, HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Srodki}/plan-amortyzacji?rok=1900", owner)).ShouldBe(HttpStatusCode.BadRequest);

        await PostAsync(api, Srodki, Karta(), owner, HttpStatusCode.Created);
        (await PostAsync(api, Srodki, Karta(), owner, HttpStatusCode.Conflict)).GetProperty("code").GetString().ShouldBe("st.numer_zajety");
        (await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 7 }, owner, HttpStatusCode.UnprocessableEntity))
            .GetProperty("code").GetString().ShouldBe("st.miesiac_w_przyszlosci");
    }

    [Fact]
    public async Task Naliczenie_odpisow_tworzy_zapis_w_ksiedze_idempotentnie_i_respektuje_zamkniety_okres()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var srodek = await PostAsync(api, Srodki, Karta(), owner, HttpStatusCode.Created);
        var id = srodek.GetProperty("id").GetGuid();
        var plan = srodek.GetProperty("plan");
        plan.GetArrayLength().ShouldBe(40);
        plan[0].GetProperty("miesiac").GetInt32().ShouldBe(4);
        Dec(plan[0].GetProperty("kwota")).ShouldBe(300m);

        var kwiecien = await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 4 }, owner, HttpStatusCode.OK);
        Dec(kwiecien.GetProperty("suma")).ShouldBe(300m);
        var wpisId = kwiecien.GetProperty("wpisKpirId").GetGuid();
        var wpis = (await api.GetJsonAsync($"/api/v1/kpir/wpisy/{wpisId}", viewer)).GetProperty("data");
        Dec(wpis.GetProperty("kwoty").GetProperty("pozostale_wydatki")).ShouldBe(300m);
        wpis.GetProperty("dataZdarzenia").GetString().ShouldBe("2026-04-30");

        var ponownie = await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 4 }, owner, HttpStatusCode.OK);
        ponownie.GetProperty("wpisKpirId").ValueKind.ShouldBe(JsonValueKind.Null);
        Dec(ponownie.GetProperty("suma")).ShouldBe(0m);

        var czerwiec = await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 6 }, owner, HttpStatusCode.OK);
        czerwiec.GetProperty("pominiete")[0].GetProperty("kod").GetString().ShouldBe("st.zalegly_odpis");

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/5/zamknij", owner)).ShouldBe(HttpStatusCode.OK);
        (await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 5 }, owner, HttpStatusCode.UnprocessableEntity))
            .GetProperty("code").GetString().ShouldBe("kpir.okres_zamkniety");

        var karta = await api.GetJsonAsync($"{Srodki}/{id}", viewer);
        Dec(karta.GetProperty("data").GetProperty("umorzenie")).ShouldBe(300m);
        var akcje = karta.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ToList();
        akcje.ShouldContain("plan");
        using var zmiana = await api.SendAsync(HttpMethod.Put, $"{Srodki}/{id}", Karta(wartosc: 13000m), owner);
        (await JsonAsync(zmiana, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.po_pierwszym_odpisie");
    }

    [Fact]
    public async Task Zawieszenie_dzialalnosci_wstrzymuje_odpisy_i_plan()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        await PostAsync(api, Srodki, Karta(), owner, HttpStatusCode.Created);
        await PostAsync(api, "/api/v1/firma/ulgi", new { rodzaj = "Zawieszenie", od = "2026-04-20", @do = "2026-06-10" }, owner, HttpStatusCode.Created);

        // Karta dodana już w czasie zawieszenia od razu pokazuje plan z przerwą.
        var druga = await PostAsync(api, Srodki, Karta("ST/2"), owner, HttpStatusCode.Created);
        druga.GetProperty("plan").EnumerateArray().Take(3).Select(p => p.GetProperty("miesiac").GetInt32()).ShouldBe([4, 6, 7]);

        foreach (var (miesiac, suma) in new[] { (4, 600m), (5, 0m), (6, 600m) })
        {
            var wynik = await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac }, owner, HttpStatusCode.OK);
            (Dec(wynik.GetProperty("suma")), wynik.GetProperty("pominiete").GetArrayLength()).ShouldBe((suma, 0));
        }

        var plan = await api.GetJsonAsync($"{Srodki}/plan-amortyzacji?rok=2026", viewer);
        Dec(plan.GetProperty("razem")[4]).ShouldBe(0m);
    }

    [Fact]
    public async Task Zwiekszenie_likwidacja_plan_roku_kst_i_metadane()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var id = (await PostAsync(api, Srodki, Karta(), owner, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var niskocenny = await PostAsync(api, Srodki, Karta("ST/2", metoda: "jednorazowa_niskocenna", wartosc: 8000m), owner, HttpStatusCode.Created);
        niskocenny.GetProperty("plan").GetArrayLength().ShouldBe(1);

        var zwiekszony = await PostAsync(api, $"{Srodki}/{id}/zwieksz-wartosc", new { data = "2026-04-20", kwota = "1200.00", opis = "Rozbudowa RAM FV 9/2026" }, owner, HttpStatusCode.OK);
        Dec(zwiekszony.GetProperty("wartosc")).ShouldBe(13200m);
        var zlikwidowany = await PostAsync(api, $"{Srodki}/{id}/likwidacja", new { data = "2026-06-10", opis = "Protokół 1/2026" }, owner, HttpStatusCode.OK);
        zlikwidowany.GetProperty("status").GetString().ShouldBe("Zlikwidowany");
        zlikwidowany.GetProperty("plan").GetArrayLength().ShouldBe(3);
        (await PostAsync(api, $"{Srodki}/{id}/sprzedaz", new { data = "2026-06-11", opis = "FV" }, owner, HttpStatusCode.UnprocessableEntity))
            .GetProperty("code").GetString().ShouldBe("st.zbyty");

        // Strata przy likwidacji jest kosztem dopiero po potwierdzeniu warunków i naliczeniu wszystkich odpisów; zapis powstaje raz.
        var koszt = $"{Srodki}/{id}/koszt-zbycia";
        (await api.StatusOfAsync(HttpMethod.Post, koszt, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, koszt, viewer, new { potwierdzamWarunki = true })).ShouldBe(HttpStatusCode.Forbidden);
        (await PostAsync(api, $"{Srodki}/{Guid.CreateVersion7()}/koszt-zbycia", new { }, owner, HttpStatusCode.NotFound)).GetProperty("code").GetString().ShouldBe("st.nie_istnieje");
        foreach (var miesiac in zlikwidowany.GetProperty("plan").EnumerateArray().Where(p => !p.GetProperty("zaksiegowano").GetBoolean()).Select(p => p.GetProperty("miesiacKsiegowania").GetInt32()).ToList())
        {
            (await PostAsync(api, koszt, new { potwierdzamWarunki = true }, owner, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.zalegly_odpis");
            await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac }, owner, HttpStatusCode.OK);
        }

        (await PostAsync(api, koszt, new { }, owner, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.potwierdz_warunki_straty");
        var ujety = await PostAsync(api, koszt, new { potwierdzamWarunki = true }, owner, HttpStatusCode.OK);
        Dec(ujety.GetProperty("kosztZbycia")).ShouldBe(Dec(ujety.GetProperty("wartoscNetto")));
        var wpis = ujety.GetProperty("wpisKpirZbyciaId").GetGuid();
        (await PostAsync(api, koszt, new { potwierdzamWarunki = true }, owner, HttpStatusCode.OK)).GetProperty("wpisKpirZbyciaId").GetGuid().ShouldBe(wpis);
        (await api.GetJsonAsync($"/api/v1/kpir/wpisy/{wpis}", owner)).GetRawText().ShouldContain("2026-06-10");

        var rok = await api.GetJsonAsync($"{Srodki}/plan-amortyzacji?rok=2026", viewer);
        Dec(rok.GetProperty("suma")).ShouldBe(300m + 330m + 330m + 8000m);
        (await api.GetJsonAsync($"{Srodki}?status=Zlikwidowany", viewer)).GetArrayLength().ShouldBe(1);

        var kst = await api.GetJsonAsync("/api/v1/kst?q=487", viewer);
        kst[0].GetProperty("stawki").EnumerateArray().Select(s => Dec(s.GetProperty("stawka"))).ShouldContain(30m);
        var metody = await api.GetJsonAsync($"{Srodki}/metody", viewer);
        metody.EnumerateArray().Select(m => m.GetProperty("kod").GetString()).ShouldContain("degresywna");
        var metadane = await api.GetJsonAsync($"{Srodki}/metadane", viewer);
        metadane.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("metoda");
        (await api.GetJsonAsync($"{Srodki}/metadane-listy", viewer)).GetProperty("columns").GetArrayLength().ShouldBeGreaterThan(5);

        var usuwany = (await PostAsync(api, Srodki, Karta("ST/3"), owner, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Srodki}/{usuwany}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Srodki}/{usuwany}", owner)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Po_odtworzeniu_kopii_naliczenie_nie_powtarza_odpisu()
    {
        const string haslo = "bardzo-dlugie-haslo-testowe-1";
        var (api, owner, _, _) = await SetupAsync();
        await PostAsync(api, Srodki, Karta("ST/1"), owner, HttpStatusCode.Created);
        var naliczone = await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 4 }, owner, HttpStatusCode.OK);
        naliczone.GetProperty("wpisKpirId").ValueKind.ShouldBe(JsonValueKind.String);

        var kopia = (await PostAsync(api, "/api/v1/kopie-zapasowe", new { haslo }, owner, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await _factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{kopia}/plik", null, owner);
        var (_, nowa) = await api.CreateFirmAsync(owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        using (var r = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, nowa))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        await _factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync(Srodki, nowa)).GetArrayLength().ShouldBe(1);
        var ponownie = await PostAsync(api, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 4 }, nowa, HttpStatusCode.OK);
        (ponownie.GetProperty("odpisy").GetArrayLength(), ponownie.GetProperty("wpisKpirId").ValueKind).ShouldBe((0, JsonValueKind.Null));
    }
}
