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

/// <summary>ZUS (09a, ADR-081): authz, składki od dochodu z księgi, ulgi, zatwierdzanie i korekty, wpłaty, rozliczenie roczne, niezmienność, kopia.</summary>
public sealed class ZusTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Skladki = "/api/v1/zus/skladki";
    private const string Ustawienia = "/api/v1/zus/ustawienia";
    private const string Platnosci = "/api/v1/zus/platnosci";
    private const string Roczne = "/api/v1/zus/zdrowotna/rozliczenie-roczne";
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

    private static async Task PrzychodRyczaltuAsync(Stan s, string data, string kwota)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/ewidencja-przychodow", new
        {
            dataPrzychodu = data, numerDowodu = $"D/{data}", kwoty = new Dictionary<string, string> { ["12"] = kwota },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync("/api/v1/ewidencja-przychodow/zaksieguj", new { ids = new[] { id } }, s.Owner), HttpStatusCode.OK);
    }

    private static async Task<JsonElement> UstawAsync(Stan s, object dane) => await BodyAsync(await s.Api.PostAsync(Ustawienia, dane, s.Owner), HttpStatusCode.OK);

    private static Task<HttpResponseMessage> UlgaAsync(Stan s, string rodzaj, string od, string? @do) => s.Api.PostAsync("/api/v1/firma/ulgi", new { rodzaj, od, @do }, s.Owner);

    private static Task<HttpResponseMessage> ZatwierdzAsync(Stan s, string miesiac, string? uzasadnienie = null, string? razem = null, string? token = null) =>
        s.Api.PostAsync($"{Skladki}/{miesiac}/zatwierdz", new { uzasadnienie, razem }, token ?? s.Owner);

    private static Task<JsonElement> MiesiacAsync(Stan s, string miesiac) => s.Api.GetJsonAsync($"{Skladki}/{miesiac}", s.Owner);

    [Fact]
    public async Task Authz_brak_tokena_rola_i_obca_firma()
    {
        var s = await SetupAsync();
        foreach (var url in new[] { Skladki, $"{Skladki}/2026-11", Ustawienia, Platnosci, Roczne, $"{Skladki}/metadane-listy" })
        {
            using var bez = await s.Api.SendAsync(HttpMethod.Get, url, null, null);
            bez.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, url);
            using var podglad = await s.Api.SendAsync(HttpMethod.Get, url, null, s.Viewer);
            podglad.StatusCode.ShouldBe(HttpStatusCode.OK, url);
        }

        await BodyAsync(await ZatwierdzAsync(s, "2026-11", token: s.Viewer), HttpStatusCode.Forbidden);
        await BodyAsync(await s.Api.PostAsync(Ustawienia, new { obowiazujeOd = "2026-10-01" }, s.Viewer), HttpStatusCode.Forbidden);
        await BodyAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-12-01", miesiac = "2026-11", kwota = "10.00" }, s.Viewer), HttpStatusCode.Forbidden);

        var ustawienie = Id(await UstawAsync(s, new { obowiazujeOd = "2026-10-01" }));
        var wplata = Id(await BodyAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-12-01", miesiac = "2026-11", kwota = "10.00" }, s.Owner), HttpStatusCode.OK));
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Ustawienia}/{ustawienie}", null, s.Other), HttpStatusCode.NotFound, "zus.ustawienia_nie_istnieja");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Platnosci}/{wplata}", null, s.Other), HttpStatusCode.NotFound, "zus.platnosc_nie_istnieje");
        (await s.Api.GetJsonAsync(Platnosci, s.Other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Skladki}/2026-11", null, s.Other), HttpStatusCode.UnprocessableEntity, "zus.przed_dzialalnoscia");
    }

    [Fact]
    public async Task Skladki_licza_sie_z_ksiegi_zatwierdzaja_i_wymagaja_korekty_po_zmianie()
    {
        var s = await SetupAsync();
        await UstawAsync(s, new { obowiazujeOd = "2026-10-01", dobrowolneChorobowe = true });
        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "10000.00");
        await WpisAsync(s, "2026-10-11", "pozostale_wydatki", "2000.00");

        var pazdziernik = await MiesiacAsync(s, "2026-10"); // pierwszy miesiąc: brak dochodu z miesiąca poprzedniego
        (Tekst(pazdziernik, "status"), Tekst(pazdziernik, "wariant"), Dec(pazdziernik, "spoleczneRazem"), Dec(pazdziernik, "zdrowotna"), Dec(pazdziernik, "razem"), Tekst(pazdziernik, "termin"))
            .ShouldBe(("Robocze", "Pelny", 1788.29m, 432.54m, 2359.30m, "2026-11-20"));
        var listopad = await MiesiacAsync(s, "2026-11");
        (Dec(listopad, "podstawaObliczenZdrowotnej"), Dec(listopad, "zdrowotna"), Tekst(listopad, "termin")).ShouldBe((8000m, 720m, "2026-12-21")); // 20 grudnia to niedziela
        Ostrzezenia(listopad).ShouldBe(["zus.ostrzezenie.kpir_otwarty"]);

        await KodAsync(await ZatwierdzAsync(s, "2026-12"), HttpStatusCode.UnprocessableEntity, "zus.miesiac_trwa");
        await KodAsync(await ZatwierdzAsync(s, "2026-11", razem: "1.00"), HttpStatusCode.Conflict, "zus.skladki_zmienione");
        Tekst(await BodyAsync(await ZatwierdzAsync(s, "2026-11", razem: "2646.76"), HttpStatusCode.OK), "status").ShouldBe("Zatwierdzone");
        await KodAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.UnprocessableEntity, "zus.skladki_bez_zmian");

        await WpisAsync(s, "2026-10-20", "przychod_sprzedaz", "1000.00");
        Tekst(await MiesiacAsync(s, "2026-11"), "status").ShouldBe("WymagaKorekty");
        await PoleAsync(await ZatwierdzAsync(s, "2026-11"), "uzasadnienie");
        var korekta = await BodyAsync(await ZatwierdzAsync(s, "2026-11", "Dodatkowa sprzedaż"), HttpStatusCode.OK);
        (Tekst(korekta, "status"), korekta.GetProperty("wersja").GetInt32(), Dec(korekta, "zdrowotna"), korekta.GetProperty("wersje").GetArrayLength()).ShouldBe(("Zatwierdzone", 2, 810m, 2));

        var lista = (await s.Api.GetJsonAsync($"{Skladki}?rok=2026", s.Owner)).GetProperty("items").EnumerateArray().Select(x => Tekst(x, "miesiac")).ToList();
        lista.ShouldBe(["2026-12", "2026-11", "2026-10"]);
        (await s.Api.GetJsonAsync("/api/v1/audyt?limit=100", s.Owner)).ToString().ShouldContain("zus-skladki");
    }

    [Fact]
    public async Task Wplata_dzieli_sie_proporcjonalnie_i_zmniejsza_dochod_miesiaca_zaplaty()
    {
        var s = await SetupAsync();
        await UstawAsync(s, new { obowiazujeOd = "2026-10-01", dobrowolneChorobowe = true });
        await WpisAsync(s, "2026-11-10", "przychod_sprzedaz", "20000.00");
        var wplata = await BodyAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-11-19", miesiac = "2026-10", kwota = "2359.30" }, s.Owner), HttpStatusCode.OK);
        (Dec(wplata, "spoleczne"), Dec(wplata, "zdrowotna"), Dec(wplata, "fundusze")).ShouldBe((1788.29m, 432.54m, 138.47m));
        (Dec(await MiesiacAsync(s, "2026-10"), "doZaplaty"), Dec(await MiesiacAsync(s, "2026-12"), "podstawaObliczenZdrowotnej")).ShouldBe((0m, 18211.71m));

        // Składki w kosztach: nie odejmuje się ich drugi raz.
        await UstawAsync(s, new { obowiazujeOd = "2026-10-01", dobrowolneChorobowe = true, skladkiWKosztach = true });
        Dec(await MiesiacAsync(s, "2026-12"), "podstawaObliczenZdrowotnej").ShouldBe(20000m);
        (await s.Api.GetJsonAsync(Ustawienia, s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(1);

        await PoleAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-11-19", miesiac = "2026-13", kwota = "1.00" }, s.Owner), "miesiac");
        await PoleAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-12-21", miesiac = "2026-10", kwota = "1.00" }, s.Owner), "data");
        await PoleAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-11-19", miesiac = "2026-10", kwota = "5.00", spoleczne = "4.00" }, s.Owner), "spoleczne");
        await PoleAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-11-19", miesiac = "2026-10", kwota = "5.00", rodzaj = "Inny" }, s.Owner), "rodzaj");
        await PoleAsync(await s.Api.PostAsync(Ustawienia, new { obowiazujeOd = "2026-10-02" }, s.Owner), "obowiazujeOd");
        await PoleAsync(await s.Api.PostAsync(Ustawienia, new { obowiazujeOd = "2026-10-01", stopaWypadkowa = "9.00" }, s.Owner), "stopaWypadkowa");

        await BodyAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Platnosci}/{Id(wplata)}", null, s.Owner), HttpStatusCode.NoContent);
        Dec(await MiesiacAsync(s, "2026-10"), "zaplacono").ShouldBe(0m);
    }

    [Fact]
    public async Task Ulgi_wyznaczaja_wariant_i_dni_ubezpieczenia()
    {
        var s = await SetupAsync(start: "2026-05-11");
        await BodyAsync(await UlgaAsync(s, "UlgaNaStart", "2026-05-11", "2026-11-10"), HttpStatusCode.Created);
        await BodyAsync(await UlgaAsync(s, "PreferencyjnyZus", "2026-11-11", null), HttpStatusCode.Created);
        var start = await MiesiacAsync(s, "2026-06");
        (Tekst(start, "wariant"), Dec(start, "spoleczneRazem"), Dec(start, "zdrowotna")).ShouldBe(("UlgaNaStart", 0m, 432.54m));
        var niepelny = await MiesiacAsync(s, "2026-11");
        (Tekst(niepelny, "wariant"), niepelny.GetProperty("dniUbezpieczenia").GetInt32(), Dec(niepelny, "podstawaSpoleczna"), Dec(niepelny, "funduszPracy")).ShouldBe(("PreferencyjnyZus", 20, 961.20m, 0m));
        Ostrzezenia(niepelny).ShouldNotContain("zus.ostrzezenie.ulga_za_dlugo");

        await BodyAsync(await UlgaAsync(s, "WakacjeSkladkowe", "2026-12-01", "2026-12-31"), HttpStatusCode.Created);
        var wakacje = await MiesiacAsync(s, "2026-12");
        (Tekst(wakacje, "wariant"), Dec(wakacje, "spoleczneRazem"), Dec(wakacje, "zdrowotna")).ShouldBe(("WakacjeSkladkowe", 0m, 432.54m));
    }

    [Fact]
    public async Task Zawieszenie_zmniejsza_spoleczne_o_dni_a_zdrowotna_pomija_tylko_za_caly_miesiac()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-10-10", "przychod_sprzedaz", "10000.00");
        await WpisAsync(s, "2026-10-25", "przychod_sprzedaz", "5000.00"); // w czasie zawieszenia — nie wchodzi do składki zdrowotnej
        await BodyAsync(await UlgaAsync(s, "Zawieszenie", "2026-10-21", "2026-11-05"), HttpStatusCode.Created);
        await BodyAsync(await UlgaAsync(s, "Zawieszenie", "2026-11-20", null), HttpStatusCode.Created);

        var pazdziernik = await MiesiacAsync(s, "2026-10");
        (Tekst(pazdziernik, "wariant"), pazdziernik.GetProperty("dniUbezpieczenia").GetInt32(), Dec(pazdziernik, "zdrowotna")).ShouldBe(("Pelny", 20, 432.54m));
        var listopad = await MiesiacAsync(s, "2026-11");
        (listopad.GetProperty("dniUbezpieczenia").GetInt32(), Dec(listopad, "podstawaObliczenZdrowotnej"), Dec(listopad, "zdrowotna")).ShouldBe((14, 10000m, 900m));
        var grudzien = await MiesiacAsync(s, "2026-12");
        (Tekst(grudzien, "wariant"), grudzien.GetProperty("dniUbezpieczenia").GetInt32(), Dec(grudzien, "razem")).ShouldBe(("Zawieszenie", 0, 0m));

        var roczne = await s.Api.GetJsonAsync($"{Roczne}?rok=2026", s.Owner);
        (roczne.GetProperty("miesiace").GetInt32(), Dec(roczne, "podstawaObliczen"), Dec(roczne, "skladkaRoczna"), Dec(roczne, "sumaNaleznych")).ShouldBe((2, 10000m, 900m, 1332.54m));
    }

    [Fact]
    public async Task Maly_zus_plus_bierze_dane_z_ustawien_a_ryczalt_progi_przychodu()
    {
        var s = await SetupAsync(null, "2026-01-01");
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-01-01", wartosc = "Ryczalt" }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await UlgaAsync(s, "MalyZusPlus", "2026-01-01", null), HttpStatusCode.Created);
        Ostrzezenia(await MiesiacAsync(s, "2026-01")).ShouldContain("zus.ostrzezenie.mzp_brak_danych");
        await UstawAsync(s, new { obowiazujeOd = "2026-01-01", przychodPoprzedniegoRoku = "100000.00", dochodPoprzedniegoRoku = "60000.00", dniPoprzedniegoRoku = 365 });
        Dec(await MiesiacAsync(s, "2026-01"), "podstawaSpoleczna").ShouldBe(2465.76m);

        await PrzychodRyczaltuAsync(s, "2026-02-10", "60000.00");
        await PrzychodRyczaltuAsync(s, "2026-03-10", "1.00");
        (Dec(await MiesiacAsync(s, "2026-02"), "zdrowotna"), Dec(await MiesiacAsync(s, "2026-03"), "zdrowotna")).ShouldBe((498.35m, 830.58m));
        await UstawAsync(s, new { obowiazujeOd = "2026-01-01", przychodPoprzedniegoRoku = "100000.00", zdrowotnaWgPoprzedniegoRoku = true });
        Dec(await MiesiacAsync(s, "2026-01"), "zdrowotna").ShouldBe(830.58m);
        var roczne = await s.Api.GetJsonAsync($"{Roczne}?rok=2026", s.Owner);
        (Dec(roczne, "podstawaRoczna"), Dec(roczne, "skladkaRoczna"), Dec(roczne, "sumaNaleznych"), Dec(roczne, "doplata")).ShouldBe((110743.68m, 9966.93m, 9966.96m, 0m));
    }

    [Fact]
    public async Task Rozliczenie_roczne_zdrowotnej_pokazuje_doplate_i_zwrot()
    {
        var s = await SetupAsync();
        await WpisAsync(s, "2026-12-10", "przychod_sprzedaz", "50000.00");
        var r = await s.Api.GetJsonAsync($"{Roczne}?rok=2026", s.Owner);
        r.GetProperty("miesiace").GetInt32().ShouldBe(3);
        (Dec(r, "skladkaRoczna"), Dec(r, "sumaNaleznych"), Dec(r, "doplata"), Dec(r, "zwrot"), Tekst(r, "termin")).ShouldBe((4500m, 1297.62m, 3202.38m, 0m, "2027-05-20"));
        Ostrzezenia(r).ShouldContain("zus.ostrzezenie.rok_w_toku");
        await BodyAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-12-18", miesiac = "2026-11", kwota = "5000.00", zdrowotna = "5000.00" }, s.Owner), HttpStatusCode.OK);
        Dec(await s.Api.GetJsonAsync($"{Roczne}?rok=2026", s.Owner), "zwrot").ShouldBe(500m);
    }

    [Fact]
    public async Task Brak_formy_i_bledny_miesiac_daja_czytelny_blad()
    {
        var s = await SetupAsync(null);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Skladki}/2026-11", null, s.Owner), HttpStatusCode.UnprocessableEntity, "zus.brak_formy");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Skladki}/2026-99", null, s.Owner), HttpStatusCode.BadRequest, "zus.miesiac");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Skladki}/2026-09", null, s.Owner), HttpStatusCode.UnprocessableEntity, "zus.przed_dzialalnoscia");
    }

    [Fact]
    public async Task Baza_chroni_zatwierdzone_skladki_metadane_i_kopia()
    {
        var s = await SetupAsync();
        await UstawAsync(s, new { obowiazujeOd = "2026-10-01", dobrowolneChorobowe = true });
        await BodyAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync(Platnosci, new { data = "2026-11-19", miesiac = "2026-10", kwota = "2359.30" }, s.Owner), HttpStatusCode.OK);
        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            foreach (var sql in new[] { "UPDATE zus_skladki SET razem = 0", "DELETE FROM zus_skladki" })
            {
                (await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501", sql);
            }
        }

        foreach (var url in new[] { Skladki, Ustawienia, Platnosci })
        {
            (await s.Api.GetJsonAsync($"{url}/metadane-listy", s.Owner)).ToString().ShouldNotContain("\"zus.pole.");
            (await s.Api.GetJsonAsync($"{url}/metadane-formularza", s.Owner)).ToString().ShouldNotContain("\"zus.pole.");
        }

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
        var r = await s.Api.GetJsonAsync($"{Skladki}/2026-10", docelowy);
        (Tekst(r, "status"), Dec(r, "razem"), Dec(r, "zaplacono")).ShouldBe(("Zatwierdzone", 2359.30m, 2359.30m));
    }
}
