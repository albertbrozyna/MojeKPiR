using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 10b: pojazdy — odliczenie VAT i koszt w zakupach, limit amortyzacji, ewidencja przebiegu i VAT-26 (ADR-091).</summary>
public sealed class PojazdyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/pojazdy";
    private const string Zakupy = "/api/v1/zakupy";

    private static object Pojazd(string numer = "WA 12345", string tytul = "firmowy", string? wartosc = null, string? polisa = null, int? emisja = 120, Guid? srodek = null, string rodzaj = "osobowy", string? vat = null) => new
    {
        numerRejestracyjny = numer, marka = "Skoda", model = "Octavia", rodzaj, tytul, naped = "spalinowy_hybrydowy", emisjaCo2 = emisja, dataOd = "2026-01-01", wartosc,
        wartoscUbezpieczenia = polisa, srodekTrwalyId = srodek, dataNabycia = vat is null ? null : "2026-01-15", vatNabycia = vat,
    };

    private static object Umowa(string rata = "4000.00", int raty = 36) => new
    {
        numer = "L/7/2026", finansujacy = "Leasing SA", dataOdbioru = "2026-10-05", wartoscNetto = "180000.00", oplataWstepna = "18000.00", rata, liczbaRat = raty, pierwszaRata = "2026-11-10",
        wykup = "36000.00", stawkaVatProc = "23",
    };

    private static object Wpis(string data, int km = 100) => new { data, cel = "Spotkanie z klientem", trasa = "Warszawa – Radom", km, kierowca = "Jan Nowak" };

    private static object Zakup(string numer, Guid pojazd, string wydatek, string netto = "100.00", string? procentKup = null, string data = "2026-12-10") => new
    {
        numerObcy = numer, dataWystawienia = data, dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
        pozycje = new[] { new { opis = "Wydatek", kategoria = "uslugi_obce", netto, stawkaVat = "23", procentKup, przypisanie = new { obiektId = pojazd, wydatek = $"pojazd.{wydatek}" } } },
    };

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) => (await BodyAsync(r, expected)).GetProperty("code").GetString().ShouldBe(kod);

    private static async Task<Guid> DodajAsync(AuthApi api, string token, object dane) =>
        (await BodyAsync(await api.PostAsync(Url, dane, token), HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private static async Task<JsonElement> ZakupAsync(AuthApi api, string token, object dane)
    {
        var id = (await BodyAsync(await api.PostAsync($"{Zakupy}?typ=FZ", dane, token), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await api.StatusOfAsync(HttpMethod.Post, $"{Zakupy}/{id}/nie-duplikat", token); // te same kwoty od jednego dostawcy
        return await BodyAsync(await api.PostAsync($"{Zakupy}/{id}/zatwierdz", null, token));
    }

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync(string statusVat = "CzynnyPodatnik")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var konto = await api.RegisterAndLoginAsync();
        var (tenantId, owner) = await api.CreateFirmAsync(konto.AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var obcy = await api.RegisterAndLoginAsync();
        var (_, other) = await api.CreateFirmAsync(obcy.AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner));
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/status-vat", owner, new { odDnia = "2026-01-01", wartosc = statusVat }))
            .ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.NoContent);
        return (api, owner, viewer.AccessToken, other);
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_obca_firma()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var id = await DodajAsync(api, owner, Pojazd());
        var url = $"{Url}/{id}";
        await BodyAsync(await api.PostAsync($"{url}/sposob", new { od = "2026-12-01", sposob = "Wylaczny", podstawa = "ewidencja", licznik = 1000 }, owner));
        var wpis = (await BodyAsync(await api.PostAsync($"{url}/przebieg", Wpis("2026-12-02"), owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (HttpMethod M, string Sciezka, object? Body, bool Odczyt)[] trasy =
        [
            (HttpMethod.Get, Url, null, true), (HttpMethod.Post, Url, Pojazd("KR1"), false), (HttpMethod.Get, $"{Url}/metadane", null, true), (HttpMethod.Get, $"{Url}/metadane-listy", null, true), (HttpMethod.Get, $"{Url}/przebieg/metadane-listy", null, true),
            (HttpMethod.Get, url, null, true), (HttpMethod.Put, url, Pojazd(), false), (HttpMethod.Delete, url, null, false),
            (HttpMethod.Post, $"{url}/sposob", new { od = "2026-12-05", sposob = "Mieszany", licznik = 1100 }, false), (HttpMethod.Put, $"{url}/vat-26", new { data = "2026-12-10" }, false),
            (HttpMethod.Post, $"{url}/wycofaj", new { data = "2026-12-10", licznik = 1100 }, false), (HttpMethod.Post, $"{url}/przywroc", null, false),
            (HttpMethod.Get, $"{url}/rozliczenie?rok=2026", null, true), (HttpMethod.Get, $"{url}/przebieg?dataOd=2026-12-01&dataDo=2026-12-31", null, true),
            (HttpMethod.Post, $"{url}/przebieg", Wpis("2026-12-03"), false), (HttpMethod.Put, $"{url}/przebieg/{wpis}", Wpis("2026-12-03"), false), (HttpMethod.Delete, $"{url}/przebieg/{wpis}", null, false),
            (HttpMethod.Post, $"{url}/przebieg/zamknij", new { rok = 2026, miesiac = 12, licznik = 1100 }, false), (HttpMethod.Post, $"{url}/przebieg/otworz", new { powod = "x" }, false),
            (HttpMethod.Get, $"{url}/korekty-vat", null, true), (HttpMethod.Post, $"{url}/korekty-vat", new { miesiac = "2026-12" }, false),
            (HttpMethod.Get, $"{url}/leasing", null, true), (HttpMethod.Put, $"{url}/leasing", Umowa(), false), (HttpMethod.Delete, $"{url}/leasing", null, false),
        ];
        foreach (var (m, sciezka, body, odczyt) in trasy)
        {
            (await api.StatusOfAsync(m, sciezka, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {sciezka}");
            (await api.StatusOfAsync(m, sciezka, viewer, body)).ShouldBe(odczyt ? HttpStatusCode.OK : HttpStatusCode.Forbidden, $"{m} {sciezka}");
            if (sciezka.Contains(id.ToString(), StringComparison.Ordinal))
            {
                (await api.StatusOfAsync(m, sciezka, other, body)).ShouldBe(HttpStatusCode.NotFound, $"{m} {sciezka}");
            }
        }

        (await api.GetJsonAsync(Url, other)).GetArrayLength().ShouldBe(0);
        await BodyAsync(await api.PostAsync($"{Zakupy}?typ=FZ", Zakup("X/1", id, "eksploatacja"), other), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Walidacja_unikalny_numer_i_usuwanie()
    {
        var (api, owner, _, _) = await SetupAsync();
        await KodAsync(await api.PostAsync(Url, Pojazd("", rodzaj: "rower"), owner), HttpStatusCode.BadRequest, "pojazd.niepoprawny");
        await KodAsync(await api.PostAsync(Url, Pojazd(srodek: Guid.CreateVersion7()), owner), HttpStatusCode.BadRequest, "pojazd.niepoprawny");
        var id = await DodajAsync(api, owner, Pojazd());
        await KodAsync(await api.PostAsync(Url, Pojazd("wa-12345"), owner), HttpStatusCode.Conflict, "pojazd.numer_zajety");
        await BodyAsync(await api.PostAsync($"{Url}/{id}/wycofaj", new { data = "2026-12-01" }, owner));
        var nowy = await DodajAsync(api, owner, Pojazd());
        await KodAsync(await api.PostAsync($"{Url}/{id}/przywroc", null, owner), HttpStatusCode.Conflict, "pojazd.numer_zajety");
        (await api.GetJsonAsync($"{Url}?uzywane=true", owner)).GetArrayLength().ShouldBe(1);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{nowy}", owner)).ShouldBe(HttpStatusCode.NoContent);
        await BodyAsync(await api.PostAsync($"{Url}/{id}/przywroc", null, owner));

        await ZakupAsync(api, owner, Zakup("P/1", id, "eksploatacja"));
        await KodAsync(await api.SendAsync(HttpMethod.Delete, $"{Url}/{id}", null, owner), HttpStatusCode.UnprocessableEntity, "pojazd.uzyty");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/rozliczenie?rok=1", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/przebieg?dataOd=2026-01-01&dataDo=2028-01-01", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Paliwo_samochodu_firmowego_i_prywatnego()
    {
        var (api, owner, _, _) = await SetupAsync();
        var firmowy = await DodajAsync(api, owner, Pojazd());
        var prywatny = await DodajAsync(api, owner, Pojazd("KR1", "prywatny"));

        var f = (await ZakupAsync(api, owner, Zakup("P/1", firmowy, "eksploatacja"))).GetProperty("pozycje")[0];
        (Dec(f, "vatOdliczony"), Dec(f, "procentKup"), Dec(f, "kwotaKosztu")).ShouldBe((11.50m, 75m, 83.63m));
        f.GetProperty("przypisanie").GetProperty("nazwa").GetString().ShouldBe("Skoda Octavia (WA12345)");
        var p = (await ZakupAsync(api, owner, Zakup("P/2", prywatny, "eksploatacja", data: "2026-12-11"))).GetProperty("pozycje")[0];
        (Dec(p, "vatOdliczony"), Dec(p, "kwotaKosztu")).ShouldBe((11.50m, 22.30m));

        // Procent wyższy niż dozwolony dla pojazdu jest odrzucany.
        await BodyAsync(await api.PostAsync($"{Zakupy}?typ=FZ", Zakup("P/3", firmowy, "eksploatacja", procentKup: "100"), owner), HttpStatusCode.BadRequest);
        await BodyAsync(await api.PostAsync($"{Zakupy}?typ=FZ", Zakup("P/4", firmowy, "leasing_kapital"), owner), HttpStatusCode.BadRequest);

        var r = await api.GetJsonAsync($"{Url}/{firmowy}/rozliczenie?rok=2026", owner);
        (Dec(r, "vatOdliczony"), Dec(r, "kwota"), Dec(r, "koszt"), Dec(r, "pozaKosztem")).ShouldBe((11.50m, 111.50m, 83.63m, 27.87m));
        r.GetProperty("wydatki").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}/{firmowy}/rozliczenie?rok=2025", owner)).GetProperty("wydatki").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Leasing_i_polisa_ponad_limit_sa_kosztem_w_proporcji()
    {
        var (api, owner, _, _) = await SetupAsync();
        var bezWartosci = await DodajAsync(api, owner, Pojazd("KR1", "leasing"));
        await BodyAsync(await api.PostAsync($"{Zakupy}?typ=FZ", Zakup("L/0", bezWartosci, "leasing_kapital"), owner), HttpStatusCode.BadRequest);
        var id = await DodajAsync(api, owner, Pojazd(tytul: "leasing", wartosc: "200000.00", polisa: "200000.00"));
        var rata = (await ZakupAsync(api, owner, Zakup("L/1", id, "leasing_kapital", "1000.00"))).GetProperty("pozycje")[0];
        (Dec(rata, "vatOdliczony"), Dec(rata, "kwotaKosztu")).ShouldBe((115m, 557.50m)); // limit 100 000 zł z wartości 200 000 zł
        var odsetki = (await ZakupAsync(api, owner, Zakup("L/2", id, "leasing_odsetki"))).GetProperty("pozycje")[0];
        Dec(odsetki, "kwotaKosztu").ShouldBe(111.50m);
        var ac = (await ZakupAsync(api, owner, Zakup("L/3", id, "ubezpieczenie_ac_gap", "1000.00", data: "2026-12-11"))).GetProperty("pozycje")[0];
        Dec(ac, "kwotaKosztu").ShouldBe(836.25m); // 150 000 / 200 000

        // Szkic zapisany przed zmianą wartości pojazdu nie przejdzie zatwierdzenia ze starą proporcją.
        var szkic = (await BodyAsync(await api.PostAsync($"{Zakupy}?typ=FZ", Zakup("L/4", id, "leasing_kapital", data: "2026-12-12"), owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{id}", Pojazd(tytul: "leasing", wartosc: "250000.00"), owner));
        await KodAsync(await api.PostAsync($"{Zakupy}/{szkic}/zatwierdz", null, owner), HttpStatusCode.UnprocessableEntity, "zakup.przypisanie_nieaktualne");
        (await api.GetJsonAsync($"{Zakupy}/{szkic}", owner)).GetProperty("data").GetProperty("ostrzezenia").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Amortyzacja_samochodu_jest_kosztem_do_limitu()
    {
        var (api, owner, _, _) = await SetupAsync();
        async Task<Guid> SrodekAsync(string numer) => (await BodyAsync(await api.PostAsync("/api/v1/srodki-trwale", new
        {
            rodzaj = "SrodekTrwaly", numerInwentarzowy = numer, nazwa = "Samochód", symbolKst = "741", dataNabycia = "2026-10-01", dataPrzyjecia = "2026-10-01", dataWprowadzenia = "2026-10-01",
            wartoscPoczatkowa = "240000.00", metoda = "liniowa", stawkaWykazuProc = "20",
        }, owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var srodek = await SrodekAsync("ST/1");
        await SrodekAsync("ST/2");
        var id = await DodajAsync(api, owner, Pojazd(srodek: srodek));
        await KodAsync(await api.PostAsync(Url, Pojazd("KR1", srodek: srodek), owner), HttpStatusCode.BadRequest, "pojazd.niepoprawny");

        var n = await BodyAsync(await api.PostAsync("/api/v1/srodki-trwale/odpisy", new { rok = 2026, miesiac = 11 }, owner));
        n.GetProperty("ostrzezenia").GetArrayLength().ShouldBe(1, "samochód bez karty pojazdu");
        var r = await api.GetJsonAsync($"{Url}/{id}/rozliczenie?rok=2026", owner);
        var odpis = r.GetProperty("odpisy")[0];
        (Dec(odpis, "kwota"), Dec(odpis, "koszt"), Dec(odpis, "pozaKosztem")).ShouldBe((4000m, 1666.67m, 2333.33m));
        n.GetProperty("odpisy").EnumerateArray().Select(o => Dec(o, "kosztPodatkowy")).Order().ShouldBe([1666.67m, 4000m]);

        // Narastająco: 8000 zł odpisów to 3333,33 zł kosztu, więc zaokrąglenia miesięcy nie przekroczą limitu.
        var grudzien = await BodyAsync(await api.PostAsync("/api/v1/srodki-trwale/odpisy", new { rok = 2026, miesiac = 12 }, owner));
        grudzien.GetProperty("odpisy").EnumerateArray().Select(o => Dec(o, "kosztPodatkowy")).Order().ShouldBe([1666.66m, 4000m]);

        // „Zdrowie księgi” wskazuje samochód bez karty pojazdu, a bez dostępu do środków trwałych mówi, że tego nie sprawdziło.
        var pojazdy = (await api.GetJsonAsync("/api/v1/zdrowie-ksiegi?okres=2026-11", owner)).GetProperty("kontrole").EnumerateArray().Single(k => k.GetProperty("kod").GetString() == "pojazdy");
        pojazdy.GetProperty("ustalenia").EnumerateArray().Select(u => u.GetProperty("tekst").GetString()!).ShouldHaveSingleItem().ShouldStartWith("ST/2: To samochód osobowy bez karty");

        // Sprzedaż (art. 24 ust. 2a ustawy o PIT): kosztem jest limit 100 000 zł minus odpisy zaliczone do kosztów, a nie cała wartość netto.
        var drugi = (await api.GetJsonAsync("/api/v1/srodki-trwale", owner)).EnumerateArray().Single(x => x.GetProperty("numerInwentarzowy").GetString() == "ST/2").GetProperty("id").GetGuid();
        foreach (var s in new[] { srodek, drugi })
        {
            await BodyAsync(await api.PostAsync($"/api/v1/srodki-trwale/{s}/sprzedaz", new { data = "2026-12-15", opis = "FV/9" }, owner));
        }

        var sprzedany = await BodyAsync(await api.PostAsync($"/api/v1/srodki-trwale/{srodek}/koszt-zbycia", new { }, owner));
        (Dec(sprzedany, "wartoscNetto"), Dec(sprzedany, "kosztZbycia")).ShouldBe((232_000m, 96_666.67m));
        await KodAsync(await api.PostAsync($"/api/v1/srodki-trwale/{drugi}/koszt-zbycia", new { }, owner), HttpStatusCode.UnprocessableEntity, "st.koszt_zbycia_dane");
    }

    [Fact]
    public async Task Ewidencja_przebiegu_vat26_zamkniecie_i_wydruk()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var id = await DodajAsync(api, owner, Pojazd());
        var url = $"{Url}/{id}";
        await KodAsync(await api.PostAsync($"{url}/przebieg", Wpis("2026-11-05"), owner), HttpStatusCode.UnprocessableEntity, "pojazd.bez_ewidencji");
        await KodAsync(await api.PostAsync($"{url}/sposob", new { od = "2026-11-01", sposob = "Wylaczny", podstawa = "ewidencja" }, owner), HttpStatusCode.BadRequest, "pojazd.sposob_niepoprawny");
        var karta = await BodyAsync(await api.PostAsync($"{url}/sposob", new { od = "2026-11-01", sposob = "Wylaczny", podstawa = "ewidencja", licznik = 1000 }, owner));
        karta.GetProperty("okresy")[0].GetProperty("terminVat26").GetString().ShouldBe("2026-12-28", "25 i 26 grudnia to święta, 27 grudnia — niedziela");
        karta.GetProperty("ostrzezenia").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync("/api/v1/kalendarz?dataOd=2026-12-01&dataDo=2026-12-31", owner)).GetRawText().ShouldContain("VAT-26");

        // Wyłącznie w działalności, w terminie VAT-26: pełny VAT i cały koszt.
        var paliwo = (await ZakupAsync(api, owner, Zakup("P/1", id, "eksploatacja", data: "2026-11-10"))).GetProperty("pozycje")[0];
        (Dec(paliwo, "vatOdliczony"), Dec(paliwo, "kwotaKosztu")).ShouldBe((23m, 100m));
        await KodAsync(await api.SendAsync(HttpMethod.Put, $"{url}/vat-26", new { data = "2027-01-01" }, owner), HttpStatusCode.BadRequest, "pojazd.vat26_data");
        (await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{url}/vat-26", new { data = "2026-12-15" }, owner))).GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);

        await KodAsync(await api.PostAsync($"{url}/przebieg", Wpis("2026-12-21"), owner), HttpStatusCode.BadRequest, "przejazd.niepoprawny");
        await BodyAsync(await api.PostAsync($"{url}/przebieg", Wpis("2026-11-20", 50), owner), HttpStatusCode.Created);
        var pierwszy = (await BodyAsync(await api.PostAsync($"{url}/przebieg", Wpis("2026-11-05"), owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{url}/przebieg/{pierwszy}", Wpis("2026-11-05", 120), owner));
        var wpisy = await api.GetJsonAsync($"{url}/przebieg?dataOd=2026-11-06&dataDo=2026-11-30", owner);
        wpisy.GetProperty("wpisy")[0].GetProperty("numer").GetInt32().ShouldBe(2, "numer liczy się od początku ewidencji");
        (await api.GetJsonAsync(url, owner)).GetProperty("data").GetProperty("doZamkniecia").GetProperty("licznikWgWpisow").GetInt32().ShouldBe(1170);

        await KodAsync(await api.PostAsync($"{url}/przebieg/zamknij", new { rok = 2026, miesiac = 11, licznik = 1200 }, owner), HttpStatusCode.UnprocessableEntity, "pojazd.licznik_niezgodny");
        await BodyAsync(await api.PostAsync($"{url}/przebieg/zamknij", new { rok = 2026, miesiac = 13, licznik = 1200 }, owner), HttpStatusCode.BadRequest);
        await BodyAsync(await api.PostAsync($"{url}/przebieg/zamknij", new { rok = 2026, miesiac = 11, licznik = 1170 }, owner));
        await KodAsync(await api.SendAsync(HttpMethod.Delete, $"{url}/przebieg/{pierwszy}", null, owner), HttpStatusCode.UnprocessableEntity, "pojazd.ewidencja_zamknieta");

        var parametry = new { parametry = new Dictionary<string, string> { ["pojazd"] = "WA 12345", ["od"] = "2026-11-01", ["do"] = "2026-11-30" } };
        var raport = await BodyAsync(await api.PostAsync("/api/v1/raporty/pojazdy.przebieg/wykonaj", parametry, viewer));
        raport.GetRawText().ShouldContain("1000");
        raport.GetRawText().ShouldContain("170");
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/pojazdy.przebieg/wykonaj", viewer, new { parametry = new Dictionary<string, string> { ["pojazd"] = "BRAK", ["od"] = "2026-11-01", ["do"] = "2026-11-30" } }))
            .ShouldBe(HttpStatusCode.BadRequest);

        await KodAsync(await api.PostAsync($"{url}/przebieg/otworz", new { powod = "" }, owner), HttpStatusCode.BadRequest, "pojazd.powod");
        await BodyAsync(await api.PostAsync($"{url}/przebieg/otworz", new { powod = "Zły dystans" }, owner));
        (await api.StatusOfAsync(HttpMethod.Delete, $"{url}/przebieg/{pierwszy}", owner)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Metadane_i_akcje_wg_stanu()
    {
        var (api, owner, _, _) = await SetupAsync();
        var id = await DodajAsync(api, owner, Pojazd());
        var m = await api.GetJsonAsync($"{Url}/metadane", owner);
        m.GetProperty("karta").GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("srodekTrwalyId");
        foreach (var f in new[] { "sposob", "vat26", "wycofanie", "zamkniecie", "otwarcie", "przejazd" })
        {
            m.GetProperty(f).GetProperty("pola").GetArrayLength().ShouldBeGreaterThan(0, f);
        }

        var akcje = (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("_actions").EnumerateArray()
            .ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("enabled").GetBoolean());
        (akcje["sposob"], akcje["wpis"], akcje["zamknij"], akcje["przywroc"], akcje["usun"]).ShouldBe((true, false, false, false, true));
        var zakup = await api.GetJsonAsync($"{Zakupy}/metadane-formularza?typ=FZ", owner);
        zakup.GetRawText().ShouldContain("Skoda Octavia (WA12345)");
        zakup.GetRawText().ShouldContain("pojazd.eksploatacja");
    }

    [Fact]
    public async Task Korekta_vat_po_zmianie_uzywania_trafia_do_ewidencji_raz_i_przechodzi_przez_kopie()
    {
        var (api, owner, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/okres-vat", owner, new { odDnia = "2026-01-01", wartosc = "Miesieczny" }))
            .ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.Created, HttpStatusCode.NoContent);
        var bezDanych = await DodajAsync(api, owner, Pojazd("BEZ1"));
        await BodyAsync(await api.PostAsync($"{Url}/{bezDanych}/sposob", new { od = "2026-12-01", sposob = "Wylaczny", podstawa = "ewidencja", licznik = 1 }, owner));
        (await api.GetJsonAsync($"{Url}/{bezDanych}/korekty-vat", owner)).GetProperty("uwagi").GetArrayLength().ShouldBe(1);

        var id = await DodajAsync(api, owner, Pojazd(wartosc: "100000.00", vat: "23000.00"));
        var url = $"{Url}/{id}/korekty-vat";
        (await api.GetJsonAsync(url, owner)).GetProperty("pozycje").GetArrayLength().ShouldBe(0);
        await KodAsync(await api.PostAsync(url, new { miesiac = "2026-12" }, owner), HttpStatusCode.UnprocessableEntity, "pojazd.korekta_vat_brak");
        await BodyAsync(await api.PostAsync(url, new { miesiac = "grudzień" }, owner), HttpStatusCode.BadRequest);

        await BodyAsync(await api.PostAsync($"{Url}/{id}/sposob", new { od = "2026-12-01", sposob = "Wylaczny", podstawa = "ewidencja", licznik = 1000 }, owner));
        var pozycja = (await api.GetJsonAsync(url, owner)).GetProperty("pozycje")[0];
        (pozycja.GetProperty("miesiac").GetString(), pozycja.GetProperty("pozostaloMiesiecy").GetInt32(), Dec(pozycja, "kwota"), Dec(pozycja, "doUjecia")).ShouldBe(("2026-12", 49, 9391.67m, 9391.67m));
        (await api.GetJsonAsync("/api/v1/zdrowie-ksiegi", owner)).GetRawText().ShouldContain("korekta VAT od zakupu za 2026-12");

        var po = await BodyAsync(await api.PostAsync(url, new { miesiac = "2026-12" }, owner));
        Dec(po.GetProperty("pozycje")[0], "doUjecia").ShouldBe(0m);
        await KodAsync(await api.PostAsync(url, new { miesiac = "2026-12" }, owner), HttpStatusCode.UnprocessableEntity, "pojazd.korekta_vat_brak");
        Dec((await api.GetJsonAsync("/api/v1/vat/rozliczenia/2026-12", owner)).GetProperty("zakupy"), "korektaSrodkiTrwale").ShouldBe(9392m);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{id}", owner)).ShouldNotBe(HttpStatusCode.NoContent);

        const string haslo = "bardzo-dlugie-haslo-testowe-1";
        var kopia = (await BodyAsync(await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo }, owner), HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{kopia}/plik", null, owner);
        var (_, nowa) = await api.CreateFirmAsync(owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        await BodyAsync(await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, nowa), HttpStatusCode.Accepted);
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var odtworzony = (await api.GetJsonAsync(Url, nowa)).EnumerateArray().Single(p => p.GetProperty("numerRejestracyjny").GetString() == "WA12345").GetProperty("id").GetGuid();
        Dec((await api.GetJsonAsync($"{Url}/{odtworzony}/korekty-vat", nowa)).GetProperty("pozycje")[0], "doUjecia").ShouldBe(0m);
    }

    [Fact]
    public async Task Firma_zwolniona_z_vat_nie_dostaje_przypomnien_o_korekcie()
    {
        var (api, owner, _, _) = await SetupAsync("ZwolnionyPodmiotowo");
        var id = await DodajAsync(api, owner, Pojazd());
        await BodyAsync(await api.PostAsync($"{Url}/{id}/sposob", new { od = "2026-12-01", sposob = "Wylaczny", podstawa = "ewidencja", licznik = 1 }, owner));
        (await api.GetJsonAsync($"{Url}/{id}/korekty-vat", owner)).GetProperty("dotyczy").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Leasing_harmonogram_zgodny_z_zakupem_i_kalendarzem()
    {
        var (api, owner, _, _) = await SetupAsync();
        var firmowy = await DodajAsync(api, owner, Pojazd("KR1"));
        await KodAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{firmowy}/leasing", Umowa(), owner), HttpStatusCode.UnprocessableEntity, "pojazd.bez_leasingu");
        (await api.GetJsonAsync($"{Url}/{firmowy}/leasing", owner)).GetProperty("umowa").ValueKind.ShouldBe(JsonValueKind.Null);

        var id = await DodajAsync(api, owner, Pojazd(tytul: "leasing", wartosc: "200700.00"));
        var url = $"{Url}/{id}/leasing";
        await KodAsync(await api.SendAsync(HttpMethod.Put, url, Umowa("400.00"), owner), HttpStatusCode.BadRequest, "pojazd.leasing_niepoprawny");
        (await BodyAsync(await api.SendAsync(HttpMethod.Put, url, Umowa("8000.00", 18), owner))).GetProperty("uwagi").GetRawText().ShouldContain("24");

        var l = await BodyAsync(await api.SendAsync(HttpMethod.Put, url, Umowa(), owner));
        var oplaty = l.GetProperty("oplaty").EnumerateArray().ToList();
        (oplaty.Count, Dec(l, "sumaOplat"), Dec(l, "sumaOdsetek")).ShouldBe((38, 198_000m, 18_000m));
        oplaty[^1].GetProperty("koszt").ValueKind.ShouldBe(JsonValueKind.Null);

        // Koszt z harmonogramu to dokładnie koszt faktury wpisanej z tymi samymi kwotami: limit 100 000 zł z wartości 200 700 zł.
        var rata = oplaty[1];
        object Czesc(string wydatek, string netto, string vat) =>
            new { opis = wydatek, kategoria = "uslugi_obce", netto = rata.GetProperty(netto).GetString(), stawkaVat = "23", vat = rata.GetProperty(vat).GetString(), przypisanie = new { obiektId = id, wydatek = $"pojazd.{wydatek}" } };
        var faktura = await ZakupAsync(api, owner, new
        {
            numerObcy = "R/1", dataWystawienia = "2026-11-10", dostawca = new { nazwa = "Leasing SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { Czesc("leasing_kapital", "kapital", "vatKapital"), Czesc("leasing_odsetki", "odsetki", "vatOdsetki") },
        });
        Dec(faktura, "bruttoRazem").ShouldBe(4920m);
        Dec(rata, "koszt").ShouldBe(Dec(faktura, "kosztRazem"));
        Dec(rata, "koszt").ShouldBeLessThan(Dec(rata, "netto"));

        var termin = (await api.GetJsonAsync("/api/v1/kalendarz?dataOd=2027-01-01&dataDo=2027-01-31", owner)).EnumerateArray().Single(t => t.GetProperty("zrodlo").GetString() == "leasing");
        (termin.GetProperty("data").GetString(), Dec(termin, "kwota"), termin.GetProperty("tytul").GetString()).ShouldBe(("2027-01-10", 4920m, "Leasing WA12345: rata 3 z 36"));

        var karta = await api.GetJsonAsync($"{Url}/{id}", owner);
        karta.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("usun-leasing");
        (await api.StatusOfAsync(HttpMethod.Delete, url, owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.GetJsonAsync(url, owner)).GetProperty("oplaty").GetArrayLength().ShouldBe(0);
    }
}
