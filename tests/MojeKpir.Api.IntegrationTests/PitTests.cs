using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>PIT (09b, ADR-082): authz, zaliczki z księgi, zatwierdzanie i korekty, kwartały, straty, wpłaty, rozliczenie roczne, niezmienność, kopia.</summary>
public sealed class PitTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Zaliczki = "/api/v1/pit/zaliczki";
    private const string Odliczenia = "/api/v1/pit/odliczenia";
    private const string Straty = "/api/v1/pit/straty";
    private const string Wplaty = "/api/v1/pit/wplaty";
    private const string Roczne = "/api/v1/pit/rozliczenie-roczne";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other);

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static List<string> Ostrzezenia(JsonElement e) => [.. e.GetProperty("ostrzezenia").EnumerateArray().Select(x => x.GetString()!)];

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) => Tekst(await BodyAsync(r, expected), "code").ShouldBe(kod);

    private static async Task PoleAsync(HttpResponseMessage r, string pole) =>
        (await BodyAsync(r, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty(pole, out _).ShouldBeTrue(pole);

    private async Task<Stan> SetupAsync(string? forma = "Skala", string start = "2026-10-01")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = start, dataRozpoczeciaDzialalnosci = start,
        }, owner), HttpStatusCode.OK);
        if (forma is not null)
        {
            await BodyAsync(await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = start, wartosc = forma }, owner), HttpStatusCode.OK);
        }

        return new Stan(api, tenantId, owner, viewer.AccessToken, other);
    }

    private static async Task WpisAsync(Stan s, string data, string kolumna, string kwota)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy", new
        {
            dataZdarzenia = data, zbiorczy = false,
            teksty = new Dictionary<string, string>
            {
                ["numer_dowodu"] = $"D/{data}/{kwota}", ["opis_zdarzenia"] = "Zdarzenie", ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5, Warszawa",
            },
            kwoty = new Dictionary<string, string> { [kolumna] = kwota },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { ids = new[] { id } }, s.Owner), HttpStatusCode.OK);
    }

    private static Task<HttpResponseMessage> ZatwierdzAsync(Stan s, string okres, string? uzasadnienie = null, string? zaliczka = null, string? token = null) =>
        s.Api.PostAsync($"{Zaliczki}/{okres}/zatwierdz", new { uzasadnienie, zaliczka }, token ?? s.Owner);

    private static Task<JsonElement> ZaliczkaAsync(Stan s, string okres) => s.Api.GetJsonAsync($"{Zaliczki}/{okres}", s.Owner);

    private static Task<HttpResponseMessage> OdliczAsync(Stan s, object dane) => s.Api.PostAsync(Odliczenia, dane, s.Owner);

    private static async Task StanPoczatkowyAsync(Stan s, string zaliczki, params object[] straty)
    {
        var wartosci = new
        {
            przychodNarastajaco = "0", kosztyNarastajaco = "0", remanentPoczatkowy = "0", zaliczkiPitZaplacone = zaliczki, nadwyzkaVatDoPrzeniesienia = "0",
            skladkiSpoleczneZaplacone = "0", skladkiZdrowotneZaplacone = "0", straty,
        };
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, "/api/v1/firma/stan-poczatkowy", new { rok = 2026, wartosci }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Post, "/api/v1/firma/stan-poczatkowy/zatwierdz?rok=2026", null, s.Owner), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Authz_brak_tokena_rola_i_obca_firma()
    {
        var s = await SetupAsync();
        foreach (var url in new[] { Zaliczki, $"{Zaliczki}/2026-11", Odliczenia, Straty, Wplaty, Roczne, $"{Zaliczki}/metadane-listy" })
        {
            using var bez = await s.Api.SendAsync(HttpMethod.Get, url, null, null);
            bez.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, url);
            using var podglad = await s.Api.SendAsync(HttpMethod.Get, url, null, s.Viewer);
            podglad.StatusCode.ShouldBe(HttpStatusCode.OK, url);
        }

        var wplata = new { data = "2026-12-01", okres = "2026-11", kwota = "10.00" };
        var odliczenie = new { rok = 2026, rodzaj = "Ikze", kwota = "10.00" };
        await BodyAsync(await ZatwierdzAsync(s, "2026-11", token: s.Viewer), HttpStatusCode.Forbidden);
        await BodyAsync(await s.Api.PostAsync(Wplaty, wplata, s.Viewer), HttpStatusCode.Forbidden);
        await BodyAsync(await s.Api.PostAsync(Odliczenia, odliczenie, s.Viewer), HttpStatusCode.Forbidden);

        var w = Id(await BodyAsync(await s.Api.PostAsync(Wplaty, wplata, s.Owner), HttpStatusCode.OK));
        var o = Id(await BodyAsync(await OdliczAsync(s, odliczenie), HttpStatusCode.OK));
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Wplaty}/{w}", null, s.Other), HttpStatusCode.NotFound, "pit.wplata_nie_istnieje");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Odliczenia}/{o}", null, s.Other), HttpStatusCode.NotFound, "pit.odliczenie_nie_istnieje");
        (await s.Api.GetJsonAsync(Wplaty, s.Other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Zaliczki}/2026-11", null, s.Other), HttpStatusCode.UnprocessableEntity, "pit.przed_dzialalnoscia");
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Wplaty}/{w}", null, s.Owner), HttpStatusCode.NoContent);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Odliczenia}/{o}", null, s.Owner), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Zaliczki_narastaja_zatwierdzaja_sie_i_wymagaja_korekty_po_zmianie()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "50000.00");
        await WpisAsync(s, "2026-10-11", "pozostale_wydatki", "10000.00");
        await WpisAsync(s, "2026-11-10", "przychod_sprzedaz", "10000.00");
        await BodyAsync(await s.Api.PostAsync("/api/v1/zus/platnosci", new { data = "2026-11-19", miesiac = "2026-10", kwota = "1000.00", spoleczne = "1000.00" }, s.Owner), HttpStatusCode.OK);

        var pazdziernik = await ZaliczkaAsync(s, "2026-10");
        (Dec(pazdziernik, "dochod"), Dec(pazdziernik, "podstawa"), Dec(pazdziernik, "zaliczka"), Tekst(pazdziernik, "termin"), Tekst(pazdziernik, "status"))
            .ShouldBe((40000m, 40000m, 1200m, "2026-11-20", "Robocze"));
        var listopad = await ZaliczkaAsync(s, "2026-11");
        (Dec(listopad, "skladkiSpoleczne"), Dec(listopad, "podstawa"), Dec(listopad, "podatek"), Dec(listopad, "poprzednie"), Dec(listopad, "zaliczka"), Tekst(listopad, "termin"))
            .ShouldBe((1000m, 49000m, 2280m, 1200m, 1080m, "2026-12-21")); // 20 grudnia to niedziela
        Ostrzezenia(listopad).ShouldBe(["pit.ostrzezenie.kpir_otwarty"]);

        await KodAsync(await ZatwierdzAsync(s, "2026-12"), HttpStatusCode.UnprocessableEntity, "pit.okres_trwa");
        await KodAsync(await ZatwierdzAsync(s, "2026-10", zaliczka: "1.00"), HttpStatusCode.Conflict, "pit.zaliczka_zmieniona");
        Tekst(await BodyAsync(await ZatwierdzAsync(s, "2026-10", zaliczka: "1200.00"), HttpStatusCode.OK), "status").ShouldBe("Zatwierdzone");
        await KodAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.UnprocessableEntity, "pit.zaliczka_bez_zmian");
        await KodAsync(
            await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-11-01", wartosc = "Liniowy" }, s.Owner),
            HttpStatusCode.UnprocessableEntity, "pit.ustawienie_rok_rozliczony");

        await WpisAsync(s, "2026-10-20", "przychod_sprzedaz", "1000.00");
        Tekst(await ZaliczkaAsync(s, "2026-10"), "status").ShouldBe("WymagaKorekty");
        await PoleAsync(await ZatwierdzAsync(s, "2026-10"), "uzasadnienie");
        // Do czasu korekty listopad odejmuje zaliczkę zatwierdzoną, a nie nowe wyliczenie.
        Dec(await ZaliczkaAsync(s, "2026-11"), "poprzednie").ShouldBe(1200m);
        var korekta = await BodyAsync(await ZatwierdzAsync(s, "2026-10", "Dodatkowa sprzedaż"), HttpStatusCode.OK);
        (Tekst(korekta, "status"), korekta.GetProperty("wersja").GetInt32(), Dec(korekta, "zaliczka"), korekta.GetProperty("wersje").GetArrayLength()).ShouldBe(("Zatwierdzone", 2, 1320m, 2));
        Dec(await ZaliczkaAsync(s, "2026-11"), "poprzednie").ShouldBe(1320m);

        var lista = (await s.Api.GetJsonAsync($"{Zaliczki}?rok=2026", s.Owner)).GetProperty("items").EnumerateArray().Select(x => Tekst(x, "okres")).ToList();
        lista.ShouldBe(["2026-12", "2026-11", "2026-10"]);
        (await s.Api.GetJsonAsync($"{Zaliczki}?rok=2025", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await s.Api.GetJsonAsync("/api/v1/audyt?limit=100", s.Owner)).ToString().ShouldContain("pit-zaliczka");
    }

    [Fact]
    public async Task Za_zawieszony_miesiac_nie_ma_zaliczki_a_dochod_wchodzi_po_wznowieniu()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "40000.00");
        await WpisAsync(s, "2026-11-10", "przychod_sprzedaz", "10000.00");
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ulgi", new { rodzaj = "Zawieszenie", od = "2026-11-01", @do = "2026-11-30" }, s.Owner), HttpStatusCode.Created);

        Dec(await ZaliczkaAsync(s, "2026-10"), "zaliczka").ShouldBe(1200m);
        var listopad = await ZaliczkaAsync(s, "2026-11");
        (Dec(listopad, "zaliczka"), Dec(listopad, "doZaplaty")).ShouldBe((0m, 0m));
        Ostrzezenia(listopad).ShouldContain("pit.ostrzezenie.zawieszenie");
        await KodAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.UnprocessableEntity, "pit.okres_zawieszenia");
        var grudzien = await ZaliczkaAsync(s, "2026-12");
        (Dec(grudzien, "poprzednie"), Dec(grudzien, "zaliczka")).ShouldBe((1200m, 1200m));
    }

    [Fact]
    public async Task Liniowy_kwartalnie_odlicza_zdrowotna_do_limitu()
    {
        var s = await SetupAsync("Liniowy");
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/okres-zaliczek-pit", new { odDnia = "2026-10-01", wartosc = "Kwartalny" }, s.Owner), HttpStatusCode.OK);
        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "100000.00");
        await BodyAsync(
            await s.Api.PostAsync("/api/v1/zus/platnosci", new { data = "2026-11-19", miesiac = "2026-10", kwota = "20000.00", zdrowotna = "20000.00" }, s.Owner), HttpStatusCode.OK);
        var q = await ZaliczkaAsync(s, "2026-Q4");
        (Dec(q, "skladkaZdrowotna"), Dec(q, "podstawa"), Dec(q, "zaliczka"), Tekst(q, "termin")).ShouldBe((14100m, 85900m, 16321m, "2027-01-20"));
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Zaliczki}/2026-10", null, s.Owner), HttpStatusCode.BadRequest, "pit.okres");

        // IKZE przy podatku liniowym działa dopiero w zeznaniu.
        await PoleAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Ikze", kwota = "5000.00", odMiesiaca = 10 }), "odMiesiaca");
        await PoleAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "InneOdDochodu", kwota = "5000.00" }), "rodzaj");
        await BodyAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Ikze", kwota = "5000.00" }), HttpStatusCode.OK);
        Dec(await ZaliczkaAsync(s, "2026-Q4"), "zaliczka").ShouldBe(16321m);
        (Dec(await s.Api.GetJsonAsync($"{Roczne}?rok=2026", s.Owner), "podatek")).ShouldBe(15371m);
    }

    [Fact]
    public async Task Strata_ma_limit_roczny_a_rozliczenie_uwzglednia_wplaty_i_stan_poczatkowy()
    {
        var s = await SetupAsync();
        await StanPoczatkowyAsync(s, "500.00", new { rok = 2024, kwota = "20000.00", odliczono = "15000.00" }, new { rok = 2020, kwota = "9000.00", odliczono = "0" });
        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "60000.00");
        var straty = (await s.Api.GetJsonAsync(Straty, s.Owner)).GetProperty("items");
        straty.EnumerateArray().Select(x => (x.GetProperty("rok").GetInt32(), Dec(x, "pozostalo"), Dec(x, "limitWRoku"))).ShouldBe([(2024, 5000m, 5000m), (2020, 9000m, 0m)]);

        await PoleAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Strata", kwota = "5000.01", rokStraty = 2024 }), "kwota");
        await PoleAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Strata", kwota = "1.00", rokStraty = 2023 }), "rokStraty");
        await PoleAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Strata", kwota = "1.00" }), "rokStraty");
        await PoleAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Nieznane", kwota = "1.00" }), "rodzaj");
        await BodyAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Strata", kwota = "5000.00", rokStraty = 2024, odMiesiaca = 11 }), HttpStatusCode.OK);
        await PoleAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Strata", kwota = "0.01", rokStraty = 2024 }), "kwota");
        await BodyAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "InneOdPodatku", kwota = "1112.04" }), HttpStatusCode.OK);

        (Dec(await ZaliczkaAsync(s, "2026-10"), "straty"), Dec(await ZaliczkaAsync(s, "2026-10"), "zaliczka")).ShouldBe((0m, 3100m)); // 3600 minus 500 ze stanu początkowego
        var listopad = await ZaliczkaAsync(s, "2026-11");
        (Dec(listopad, "straty"), Dec(listopad, "podatek"), Dec(listopad, "zaliczka")).ShouldBe((5000m, 3000m, 0m));

        await PoleAsync(await s.Api.PostAsync(Wplaty, new { data = "2026-12-21", okres = "2026-10", kwota = "1.00" }, s.Owner), "data");
        await PoleAsync(await s.Api.PostAsync(Wplaty, new { data = "2026-12-01", okres = "2026-Q5", kwota = "1.00" }, s.Owner), "okres");
        await PoleAsync(await s.Api.PostAsync(Wplaty, new { data = "2026-12-01", okres = "2026-10", kwota = "0" }, s.Owner), "kwota");
        await BodyAsync(await s.Api.PostAsync(Wplaty, new { data = "2026-11-20", okres = "2026-10", kwota = "3100.00" }, s.Owner), HttpStatusCode.OK);
        Dec(await ZaliczkaAsync(s, "2026-10"), "doZaplaty").ShouldBe(0m);

        var r = await s.Api.GetJsonAsync($"{Roczne}?rok=2026", s.Owner);
        (Dec(r, "podatekObliczony"), Dec(r, "odliczeniaOdPodatku"), Dec(r, "podatek"), Dec(r, "wplacono"), Dec(r, "doZaplaty"), Dec(r, "nadplata"), Tekst(r, "termin"))
            .ShouldBe((3000m, 1112.04m, 1888m, 3600m, 0m, 1712m, "2027-04-30"));
        Ostrzezenia(r).ShouldContain("pit.ostrzezenie.rok_w_toku");
        var raport = await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/pit.zeznanie/wykonaj", new { parametry = new { rok = "2026" } }, s.Owner), HttpStatusCode.OK);
        raport.ToString().ShouldContain("1712");
    }

    [Fact]
    public async Task Brak_formy_i_bledny_okres_daja_czytelny_blad()
    {
        var s = await SetupAsync(null);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Zaliczki}/2026-11", null, s.Owner), HttpStatusCode.UnprocessableEntity, "pit.brak_formy");
        foreach (var okres in new[] { "2026-99", "2026", "2026-Q9", "abc" })
        {
            await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Zaliczki}/{okres}", null, s.Owner), HttpStatusCode.BadRequest, "pit.okres");
        }

        await KodAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Ikze", kwota = "1.00" }), HttpStatusCode.UnprocessableEntity, "pit.brak_formy");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Zaliczki}/2025-11", null, s.Owner), HttpStatusCode.UnprocessableEntity, "pit.przed_dzialalnoscia");
    }

    [Fact]
    public async Task Baza_chroni_zatwierdzone_zaliczki_metadane_i_kopia()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "40000.00");
        await BodyAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync(Wplaty, new { data = "2026-11-19", okres = "2026-10", kwota = "1200.00" }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await OdliczAsync(s, new { rok = 2026, rodzaj = "Ikze", kwota = "100.00" }), HttpStatusCode.OK);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var sql in new[] { "UPDATE pit_zaliczki SET zaliczka = 0", "DELETE FROM pit_zaliczki" })
            {
                (await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501", sql);
            }
        }

        foreach (var url in new[] { Zaliczki, Odliczenia, Wplaty })
        {
            (await s.Api.GetJsonAsync($"{url}/metadane-listy", s.Owner)).ToString().ShouldNotContain("\"pit.pole.");
            (await s.Api.GetJsonAsync($"{url}/metadane-formularza", s.Owner)).ToString().ShouldNotContain("\"pit.");
        }

        (await s.Api.GetJsonAsync($"{Straty}/metadane-listy", s.Owner)).ToString().ShouldNotContain("\"pit.pole.");

        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Owner);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());
        var r = await s.Api.GetJsonAsync($"{Zaliczki}/2026-10", docelowy);
        (Tekst(r, "status"), Dec(r, "zaliczka"), Dec(r, "zaplacono")).ShouldBe(("Zatwierdzone", 1200m, 1200m));
        (await s.Api.GetJsonAsync(Odliczenia, docelowy)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }
}
