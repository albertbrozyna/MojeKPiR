using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Źródła raportów środków trwałych, pojazdów, ZUS, podatków i wyciągów (12a-3): kwoty równe danym modułów, etykiety, uprawnienia i izolacja firm.</summary>
public sealed class RaportyZrodlaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly string[] Nowe =
        ["pit.wplaty", "pit.zaliczki", "pojazdy.przebieg", "ryczalt.okresy", "srodki_trwale", "srodki_trwale.odpisy", "vat.wplaty", "wyciagi", "zus.skladki", "zus.wplaty"];

    private static readonly string[] RaportyIZus = ["raporty.odczyt", "raporty.wlasne", "zus.odczyt"];

    private static readonly (string Od, string Do) Rok = ("2026-01-01", "2026-12-31");

    private static async Task<JsonElement> BodyAsync(Task<HttpResponseMessage> zadanie, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using var r = await zadanie;
        var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        r.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static decimal Dec(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDecimal() : decimal.Parse(e.GetString()!, CultureInfo.InvariantCulture);

    private async Task<(AuthApi Api, Guid Tenant, string Owner, string Other)> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-10-01", dataRozpoczeciaDzialalnosci = "2026-10-01",
        }, owner));
        foreach (var (ustawienie, wartosc) in new[] { ("forma-opodatkowania", "Skala"), ("status-vat", "CzynnyPodatnik"), ("okres-vat", "Miesieczny") })
        {
            await BodyAsync(api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{ustawienie}", new { odDnia = "2026-10-01", wartosc }, owner));
        }

        return (api, tenant, owner, other);
    }

    private static async Task WpisAsync(AuthApi api, string token, string data, string kwota)
    {
        var id = Id(await BodyAsync(api.PostAsync("/api/v1/kpir/wpisy", new
        {
            dataZdarzenia = data, zbiorczy = false,
            teksty = new Dictionary<string, string> { ["numer_dowodu"] = $"D/{data}/{kwota}", ["opis_zdarzenia"] = "Sprzedaż", ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5" },
            kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = kwota },
        }, token), HttpStatusCode.Created));
        await BodyAsync(api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { ids = new[] { id } }, token));
    }

    private static async Task DaneAsync(AuthApi api, string token)
    {
        await BodyAsync(api.PostAsync("/api/v1/srodki-trwale", new
        {
            rodzaj = "SrodekTrwaly", numerInwentarzowy = "ST/1", nazwa = "Laptop", symbolKst = "487", dataNabycia = "2026-10-01", dataPrzyjecia = "2026-10-02", dataWprowadzenia = "2026-10-02",
            wartoscPoczatkowa = "12000", dowodNabycia = "FV 1/2026", metoda = "liniowa", stawkaWykazuProc = "30",
        }, token), HttpStatusCode.Created);
        await BodyAsync(api.PostAsync("/api/v1/srodki-trwale/odpisy", new { rok = 2026, miesiac = 11 }, token));

        var pojazd = Id(await BodyAsync(api.PostAsync("/api/v1/pojazdy", new
        {
            numerRejestracyjny = "WA 12345", marka = "Skoda", model = "Octavia", rodzaj = "osobowy", tytul = "firmowy", naped = "spalinowy_hybrydowy", emisjaCo2 = 120, dataOd = "2026-10-01",
        }, token), HttpStatusCode.Created));
        await BodyAsync(api.PostAsync($"/api/v1/pojazdy/{pojazd}/sposob", new { od = "2026-12-01", sposob = "Wylaczny", podstawa = "ewidencja", licznik = 1000 }, token));
        foreach (var (data, km) in new[] { ("2026-12-02", 100), ("2026-12-03", 45) })
        {
            await BodyAsync(api.PostAsync($"/api/v1/pojazdy/{pojazd}/przebieg", new { data, cel = "Klient", trasa = "Warszawa – Radom", km, kierowca = "Jan Nowak" }, token), HttpStatusCode.Created);
        }

        // Dwie wersje składek i zaliczki tego samego okresu: w raporcie liczy się tylko ostatnia.
        foreach (var (kwota, uzasadnienie) in new[] { ("50000.00", null), ("10000.00", "Dodatkowa sprzedaż") })
        {
            await WpisAsync(api, token, "2026-10-10", kwota);
            await BodyAsync(api.PostAsync("/api/v1/zus/skladki/2026-11/zatwierdz", new { uzasadnienie }, token));
            await BodyAsync(api.PostAsync("/api/v1/pit/zaliczki/2026-10/zatwierdz", new { uzasadnienie }, token));
        }

        await BodyAsync(api.PostAsync("/api/v1/zus/platnosci", new { data = "2026-11-19", miesiac = "2026-10", kwota = "1000.00", spoleczne = "800.00", zdrowotna = "200.00" }, token));
        await BodyAsync(api.PostAsync("/api/v1/pit/wplaty", new { data = "2026-11-20", okres = "2026-10", kwota = "3600.00" }, token));
        await BodyAsync(api.PostAsync("/api/v1/vat/wplaty", new { data = "2026-11-25", okres = "2026-10", kwota = "700.00" }, token));

        var rachunek = Id(await BodyAsync(api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874" }, token), HttpStatusCode.Created));
        using var form = new MultipartFormDataContent("granica-wyciagu");
        form.Add(new StringContent(rachunek.ToString()), "rachunekId");
        form.Add(new StringContent("true"), "potwierdzOstrzezenia");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(
            ":20:X\n:25:PL61109010140000071219812874\n:60F:C261201PLN10000,00\n:61:261214C500,00NTRFA1\n:86:020?20Zwrot?32Klient SA\n:61:261214D120,50NTRFA2\n:86:020?20Hosting?32Dostawca SA\n:62F:C261214PLN10379,50\n-")), "plik", "wyciag.sta");
        await BodyAsync(ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/wyciagi", form, token), HttpStatusCode.Created);
    }

    /// <summary>Uruchamia podgląd raportu ze wszystkimi polami źródła; zwraca sumy i wiersze wg klucza pola.</summary>
    private static async Task<(Dictionary<string, JsonElement> Suma, List<Dictionary<string, JsonElement>> Wiersze)> WszystkoAsync(AuthApi api, string token, JsonElement zrodlo, (string Od, string Do) okres)
    {
        var pola = zrodlo.GetProperty("pola").EnumerateArray().Select(p => Tekst(p, "klucz")!).ToList();
        var parametry = zrodlo.GetProperty("maOkres").GetBoolean() ? new Dictionary<string, string?> { ["od"] = okres.Od, ["do"] = okres.Do } : [];
        var wynik = (await BodyAsync(api.PostAsync(
            "/api/v1/raporty/definicje/podglad", new { definicja = new { zrodlo = Tekst(zrodlo, "kod"), kolumny = pola.Select(pole => new { pole }) }, parametry }, token))).GetProperty("wynik");
        Dictionary<string, JsonElement> Mapa(JsonElement komorki) => komorki.EnumerateArray().Select((k, i) => (Klucz: pola[i], Wartosc: k)).ToDictionary(x => x.Klucz, x => x.Wartosc);
        var suma = wynik.TryGetProperty("podsumowanie", out var s) && s.ValueKind == JsonValueKind.Array ? Mapa(s) : [];
        return (suma, [.. wynik.GetProperty("wiersze").EnumerateArray().Select(Mapa)]);
    }

    private static async Task<Dictionary<string, JsonElement>> ZrodlaAsync(AuthApi api, string token) =>
        (await api.GetJsonAsync("/api/v1/raporty/zrodla", token)).GetProperty("zrodla").EnumerateArray().ToDictionary(z => Tekst(z, "kod")!);

    [Fact]
    public async Task Zrodla_podaja_dane_modulow_i_nie_przeciekaja_miedzy_firmami()
    {
        var (api, _, owner, other) = await SetupAsync();
        await DaneAsync(api, owner);
        var zrodla = await ZrodlaAsync(api, owner);
        Nowe.ShouldBeSubsetOf(zrodla.Keys);
        foreach (var z in zrodla.Values)
        {
            var opisy = z.GetProperty("pola").EnumerateArray().SelectMany(p => new[] { Tekst(p, "etykieta") }.Concat(
                p.GetProperty("opcje").ValueKind == JsonValueKind.Array ? p.GetProperty("opcje").EnumerateArray().Select(o => Tekst(o, "label")) : [])).Append(Tekst(z, "nazwa")).Append(Tekst(z, "opis"));
            opisy.ShouldAllBe(o => !string.IsNullOrWhiteSpace(o) && !System.Text.RegularExpressions.Regex.IsMatch(o, "^[a-z_]+\\.[A-Za-z_.]+$"), Tekst(z, "kod"));
        }

        var wyniki = new Dictionary<string, (Dictionary<string, JsonElement> Suma, List<Dictionary<string, JsonElement>> Wiersze)>();
        foreach (var kod in Nowe)
        {
            wyniki[kod] = await WszystkoAsync(api, owner, zrodla[kod], Rok);
        }

        decimal Suma(string kod, string pole) => Dec(wyniki[kod].Suma[pole]);
        (Suma("srodki_trwale", "wartoscPoczatkowa"), Suma("srodki_trwale", "umorzenie"), Suma("srodki_trwale", "wartoscNieumorzona")).ShouldBe((12000m, 300m, 11700m));
        (Suma("srodki_trwale.odpisy", "odpis"), wyniki["srodki_trwale.odpisy"].Wiersze.Count).ShouldBe((300m, 1));
        Suma("pojazdy.przebieg", "km").ShouldBe(145m);
        (Suma("zus.wplaty", "kwota"), Suma("zus.wplaty", "spoleczne"), Suma("zus.wplaty", "zdrowotna")).ShouldBe((1000m, 800m, 200m));
        (Suma("pit.wplaty", "kwota"), Suma("vat.wplaty", "kwota")).ShouldBe((3600m, 700m));
        (Suma("wyciagi", "wplyw"), Suma("wyciagi", "wydatek"), Suma("wyciagi", "kwota")).ShouldBe((500m, 120.5m, 379.5m));
        wyniki["wyciagi"].Wiersze.ShouldAllBe(w => w["rachunekFirmy"].GetString()!.EndsWith("2874", StringComparison.Ordinal) && !w["rachunekFirmy"].GetString()!.Contains("10901014", StringComparison.Ordinal));
        wyniki["ryczalt.okresy"].Wiersze.ShouldBeEmpty();

        var skladki = await api.GetJsonAsync("/api/v1/zus/skladki/2026-11", owner);
        var wiersz = wyniki["zus.skladki"].Wiersze.ShouldHaveSingleItem();
        (Dec(wiersz["wersja"]), Dec(wiersz["razem"]), Dec(wiersz["zdrowotna"])).ShouldBe((2m, Dec(skladki.GetProperty("razem")), Dec(skladki.GetProperty("zdrowotna"))));
        var zaliczka = await api.GetJsonAsync("/api/v1/pit/zaliczki/2026-10", owner);
        var pit = wyniki["pit.zaliczki"].Wiersze.ShouldHaveSingleItem();
        (Dec(pit["wersja"]), Dec(pit["doWplaty"]), Dec(pit["przychodNarastajaco"]), pit["koniecOkresu"].GetString()).ShouldBe((2m, Dec(zaliczka.GetProperty("zaliczka")), 60000m, "2026-10-31"));
        wyniki["pit.zaliczki"].Suma["przychodNarastajaco"].ValueKind.ShouldBe(JsonValueKind.Null, "kwot narastających się nie sumuje");

        // Okres: odpis za listopad nie należy do grudnia; w obcej firmie nie ma nic.
        (await WszystkoAsync(api, owner, zrodla["srodki_trwale.odpisy"], ("2026-12-01", "2026-12-31"))).Wiersze.ShouldBeEmpty();
        foreach (var kod in Nowe)
        {
            (await WszystkoAsync(api, other, zrodla[kod], Rok)).Wiersze.ShouldBeEmpty(kod);
        }
    }

    [Fact]
    public async Task Zrodlo_jest_widoczne_tylko_z_uprawnieniem_modulu()
    {
        var (api, tenant, owner, _) = await SetupAsync();
        var czlonek = await api.AddMemberWithoutPermissionsAsync(factory, owner, tenant);
        var rola = Id(await BodyAsync(api.PostAsync("/api/v1/role", new { nazwa = "Raporty ZUS", uprawnienia = RaportyIZus }, owner), HttpStatusCode.Created));
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await ZrodlaAsync(api, czlonek.AccessToken)).Keys.Intersect(Nowe).Order(StringComparer.Ordinal).ShouldBe(["zus.skladki", "zus.wplaty"]);
        foreach (var (kod, status) in new[] { ("zus.wplaty", HttpStatusCode.OK), ("pit.wplaty", HttpStatusCode.BadRequest), ("vat.wplaty", HttpStatusCode.BadRequest) })
        {
            (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/definicje/podglad", czlonek.AccessToken, new { definicja = new { zrodlo = kod, kolumny = new[] { new { pole = "kwota" } } } })).ShouldBe(status, kod);
        }
    }
}
