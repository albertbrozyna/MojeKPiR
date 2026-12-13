using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Katalog towarów i usług: authz, walidacja (w tym słowniki i stawka z danych reguł), unikalność kodu, wyszukiwanie z kursorem, archiwizacja, pola własne, załączniki, metadane, raport.</summary>
public sealed class KatalogTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/katalog";

    private static object Dane(string kod, string nazwa = "Zeszyt A5", string rodzaj = "towar", string jednostka = "szt", decimal cena = 6.5m, string? stawka = null, object? pola = null) => new
    {
        kod,
        nazwa,
        rodzaj,
        jednostka,
        cenaNetto = cena.ToString(System.Globalization.CultureInfo.InvariantCulture),
        waluta = "PLN",
        stawkaVat = stawka,
        polaWlasne = pola,
    };

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken);
    }

    private static async Task<Guid> CreateAsync(AuthApi api, string token, object body)
    {
        using var r = await api.PostAsync(Url, body, token);
        r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return (await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    private static decimal Dec(JsonElement e) => decimal.Parse(e.GetString()!, System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<JsonElement> ErrorAsync(HttpResponseMessage r, HttpStatusCode status)
    {
        r.StatusCode.ShouldBe(status, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Authz_walidacja_i_unikalnosc_kodu()
    {
        var (api, owner, viewer, other) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, Url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Url, string.Empty, Dane("A1"))).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, Url, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Url, viewer, Dane("A1"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/jednostki", viewer)).ShouldBe(HttpStatusCode.OK);

        foreach (var zle in new[]
        {
            Dane(""), Dane("ma spacje"), Dane("A1", nazwa: ""), Dane("A1", rodzaj: "cos"), Dane("A1", jednostka: ""), Dane("A1", cena: -1m), Dane("A1", cena: 1.23456m),
            Dane("A1", jednostka: "nieznana"), Dane("A1", stawka: "99,5"),
        })
        {
            (await api.StatusOfAsync(HttpMethod.Post, Url, owner, zle)).ShouldBe(HttpStatusCode.BadRequest);
        }

        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?q=a", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?rodzaj=cos", owner)).ShouldBe(HttpStatusCode.BadRequest);

        var id = await CreateAsync(api, owner, Dane("sku-1"));
        var duplikat = await ErrorAsync(await api.PostAsync(Url, Dane("SKU-1", nazwa: "Inna"), owner), HttpStatusCode.Conflict);
        duplikat.GetProperty("code").GetString().ShouldBe("katalog.duplikat_kodu");
        // Ten sam kod w innej firmie jest dozwolony; zarchiwizowana pozycja nadal rezerwuje kod.
        await CreateAsync(api, other, Dane("SKU-1"));
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, Url, owner, Dane("sku-1"))).ShouldBe(HttpStatusCode.Conflict);

        // Zmiana kodu na zajęty też jest konfliktem.
        var drugi = await CreateAsync(api, owner, Dane("SKU-2"));
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{drugi}", owner, Dane("SKU-1"))).ShouldBe(HttpStatusCode.Conflict);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{drugi}", viewer, Dane("SKU-2"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Czlonek_bez_uprawnien_nie_ma_dostepu_do_zadnego_endpointu_katalogu()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var id = await CreateAsync(api, token, Dane("B-1"));
        var bez = (await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId)).AccessToken;

        foreach (var (metoda, sciezka) in new[]
        {
            (HttpMethod.Get, Url), (HttpMethod.Get, $"{Url}/{id}"), (HttpMethod.Get, $"{Url}/{id}/historia"), (HttpMethod.Get, $"{Url}/jednostki"),
            (HttpMethod.Get, $"{Url}/metadane-formularza"), (HttpMethod.Get, $"{Url}/metadane-listy"),
        })
        {
            (await api.StatusOfAsync(metoda, sciezka, bez)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }

        foreach (var (metoda, sciezka) in new[] { (HttpMethod.Post, Url), (HttpMethod.Put, $"{Url}/{id}"), (HttpMethod.Post, $"{Url}/{id}/archiwizuj"), (HttpMethod.Post, $"{Url}/{id}/przywroc") })
        {
            (await api.StatusOfAsync(metoda, sciezka, bez, Dane("B-2"))).ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }
    }

    [Fact]
    public async Task Stawka_vat_jest_walidowana_wzgledem_danych_regul_bez_zaszytych_stawek()
    {
        var (api, owner, _, _) = await SetupAsync();

        // Klucze z danych reguł vat.stawki (tu: dane seedowane przez migrator); nieistniejący klucz jest odrzucany z listą dozwolonych.
        var id = await CreateAsync(api, owner, Dane("V-1", stawka: "ZW"));
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("data").GetProperty("stawkaVat").GetString().ShouldBe("zw");
        var blad = await ErrorAsync(await api.PostAsync(Url, Dane("V-2", stawka: "77"), owner), HttpStatusCode.BadRequest);
        blad.GetProperty("code").GetString().ShouldBe("katalog.stawka_vat");
        blad.GetProperty("errors").GetProperty("stawkaVat")[0].GetString()!.ShouldContain("Dozwolone klucze");

        // Edycja bez zmiany stawki nie wymaga ponownej walidacji; zmiana na niedozwoloną jest odrzucona.
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}", owner, Dane("V-1", nazwa: "Nowa nazwa", stawka: "zw"))).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}", owner, Dane("V-1", stawka: "77"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}", owner, Dane("V-1", stawka: null))).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Wyszukiwanie_filtry_sortowanie_kursor_i_izolacja()
    {
        var (api, owner, _, other) = await SetupAsync();
        foreach (var (kod, nazwa, rodzaj, cena) in new[]
        {
            ("K-3", "Żółw drewniany", "towar", 30m), ("K-1", "Alfa", "usluga", 10m), ("K-2", "Beta", "towar", 20m), ("K-4", "Gamma", "towar", 5m),
        })
        {
            await CreateAsync(api, owner, Dane(kod, nazwa, rodzaj, "szt", cena));
        }

        await CreateAsync(api, other, Dane("K-9", "Alfa cudza"));

        var strona1 = await api.GetJsonAsync($"{Url}?limit=2&sort=nazwa", owner);
        strona1.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nazwa").GetString()).ShouldBe(["Alfa", "Beta"]);
        var cursor = strona1.GetProperty("nextCursor").GetString()!;
        var strona2 = await api.GetJsonAsync($"{Url}?limit=2&sort=nazwa&cursor={Uri.EscapeDataString(cursor)}", owner);
        strona2.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nazwa").GetString()).ShouldBe(["Gamma", "Żółw drewniany"]);
        strona2.GetProperty("nextCursor").ValueKind.ShouldBe(JsonValueKind.Null);

        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?sort=nazwa&cursor=bzdura", owner)).ShouldBe(HttpStatusCode.BadRequest);
        // Kursor nie przenosi się na inne sortowanie.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}?limit=2&sort=kod&cursor={Uri.EscapeDataString(cursor)}", owner)).ShouldBe(HttpStatusCode.BadRequest);

        (await api.GetJsonAsync($"{Url}?sort=-cena", owner)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kod").GetString()).ShouldBe(["K-3", "K-2", "K-1", "K-4"]);
        (await api.GetJsonAsync($"{Url}?sort=kod", owner)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kod").GetString()).ShouldBe(["K-1", "K-2", "K-3", "K-4"]);
        (await api.GetJsonAsync($"{Url}?q=ŻÓŁW", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}?q=k-2", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}?rodzaj=usluga", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Url}?jednostka=szt", owner)).GetProperty("items").GetArrayLength().ShouldBe(4);
        // Znaki specjalne LIKE są traktowane dosłownie.
        (await api.GetJsonAsync($"{Url}?q=%25%25", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        // Izolacja: wyszukiwanie firmy A nie zwraca pozycji B.
        (await api.GetJsonAsync($"{Url}?q=cudza", owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Szczegoly_akcje_historia_archiwizacja_i_przywracanie()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var id = await CreateAsync(api, owner, Dane("S-1"));
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}", owner, Dane("S-1", nazwa: "Zmieniona", cena: 7.25m))).ShouldBe(HttpStatusCode.OK);

        var wlasciciel = await api.GetJsonAsync($"{Url}/{id}", owner);
        wlasciciel.GetProperty("data").GetProperty("nazwa").GetString().ShouldBe("Zmieniona");
        Dec(wlasciciel.GetProperty("data").GetProperty("cenaNetto")).ShouldBe(7.25m);
        var akcjeOwner = wlasciciel.GetProperty("_actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("enabled").GetBoolean());
        akcjeOwner["edytuj"].ShouldBeTrue();
        akcjeOwner.ShouldContainKey("archiwizuj");
        akcjeOwner.ShouldContainKey("zalaczniki");
        var akcjeViewer = (await api.GetJsonAsync($"{Url}/{id}", viewer)).GetProperty("_actions").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a.GetProperty("enabled").GetBoolean());
        akcjeViewer["edytuj"].ShouldBeFalse();
        akcjeViewer["archiwizuj"].ShouldBeFalse();

        (await api.GetJsonAsync($"{Url}/{id}/historia", viewer)).GetArrayLength().ShouldBeGreaterThanOrEqualTo(2);

        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{id}", owner, Dane("S-1"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.GetJsonAsync(Url, owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync($"{Url}?zarchiwizowane=true", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        var zarchiwizowana = await api.GetJsonAsync($"{Url}/{id}", owner);
        zarchiwizowana.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("przywroc");

        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/przywroc", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/przywroc", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.GetJsonAsync(Url, owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Idempotency_key_chroni_przed_dublowaniem_tworzenia()
    {
        var (api, owner, _, _) = await SetupAsync();
        var klucz = Guid.CreateVersion7().ToString();
        async Task<HttpResponseMessage> Wyslij()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = JsonContent.Create(Dane("IDEM-1")) };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", owner);
            request.Headers.Add("Idempotency-Key", klucz);
            return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        }

        using var pierwsza = await Wyslij();
        pierwsza.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var druga = await Wyslij();
        druga.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await api.GetJsonAsync(Url, owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Pola_wlasne_zapis_odczyt_filtr_sortowanie_i_walidacja()
    {
        var (api, owner, _, _) = await SetupAsync();
        using var definicja = await api.PostAsync(
            "/api/v1/pola-wlasne/definicje", new { typEncji = "pozycja-katalogu", klucz = "producent", etykieta = "Producent", typ = "text", przeszukiwalne = true }, owner);
        definicja.StatusCode.ShouldBe(HttpStatusCode.Created, await definicja.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));

        var a = await CreateAsync(api, owner, Dane("P-1", pola: new { producent = "Acme" }));
        await CreateAsync(api, owner, Dane("P-2", pola: new { producent = "Zeta" }));
        await CreateAsync(api, owner, Dane("P-3"));

        (await api.GetJsonAsync($"{Url}/{a}", owner)).GetProperty("data").GetProperty("polaWlasne").GetProperty("producent").GetString().ShouldBe("Acme");
        var filtr = await api.GetJsonAsync($"{Url}?polaWlasne.producent=Zeta", owner);
        filtr.GetProperty("items").EnumerateArray().Single().GetProperty("kod").GetString().ShouldBe("P-2");
        (await api.GetJsonAsync($"{Url}?sort=-polaWlasne.producent", owner)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("kod").GetString()).ShouldBe(["P-3", "P-2", "P-1"]);
        (await api.StatusOfAsync(HttpMethod.Post, Url, owner, Dane("P-4", pola: new { nieznane = "x" }))).ShouldBe(HttpStatusCode.BadRequest);

        var formularz = await api.GetJsonAsync($"{Url}/metadane-formularza", owner);
        formularz.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("polaWlasne.producent");
        var lista = await api.GetJsonAsync($"{Url}/metadane-listy", owner);
        lista.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ShouldContain("polaWlasne.producent");
    }

    [Fact]
    public async Task Metadane_formularza_zgodne_z_walidacja_i_slownikami()
    {
        var (api, owner, viewer, _) = await SetupAsync();
        var id = await CreateAsync(api, owner, Dane("M-1"));

        var pola = (await api.GetJsonAsync($"{Url}/metadane-formularza", owner)).GetProperty("pola").EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
        pola["kod"].GetProperty("required").GetBoolean().ShouldBeTrue();
        pola["kod"].GetProperty("maxLength").GetInt32().ShouldBe(40);
        pola["nazwa"].GetProperty("maxLength").GetInt32().ShouldBe(200);
        pola["cenaNetto"].GetProperty("type").GetString().ShouldBe("decimal");
        pola["jednostka"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ShouldContain("szt");
        // Stawki pochodzą z danych reguł (fabryka testowa nie wymaga weryfikacji), nie z kodu.
        pola["stawkaVat"].GetProperty("type").GetString().ShouldBe("enum");
        pola["stawkaVat"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString()).ShouldContain("zw");
        pola["kod"].GetProperty("editable").GetBoolean().ShouldBeTrue();

        (await api.GetJsonAsync($"{Url}/metadane-formularza?id={id}", viewer)).GetProperty("pola").EnumerateArray().ShouldAllBe(p => !p.GetProperty("editable").GetBoolean());
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/metadane-formularza?id={Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);

        var lista = await api.GetJsonAsync($"{Url}/metadane-listy", viewer);
        var sorty = lista.GetProperty("sorts").EnumerateArray().Select(s => s.GetString()).ToList();
        sorty.ShouldContain("kod");
        sorty.ShouldContain("cena");
        foreach (var kolumna in lista.GetProperty("columns").EnumerateArray().Where(c => c.TryGetProperty("sortable", out var s) && s.GetBoolean()))
        {
            sorty.ShouldContain(kolumna.GetProperty("sortKey").GetString());
        }
    }

    [Fact]
    public async Task Zalaczniki_pozycji_katalogu_zdjecie_i_karta()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var id = await CreateAsync(api, owner, Dane("Z-1"));

        using var wynik = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/zalaczniki", ZalacznikiTestData.Form("pozycja-katalogu", id, ZalacznikiTestData.Pdf(), "karta.pdf"), owner);
        wynik.StatusCode.ShouldBe(HttpStatusCode.Created, await wynik.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        using var obraz = await ZalacznikiTestData.SendFormAsync(
            api, HttpMethod.Post, "/api/v1/zalaczniki", ZalacznikiTestData.Form("pozycja-katalogu", id, [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3], "zdjecie.png", "image/png"), owner);
        obraz.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await api.GetJsonAsync($"/api/v1/zalaczniki?wlascicielTyp=pozycja-katalogu&wlascicielId={id}", viewer)).GetProperty("items").GetArrayLength().ShouldBe(2);
        // Brak uprawnienia katalog.edycja (viewer) i obca firma — odmowa/nieistniejący właściciel.
        using var odViewera = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/zalaczniki", ZalacznikiTestData.Form("pozycja-katalogu", id, ZalacznikiTestData.Pdf()), viewer);
        odViewera.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var obca = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/zalaczniki", ZalacznikiTestData.Form("pozycja-katalogu", id, ZalacznikiTestData.Pdf()), other);
        obca.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Raport_katalog_lista_zawiera_pozycje_pola_wlasne_i_respektuje_uprawnienia()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        using var definicja = await api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "pozycja-katalogu", klucz = "producent", etykieta = "Producent", typ = "text" }, owner);
        definicja.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await CreateAsync(api, owner, Dane("R-1", "Raportowana", cena: 12.5m, pola: new { producent = "Acme" }));
        await CreateAsync(api, other, Dane("R-9", "Cudza"));
        using var plik = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/zalaczniki", ZalacznikiTestData.Form("pozycja-katalogu", id, ZalacznikiTestData.Pdf()), owner);
        plik.StatusCode.ShouldBe(HttpStatusCode.Created);

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/katalog.lista/wykonaj", string.Empty, new { })).ShouldBe(HttpStatusCode.Unauthorized);
        using var wykonanie = await api.PostAsync("/api/v1/raporty/katalog.lista/wykonaj", new { }, viewer);
        var wynik = await ErrorAsync(wykonanie, HttpStatusCode.OK);
        wynik.GetProperty("wiersze").GetArrayLength().ShouldBe(1);
        wynik.GetProperty("kolumny").EnumerateArray().Select(k => k.GetProperty("klucz").GetString()).ShouldContain("pole.producent");
        wynik.GetProperty("wiersze")[0].EnumerateArray().Select(c => c.ValueKind == JsonValueKind.String ? c.GetString() : null).ShouldContain("R-1");

        (await api.GetJsonAsync("/api/v1/raporty", viewer)).GetProperty("raporty").EnumerateArray().Select(r => r.GetProperty("kod").GetString()).ShouldContain("katalog.lista");
        using var zFraza = await api.PostAsync("/api/v1/raporty/katalog.lista/wykonaj", new { parametry = new Dictionary<string, string> { ["fraza"] = "x" } }, owner);
        zFraza.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}

/// <summary>Produkcyjna konfiguracja reguł (wymagana weryfikacja): niezweryfikowane stawki VAT nie są zgadywane — pozycja ze stawką jest odrzucana, bez stawki działa.</summary>
public sealed class KatalogRulesStrictTests(KatalogRulesStrictTests.StrictFactory factory) : IClassFixture<KatalogRulesStrictTests.StrictFactory>
{
    public sealed class StrictFactory : ApiFactory
    {
        protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?> { ["Reguly:WymagajWeryfikacji"] = "true" }));
        }
    }

    [Fact]
    public async Task Niezweryfikowana_regula_blokuje_stawke_ale_nie_pozycje_bez_stawki_a_metadane_degraduja_do_tekstu()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        object Dane(string kod, string? stawka) => new { kod, nazwa = "X", rodzaj = "towar", jednostka = "szt", cenaNetto = "1", waluta = "PLN", stawkaVat = stawka };

        using var zeStawka = await api.PostAsync("/api/v1/katalog", Dane("S-1", "23"), token);
        zeStawka.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await zeStawka.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("code").GetString().ShouldBe("regula.niezweryfikowana");
        using var bezStawki = await api.PostAsync("/api/v1/katalog", Dane("S-2", null), token);
        bezStawki.StatusCode.ShouldBe(HttpStatusCode.Created);

        var pola = (await api.GetJsonAsync("/api/v1/katalog/metadane-formularza", token)).GetProperty("pola").EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);
        pola["stawkaVat"].GetProperty("type").GetString().ShouldBe("text");
    }
}
