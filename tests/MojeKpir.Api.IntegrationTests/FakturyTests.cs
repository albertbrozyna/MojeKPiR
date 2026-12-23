using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Faktury sprzedaży VAT (05a-2): authz, walidacja (stawki i podstawy zwolnień z reguł), wyliczenia, wystawienie z numeracją bez luk, niezmienność, idempotencja.</summary>
public sealed class FakturyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/faktury";
    private static readonly string[] TypyFv = ["FV"];

    private static string K(decimal d) => d.ToString(CultureInfo.InvariantCulture);

    private static decimal Dec(JsonElement e) => decimal.Parse(e.GetString()!, CultureInfo.InvariantCulture);

    private static object Pozycja(string nazwa = "Usługa programistyczna", decimal ilosc = 2m, decimal cena = 100m, string stawka = "23") =>
        new { nazwa, jednostka = "h", ilosc = K(ilosc), cenaJednostkowa = K(cena), stawkaVat = stawka };

    private static object Dane(
        Guid? kontrahentId, object[]? pozycje = null, string? metoda = null, string? sumowanie = null, string? kodZw = null, string? przepis = null,
        string dataWystawienia = "2026-12-18", string? dataSprzedazy = "2026-12-15", object? nabywca = null, string? uwagi = null) => new
    {
        dataWystawienia,
        dataSprzedazy,
        kontrahentId,
        nabywca,
        metodaLiczenia = metoda,
        metodaSumowaniaVat = sumowanie,
        pozycje = pozycje ?? [Pozycja()],
        podstawaZwolnieniaKod = kodZw,
        podstawaZwolnieniaPrzepis = przepis,
        uwagi,
    };

    private async Task<(AuthApi Api, string Owner, string Accountant, string Viewer, string Other, Guid Kontrahent)> SetupAsync(bool seria = true)
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");

        using var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274",
            nazwaPelna = "ACME sp. z o.o.",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
            dataRozpoczeciaEwidencji = "2026-01-01",
        }, token);
        firma.StatusCode.ShouldBe(HttpStatusCode.OK, await firma.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        using var k = await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", nrLokalu = "5", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, token);
        var kontrahent = (await BodyAsync(k, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        if (seria)
        {
            await SeriaAsync(api, token);
        }

        return (api, token, accountant.AccessToken, viewer.AccessToken, otherToken, kontrahent);
    }

    private static async Task SeriaAsync(AuthApi api, string token)
    {
        using var s = await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{MM}/{RRRR}", reset = "miesieczny" }, token);
        s.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        r.StatusCode.ShouldBe(expected, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<JsonElement> CreateAsync(AuthApi api, string token, object body)
    {
        using var r = await api.PostAsync(Url, body, token);
        return await BodyAsync(r, HttpStatusCode.Created);
    }

    private static async Task<HttpResponseMessage> WystawAsync(AuthApi api, string token, Guid id, string? klucz = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Url}/{id}/wystaw");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        if (klucz is not null)
        {
            request.Headers.Add("Idempotency-Key", klucz);
        }

        return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Authz_obca_firma_i_walidacja()
    {
        var (api, owner, accountant, viewer, other, kontrahent) = await SetupAsync();
        var id = (await CreateAsync(api, owner, Dane(kontrahent))).GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Get, Url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Url, string.Empty, Dane(kontrahent))).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/wystaw", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, Url, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Url, viewer, Dane(kontrahent))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}", viewer, Dane(kontrahent))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/wystaw", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/typy-dokumentow", (await api.RegisterAndLoginAsync()).AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Obca firma: zasób niewidoczny (404), nie 403.
        foreach (var (metoda, sciezka, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, $"{Url}/{id}", null), (HttpMethod.Put, $"{Url}/{id}", Dane(null, nabywca: new { nazwa = "X", kodKraju = "PL", adresL1 = "Ul 1" })),
            (HttpMethod.Delete, $"{Url}/{id}", null), (HttpMethod.Post, $"{Url}/{id}/wystaw", null), (HttpMethod.Get, $"{Url}/{id}/historia", null),
            (HttpMethod.Get, $"{Url}/metadane-formularza?id={id}", null),
        })
        {
            (await api.StatusOfAsync(metoda, sciezka, other, body)).ShouldBe(HttpStatusCode.NotFound, sciezka);
        }

        (await api.GetJsonAsync(Url, other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        // Kontrahent obcej firmy nie może być nabywcą.
        (await api.StatusOfAsync(HttpMethod.Post, Url, other, Dane(kontrahent))).ShouldBe(HttpStatusCode.BadRequest);

        foreach (var zle in new[]
        {
            Dane(kontrahent, [Pozycja(stawka: "77")]), Dane(kontrahent, [Pozycja(ilosc: 0m)]), Dane(kontrahent, [Pozycja(cena: -1m)]), Dane(kontrahent, [Pozycja(nazwa: "")]),
            Dane(kontrahent, [Pozycja(ilosc: 1.23456m)]), Dane(kontrahent, metoda: "OdCzegos"), Dane(kontrahent, sumowanie: "Inna"), Dane(kontrahent, kodZw: "nieznana"),
            Dane(kontrahent, kodZw: "art43ust1"), Dane(null, nabywca: new { nazwa = "", kodKraju = "PL", adresL1 = "x" }), Dane(Guid.CreateVersion7()),
        })
        {
            (await api.StatusOfAsync(HttpMethod.Post, Url, accountant, zle)).ShouldBe(HttpStatusCode.BadRequest);
        }

        var blad = await BodyAsync(await api.PostAsync(Url, Dane(kontrahent, [Pozycja(stawka: "77")]), owner), HttpStatusCode.BadRequest);
        blad.GetProperty("errors").GetProperty("pozycje[0].stawkaVat")[0].GetString()!.ShouldContain("Dozwolone klucze");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?status=cos", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?sort=nieznane", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wystawienie_nadaje_kolejne_numery_i_zamraza_tresc()
    {
        var (api, owner, accountant, _, _, kontrahent) = await SetupAsync();
        var szkic = await CreateAsync(api, accountant, Dane(kontrahent, [Pozycja(), Pozycja("Licencja", 1m, 50m, "8"), Pozycja("Szkolenie", 1m, 300m, "zw")], kodZw: "art43ust1", przepis: "art. 43 ust. 1 pkt 29 lit. a ustawy o VAT"));
        var id = szkic.GetProperty("id").GetGuid();

        szkic.GetProperty("status").GetString().ShouldBe("Szkic");
        szkic.GetProperty("numer").ValueKind.ShouldBe(JsonValueKind.Null);
        szkic.GetProperty("typDokumentu").GetString().ShouldBe("FV");
        szkic.GetProperty("metodaSumowaniaVat").GetString().ShouldBe("OdSumyStawki"); // domyślna z reguły vat.zasady_faktury
        var sprzedawca = szkic.GetProperty("sprzedawca");
        sprzedawca.GetProperty("nip").GetString().ShouldBe("5260250274");
        sprzedawca.GetProperty("adresL1").GetString().ShouldBe("Prosta 1");
        var nabywca = szkic.GetProperty("nabywca");
        (nabywca.GetProperty("nazwa").GetString(), nabywca.GetProperty("nip").GetString(), nabywca.GetProperty("adresL1").GetString(), nabywca.GetProperty("adresL2").GetString())
            .ShouldBe(("Klient SA", "1234563218", "Krzywa 2/5", "30-001 Kraków"));
        var podsumowanie = szkic.GetProperty("podsumowanie").EnumerateArray().ToList();
        podsumowanie.Select(s => s.GetProperty("stawkaVat").GetString()).ShouldBe(["23", "8", "zw"]);
        (Dec(podsumowanie[0].GetProperty("vat")), Dec(podsumowanie[1].GetProperty("vat")), Dec(podsumowanie[2].GetProperty("netto"))).ShouldBe((46m, 4m, 300m));
        (Dec(szkic.GetProperty("nettoRazem")), Dec(szkic.GetProperty("vatRazem")), Dec(szkic.GetProperty("bruttoRazem"))).ShouldBe((550m, 50m, 600m));
        szkic.GetProperty("podstawaZwolnienia").GetString().ShouldBe("art. 43 ust. 1 pkt 29 lit. a ustawy o VAT");

        // Szkic edytowalny: zmiana metody na od brutto przelicza sumy.
        var zmieniony = await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{id}", Dane(kontrahent, [Pozycja("Usługa", 1m, 123m)], metoda: "OdBrutto"), accountant), HttpStatusCode.OK);
        (Dec(zmieniony.GetProperty("nettoRazem")), Dec(zmieniony.GetProperty("vatRazem"))).ShouldBe((100m, 23m));

        var akcje = (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ToList();
        akcje.ShouldContain("wystaw");

        var wystawiona = await BodyAsync(await WystawAsync(api, owner, id), HttpStatusCode.OK);
        wystawiona.GetProperty("status").GetString().ShouldBe("Wystawiona");
        wystawiona.GetProperty("numer").GetString().ShouldBe("FV/1/12/2026");
        wystawiona.GetProperty("wystawionoO").ValueKind.ShouldBe(JsonValueKind.String);

        var druga = (await CreateAsync(api, owner, Dane(kontrahent))).GetProperty("id").GetGuid();
        (await BodyAsync(await WystawAsync(api, owner, druga), HttpStatusCode.OK)).GetProperty("numer").GetString().ShouldBe("FV/2/12/2026");

        // Wystawiona: brak edycji, usunięcia i ponownego wystawienia (korekta w 05b); akcje zablokowane z powodem.
        var e = await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{id}", Dane(kontrahent), owner), HttpStatusCode.UnprocessableEntity);
        e.GetProperty("code").GetString().ShouldBe("faktura.wystawiona");
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await WystawAsync(api, owner, id)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var po = await api.GetJsonAsync($"{Url}/{id}", owner);
        po.GetProperty("data").GetProperty("numer").GetString().ShouldBe("FV/1/12/2026");
        po.GetProperty("_actions").EnumerateArray().Where(a => a.GetProperty("id").GetString() is "edytuj" or "wystaw" or "usun")
            .ShouldAllBe(a => a.GetProperty("enabled").GetBoolean() == false);

        // Lista: filtr statusu, sort, wyszukiwanie po numerze; historia z audytu.
        var lista = await api.GetJsonAsync($"{Url}?status=Wystawiona&sort=numer", owner);
        lista.GetProperty("items").EnumerateArray().Select(f => f.GetProperty("numer").GetString()).ShouldBe(["FV/1/12/2026", "FV/2/12/2026"]);
        (await api.GetJsonAsync($"{Url}?q=FV/2", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}/{id}/historia", owner)).GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Brak_serii_i_niekompletnosc_nie_zostawiaja_luki_w_numeracji()
    {
        var (api, owner, _, _, _, kontrahent) = await SetupAsync(seria: false);
        var id = (await CreateAsync(api, owner, Dane(kontrahent))).GetProperty("id").GetGuid();
        (await BodyAsync(await WystawAsync(api, owner, id), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("numeracja.brak_serii");

        await SeriaAsync(api, owner);
        var zw = (await CreateAsync(api, owner, Dane(kontrahent, [Pozycja(stawka: "zw")]))).GetProperty("id").GetGuid();
        (await BodyAsync(await WystawAsync(api, owner, zw), HttpStatusCode.BadRequest)).GetProperty("code").GetString().ShouldBe("faktura.podstawa_zwolnienia");
        var bezPozycji = (await CreateAsync(api, owner, Dane(kontrahent, []))).GetProperty("id").GetGuid();
        (await BodyAsync(await WystawAsync(api, owner, bezPozycji), HttpStatusCode.BadRequest)).GetProperty("code").GetString().ShouldBe("faktura.niekompletna");

        (await BodyAsync(await WystawAsync(api, owner, id), HttpStatusCode.OK)).GetProperty("numer").GetString().ShouldBe("FV/1/12/2026");
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{bezPozycji}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{bezPozycji}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Wystawienie_z_kluczem_idempotencji_jest_powtarzalne()
    {
        var (api, owner, _, _, _, kontrahent) = await SetupAsync();
        var id = (await CreateAsync(api, owner, Dane(kontrahent))).GetProperty("id").GetGuid();
        var klucz = Guid.CreateVersion7().ToString();

        var pierwsza = await BodyAsync(await WystawAsync(api, owner, id, klucz), HttpStatusCode.OK);
        var druga = await BodyAsync(await WystawAsync(api, owner, id, klucz), HttpStatusCode.OK);

        druga.GetProperty("numer").GetString().ShouldBe(pierwsza.GetProperty("numer").GetString());
        var kolejna = (await CreateAsync(api, owner, Dane(kontrahent))).GetProperty("id").GetGuid();
        (await BodyAsync(await WystawAsync(api, owner, kolejna), HttpStatusCode.OK)).GetProperty("numer").GetString().ShouldBe("FV/2/12/2026");
    }

    [Fact]
    public async Task Przeliczenie_metadane_typy_dokumentow_i_ostrzezenia()
    {
        var (api, owner, _, viewer, _, kontrahent) = await SetupAsync();

        var podglad = await BodyAsync(
            await api.PostAsync($"{Url}/przelicz", Dane(kontrahent, [Pozycja("A", 1m, 0.10m), Pozycja("B", 1m, 0.10m), Pozycja("C", 1m, 0.10m)], sumowanie: "SumaPozycji", dataWystawienia: "2027-02-20", dataSprzedazy: "2026-12-15"), viewer),
            HttpStatusCode.OK);
        Dec(podglad.GetProperty("vatRazem")).ShouldBe(0.06m);
        podglad.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldContain("faktura.ostrzezenie.termin_wystawienia");
        (await api.GetJsonAsync(Url, owner)).GetProperty("items").GetArrayLength().ShouldBe(0);

        var typy = await api.GetJsonAsync("/api/v1/typy-dokumentow", viewer);
        typy.EnumerateArray().Select(t => t.GetProperty("kod").GetString()).ShouldContain("FV");

        var meta = await api.GetJsonAsync($"{Url}/metadane-formularza", owner);
        meta.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("dataWystawienia");
        var stawka = meta.GetProperty("polaPozycji").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "stawkaVat");
        stawka.GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ShouldBe(["23", "8", "5", "0", "zw", "wdt", "eksport", "np-ue", "np"]);
        var metaWidz = await api.GetJsonAsync($"{Url}/metadane-formularza", viewer);
        metaWidz.GetProperty("pola").EnumerateArray().ShouldAllBe(p => p.GetProperty("editable").GetBoolean() == false);
        (await api.GetJsonAsync($"{Url}/metadane-listy", viewer)).GetProperty("columns").GetArrayLength().ShouldBeGreaterThan(5);
    }
}
