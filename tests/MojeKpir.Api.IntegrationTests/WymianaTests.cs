using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Wymiana;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Wymiana danych (ADR-061): authz, walidacja, import (rozpoznaj → podgląd → zatwierdź), duplikaty, idempotencja, eksport, zadania, profile, pola własne, izolacja, backup.</summary>
public sealed class WymianaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Baza = "/api/v1/wymiana";
    private const string Nip1 = "5260250274";
    private const string Nip2 = "1234563218";
    private const string Nip3 = "7740001454";

    private static readonly string Csv = $"Nazwa;NIP;Email\nAlfa Sp. z o.o.;{Nip1};a@example.com\nBeta;{Nip2};b@example.com\n";

    private async Task<(AuthApi Api, string Owner, string Viewer, string None, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, none.AccessToken, otherToken);
    }

    private static MultipartFormDataContent Formularz(string? tresc, Dictionary<string, string>? pola = null, string nazwa = "kontrahenci.csv", byte[]? bajty = null)
    {
        var form = new MultipartFormDataContent("test-boundary-" + Guid.CreateVersion7().ToString("N"));
        foreach (var (k, v) in pola ?? new Dictionary<string, string> { ["encja"] = "kontrahenci" })
        {
            form.Add(new StringContent(v), k);
        }

        if (tresc is not null || bajty is not null)
        {
            form.Add(new ByteArrayContent(bajty ?? Encoding.UTF8.GetBytes(tresc!)), "plik", nazwa);
        }

        return form;
    }

    private static async Task<HttpResponseMessage> WyslijAsync(AuthApi api, string sciezka, string? token, MultipartFormDataContent form, string? idempotency = null)
    {
        using (form)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, sciezka) { Content = form };
            if (token is not null)
            {
                request.Headers.Authorization = new("Bearer", token);
            }

            if (idempotency is not null)
            {
                request.Headers.Add("Idempotency-Key", idempotency);
            }

            return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        }
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        var tekst = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        r.StatusCode.ShouldBe(expected, tekst);
        return JsonSerializer.Deserialize<JsonElement>(tekst);
    }

    private static async Task<JsonElement> PodgladAsync(AuthApi api, string token, string tresc, Dictionary<string, string>? pola = null)
    {
        using var r = await WyslijAsync(api, $"{Baza}/import/podglad", token, Formularz(tresc, pola));
        return await BodyAsync(r, HttpStatusCode.OK);
    }

    private static async Task<JsonElement> ImportAsync(AuthApi api, string token, string tresc, HttpStatusCode oczekiwany = HttpStatusCode.Created, Dictionary<string, string>? pola = null, string? klucz = null)
    {
        using var r = await WyslijAsync(api, $"{Baza}/import", token, Formularz(tresc, pola), klucz);
        return await BodyAsync(r, oczekiwany);
    }

    private static async Task<JsonElement> KontrahenciAsync(AuthApi api, string token, string query = "") => (await api.GetJsonAsync($"/api/v1/kontrahenci{query}", token)).GetProperty("items");

    private static async Task<byte[]> EksportAsync(AuthApi api, string token, string format, object? filtry = null, HttpStatusCode oczekiwany = HttpStatusCode.OK)
    {
        using var r = await api.PostAsync($"{Baza}/eksport", new { encja = "kontrahenci", format, filtry }, token);
        r.StatusCode.ShouldBe(oczekiwany, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_obcy_tenant()
    {
        var (api, owner, viewer, none, other) = await SetupAsync();
        await ImportAsync(api, owner, Csv);
        var imp = (await api.GetJsonAsync($"{Baza}/importy", owner)).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetGuid();
        using var p = await api.PostAsync($"{Baza}/profile", new { nazwa = "P", encja = "kontrahenci", format = "csv", mapowanie = new Dictionary<string, string> { ["Nazwa"] = "nazwa" } }, owner);
        var profil = (await BodyAsync(p, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var z = await api.PostAsync($"{Baza}/eksport/zadania", new { encja = "kontrahenci", format = "csv" }, owner);
        var zadanie = (await BodyAsync(z, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();

        var odczyt = new[] { $"{Baza}/katalog", $"{Baza}/profile", $"{Baza}/profile/{profil}", $"{Baza}/importy", $"{Baza}/importy/{imp}" };
        foreach (var sciezka in odczyt)
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, none)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, viewer)).ShouldBe(HttpStatusCode.OK, sciezka);
        }

        var eksport = new[] { $"{Baza}/eksport/zadania", $"{Baza}/eksport/zadania/{zadanie}", $"{Baza}/eksport/zadania/{zadanie}/plik" };
        foreach (var sciezka in eksport)
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, none)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }

        foreach (var token in new[] { viewer, none })
        {
            foreach (var sciezka in new[] { "import/rozpoznaj", "import/podglad", "import" })
            {
                using var r = await WyslijAsync(api, $"{Baza}/{sciezka}", token, Formularz(Csv));
                r.StatusCode.ShouldBe(HttpStatusCode.Forbidden, sciezka);
            }

            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/profile", token, new { nazwa = "X", encja = "kontrahenci", format = "csv", mapowanie = new Dictionary<string, string>() })).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/profile/{profil}", token)).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/eksport", token, new { encja = "kontrahenci", format = "csv" })).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Baza}/eksport/zadania", token, new { encja = "kontrahenci", format = "csv" })).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/eksport/zadania/{zadanie}", token)).ShouldBe(HttpStatusCode.Forbidden);
        }

        using var bezTokena = await WyslijAsync(api, $"{Baza}/import", null, Formularz(Csv));
        bezTokena.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        // Obcy tenant: nie widzi cudzych zasobów (404) i ma pustą historię.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/importy/{imp}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/profile/{profil}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/eksport/zadania/{zadanie}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/eksport/zadania/{zadanie}/plik", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/eksport/zadania/{zadanie}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/profile/{profil}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync($"{Baza}/importy", other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync($"{Baza}/profile", other)).GetArrayLength().ShouldBe(0);
        (await KontrahenciAsync(api, other)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Katalog_zawiera_encje_formaty_i_limity()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var k = await api.GetJsonAsync($"{Baza}/katalog", owner);
        k.GetProperty("encje").EnumerateArray().Select(e => e.GetProperty("kod").GetString()).ShouldContain("kontrahenci");
        k.GetProperty("formaty").EnumerateArray().Select(e => e.GetProperty("kod").GetString()).ShouldBe(["csv", "json", "xlsx"], ignoreOrder: true);
        k.GetProperty("limity").GetProperty("maksRozmiarBajtow").GetInt64().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Walidacja_brak_pliku_nieznana_encja_format_i_zle_pola()
    {
        var (api, owner, _, _, _) = await SetupAsync();

        using (var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(null)))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(Csv, new() { ["encja"] = "nieistnieje" })))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        using (var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(Csv, new() { ["encja"] = "kontrahenci", ["format"] = "xml" })))
        {
            r.StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
        }

        using (var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(Csv, new() { ["encja"] = "kontrahenci", ["mapowanie"] = "{nie json" })))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(Csv, new() { ["encja"] = "kontrahenci", ["profilId"] = "nie-guid" })))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(Csv, new() { ["encja"] = "kontrahenci", ["mapowanie"] = "{\"Nazwa\":\"nieznane_pole\"}" })))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(Csv, new() { ["encja"] = "kontrahenci", ["opcje"] = "{\"separator\":\"x\"}" })))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var r = await api.PostAsync($"{Baza}/eksport", new { encja = "kontrahenci", format = "pdf" }, owner))
        {
            r.StatusCode.ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.NotFound);
        }

        using (var r = await api.PostAsync($"{Baza}/eksport", new { encja = "", format = "csv" }, owner))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using (var r = await api.PostAsync($"{Baza}/profile", new { nazwa = "", encja = "kontrahenci", format = "csv", mapowanie = new Dictionary<string, string>() }, owner))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/importy/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Rozpoznaj_podglad_i_import_csv_happy_path()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();

        using var rozp = await WyslijAsync(api, $"{Baza}/import/rozpoznaj", owner, Formularz(Csv));
        var r = await BodyAsync(rozp, HttpStatusCode.OK);
        r.GetProperty("format").GetString().ShouldBe("csv");
        r.GetProperty("naglowki").EnumerateArray().Select(x => x.GetString()).ShouldBe(["Nazwa", "NIP", "Email"]);
        r.GetProperty("liczbaWierszy").GetInt32().ShouldBe(2);
        r.GetProperty("sugerowaneMapowanie").GetProperty("NIP").GetString().ShouldBe("identyfikator");

        var podglad = await PodgladAsync(api, owner, Csv);
        podglad.GetProperty("nowe").GetInt32().ShouldBe(2, podglad.GetProperty("bledy").ToString());
        podglad.GetProperty("bledne").GetInt32().ShouldBe(0);
        podglad.GetProperty("moznaZatwierdzic").GetBoolean().ShouldBeTrue();
        (await KontrahenciAsync(api, owner)).GetArrayLength().ShouldBe(0); // podgląd nie zapisuje

        var wynik = await ImportAsync(api, owner, Csv);
        wynik.GetProperty("powtorzony").GetBoolean().ShouldBeFalse();
        wynik.GetProperty("import").GetProperty("utworzono").GetInt32().ShouldBe(2);

        var lista = await KontrahenciAsync(api, owner);
        lista.GetArrayLength().ShouldBe(2);
        lista.EnumerateArray().Select(x => x.GetProperty("nazwa").GetString()).ShouldBe(["Alfa Sp. z o.o.", "Beta"], ignoreOrder: true);

        var historia = (await api.GetJsonAsync($"{Baza}/importy", viewer)).GetProperty("items");
        historia.GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Import_powtorzony_ten_sam_plik_zwraca_200_bez_duplikacji()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        await ImportAsync(api, owner, Csv, klucz: "klucz-1");
        var drugi = await ImportAsync(api, owner, Csv, HttpStatusCode.OK);
        drugi.GetProperty("powtorzony").GetBoolean().ShouldBeTrue();
        (await KontrahenciAsync(api, owner)).GetArrayLength().ShouldBe(2);
        (await api.GetJsonAsync($"{Baza}/importy", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Duplikaty_po_nip_w_bazie_w_pliku_i_tryb_aktualizacji()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        await ImportAsync(api, owner, Csv);

        var plik = $"Nazwa;NIP\nAlfa Zmieniona;{Nip1}\nGamma;{Nip3}\nGamma Dubel;{Nip3}\n";
        var pomin = await PodgladAsync(api, owner, plik);
        pomin.GetProperty("duplikatyWBazie").GetInt32().ShouldBe(1);
        pomin.GetProperty("duplikatyWPliku").GetInt32().ShouldBe(1);
        pomin.GetProperty("nowe").GetInt32().ShouldBe(1);

        var aktualizuj = await PodgladAsync(api, owner, plik, new() { ["encja"] = "kontrahenci", ["tryb"] = "aktualizuj" });
        aktualizuj.GetProperty("aktualizacje").GetInt32().ShouldBe(1);

        var wynik = await ImportAsync(api, owner, plik, pola: new() { ["encja"] = "kontrahenci", ["tryb"] = "aktualizuj" });
        wynik.GetProperty("import").GetProperty("zaktualizowano").GetInt32().ShouldBe(1);
        wynik.GetProperty("import").GetProperty("utworzono").GetInt32().ShouldBe(1);
        var lista = await KontrahenciAsync(api, owner);
        lista.GetArrayLength().ShouldBe(3);
        lista.EnumerateArray().Select(x => x.GetProperty("nazwa").GetString()).ShouldContain("Alfa Zmieniona");
    }

    [Fact]
    public async Task Bledy_blokuja_zatwierdzenie_chyba_ze_pomin_bledne()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var plik = $"Nazwa;NIP\nDobra;{Nip1}\n;{Nip2}\nZly nip;1234567890\n";

        var podglad = await PodgladAsync(api, owner, plik);
        podglad.GetProperty("bledne").GetInt32().ShouldBe(2);
        podglad.GetProperty("moznaZatwierdzic").GetBoolean().ShouldBeFalse();
        podglad.GetProperty("bledy").GetArrayLength().ShouldBeGreaterThan(0);

        using (var r = await WyslijAsync(api, $"{Baza}/import", owner, Formularz(plik)))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        (await KontrahenciAsync(api, owner)).GetArrayLength().ShouldBe(0); // transakcja wycofana

        var wynik = await ImportAsync(api, owner, plik, pola: new() { ["encja"] = "kontrahenci", ["pominBledne"] = "true" });
        wynik.GetProperty("import").GetProperty("utworzono").GetInt32().ShouldBe(1);
        wynik.GetProperty("import").GetProperty("bledne").GetInt32().ShouldBe(2);
        (await KontrahenciAsync(api, owner)).GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Mapowanie_jawne_opcje_i_kodowanie_windows1250()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var plik = $"Firma X,Numer\nŻółć Sp. z o.o.,{Nip1}\n";
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var bajty = Encoding.GetEncoding(1250).GetBytes(plik);
        var pola = new Dictionary<string, string>
        {
            ["encja"] = "kontrahenci",
            ["opcje"] = "{\"separator\":\",\",\"kodowanie\":\"windows-1250\"}",
            ["mapowanie"] = "{\"Firma X\":\"nazwa\",\"Numer\":\"identyfikator\"}",
        };
        using var r = await WyslijAsync(api, $"{Baza}/import", owner, Formularz(null, pola, bajty: bajty));
        (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("import").GetProperty("utworzono").GetInt32().ShouldBe(1);
        (await KontrahenciAsync(api, owner)).EnumerateArray().Single().GetProperty("nazwa").GetString().ShouldBe("Żółć Sp. z o.o.");
    }

    [Fact]
    public async Task Import_json_i_pola_wlasne_jako_kolumny()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        using (var def = await api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "kontrahent", klucz = "segment", etykieta = "Segment", typ = "text", wymagane = false, wrazliwe = false, przeszukiwalne = true }, owner))
        {
            def.StatusCode.ShouldBe(HttpStatusCode.Created, await def.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        var json = $"{{\"schemat\":\"mojekpir.wymiana\",\"wersja\":1,\"encja\":\"kontrahenci\",\"rekordy\":[{{\"nazwa\":\"Json Sp.\",\"identyfikator\":\"{Nip1}\",\"pw.segment\":\"VIP\"}}]}}";
        var pola = new Dictionary<string, string> { ["encja"] = "kontrahenci", ["format"] = "json" };
        (await ImportAsync(api, owner, json, pola: pola)).GetProperty("import").GetProperty("utworzono").GetInt32().ShouldBe(1);

        var eksport = Encoding.UTF8.GetString(await EksportAsync(api, owner, "csv"));
        eksport.ShouldContain("Segment");
        eksport.ShouldContain("VIP");
    }

    [Fact]
    public async Task Eksport_csv_json_xlsx_i_ochrona_przed_wstrzykniecem_formul()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        await ImportAsync(api, owner, $"Nazwa;NIP\n=HYPERLINK(\"http://x\");{Nip1}\nZwykla;{Nip2}\n");

        var csv = Encoding.UTF8.GetString(await EksportAsync(api, owner, "csv"));
        csv.ShouldContain("'=HYPERLINK");
        csv.ShouldContain("Zwykla");

        var json = JsonSerializer.Deserialize<JsonElement>(await EksportAsync(api, owner, "json"));
        json.GetProperty("schemat").GetString().ShouldBe("mojekpir.wymiana");
        json.GetProperty("rekordy").GetArrayLength().ShouldBe(2);

        var xlsx = await EksportAsync(api, owner, "xlsx");
        xlsx[0].ShouldBe((byte)'P'); // ZIP

        // Round-trip: eksport CSV do nowej firmy.
        var other = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(other.AccessToken, "Druga");
        var wynik = await ImportAsync(api, token, csv);
        wynik.GetProperty("import").GetProperty("utworzono").GetInt32().ShouldBe(2);

        // Filtr: tylko pasujące.
        var filtr = Encoding.UTF8.GetString(await EksportAsync(api, owner, "csv", new { q = "Zwykla" }));
        filtr.ShouldContain("Zwykla");
        filtr.ShouldNotContain("HYPERLINK");
    }

    [Fact]
    public async Task Eksport_zadanie_asynchroniczne_pobranie_i_usuniecie()
    {
        var (api, owner, _, _, other) = await SetupAsync();
        await ImportAsync(api, owner, Csv);

        using var z = await api.PostAsync($"{Baza}/eksport/zadania", new { encja = "kontrahenci", format = "json" }, owner);
        var id = (await BodyAsync(z, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/eksport/zadania/{id}/plik", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        await factory.Services.GetRequiredService<WymianaJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await api.GetJsonAsync($"{Baza}/eksport/zadania/{id}", owner);
        stan.GetProperty("status").GetString().ShouldBe("gotowy");
        stan.GetProperty("wiersze").GetInt32().ShouldBe(2);

        using var plik = await api.SendAsync(HttpMethod.Get, $"{Baza}/eksport/zadania/{id}/plik", null, owner);
        plik.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = JsonSerializer.Deserialize<JsonElement>(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        json.GetProperty("rekordy").GetArrayLength().ShouldBe(2);

        (await api.GetJsonAsync($"{Baza}/eksport/zadania", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Baza}/eksport/zadania", other)).GetProperty("items").GetArrayLength().ShouldBe(0);

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/eksport/zadania/{id}", owner)).ShouldBeOneOf(HttpStatusCode.NoContent, HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/eksport/zadania/{id}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Eksport_synchroniczny_ponad_limit_zwraca_422_a_zadanie_dziala()
    {
        var opcje = factory.Services.GetRequiredService<IOptions<WymianaOptions>>().Value;
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (_, owner) = await api.CreateFirmAsync(login.AccessToken);
        await ImportAsync(api, owner, Csv);

        var stare = opcje.MaksWierszyEksportuSynchronicznego;
        opcje.MaksWierszyEksportuSynchronicznego = 1;
        try
        {
            await EksportAsync(api, owner, "csv", oczekiwany: HttpStatusCode.UnprocessableEntity);
        }
        finally
        {
            opcje.MaksWierszyEksportuSynchronicznego = stare;
        }

        using var z = await api.PostAsync($"{Baza}/eksport/zadania", new { encja = "kontrahenci", format = "csv" }, owner);
        z.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Profile_crud_i_uzycie_profilu_w_imporcie()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();
        var dane = new
        {
            nazwa = "Moj profil",
            encja = "kontrahenci",
            format = "csv",
            opcje = new { separator = ";" },
            mapowanie = new Dictionary<string, string> { ["Firma"] = "nazwa", ["Numer"] = "identyfikator" },
        };
        using var c = await api.PostAsync($"{Baza}/profile", dane, owner);
        var id = (await BodyAsync(c, HttpStatusCode.Created)).GetProperty("id").GetGuid();

        (await api.GetJsonAsync($"{Baza}/profile?encja=kontrahenci", viewer)).GetArrayLength().ShouldBe(1);

        using var zle = await api.PostAsync($"{Baza}/profile", new { nazwa = "Zly", encja = "kontrahenci", format = "csv", mapowanie = new Dictionary<string, string> { ["A"] = "brak_pola" } }, owner);
        zle.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var plik = $"Firma;Numer\nProfilowa;{Nip1}\n";
        var pola = new Dictionary<string, string> { ["encja"] = "kontrahenci", ["profilId"] = id.ToString() };
        (await ImportAsync(api, owner, plik, pola: pola)).GetProperty("import").GetProperty("profilId").GetGuid().ShouldBe(id);

        using var put = await api.SendAsync(HttpMethod.Put, $"{Baza}/profile/{id}", new { dane.nazwa, dane.encja, dane.format, dane.opcje, mapowanie = new Dictionary<string, string> { ["Firma"] = "nazwa" } }, owner);
        put.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/profile/{id}", owner)).ShouldBeOneOf(HttpStatusCode.NoContent, HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Baza}/profile/{id}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Zbyt_duzy_plik_jest_odrzucony_413()
    {
        var opcje = factory.Services.GetRequiredService<IOptions<WymianaOptions>>().Value;
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (_, owner) = await api.CreateFirmAsync(login.AccessToken);
        var stare = opcje.MaksRozmiarBajtow;
        opcje.MaksRozmiarBajtow = 100;
        try
        {
            using var r = await WyslijAsync(api, $"{Baza}/import/podglad", owner, Formularz(Csv + new string('x', 500)));
            r.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
        }
        finally
        {
            opcje.MaksRozmiarBajtow = stare;
        }
    }

    [Fact]
    public async Task Kopia_zapasowa_zachowuje_profile_i_historie_importow()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (_, owner) = await api.CreateFirmAsync(login.AccessToken);
        await ImportAsync(api, owner, Csv);
        using var p = await api.PostAsync($"{Baza}/profile", new { nazwa = "P", encja = "kontrahenci", format = "csv", mapowanie = new Dictionary<string, string> { ["Nazwa"] = "nazwa" } }, owner);
        p.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var backupResponse = await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = "bardzo-dlugie-haslo-testowe-1" }, owner);
        var backup = (await BodyAsync(backupResponse, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/{backup}", owner)).GetProperty("status").GetString().ShouldBe("Gotowy");
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        var archiwum = await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        var (_, docelowy) = await api.CreateFirmAsync(login.AccessToken, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("bardzo-dlugie-haslo-testowe-1"), "haslo");
        form.Add(new ByteArrayContent(archiwum), "plik", "kopia.mkbk");
        using var restore = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy);
        restore.StatusCode.ShouldBe(HttpStatusCode.Accepted, await restore.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var restoreId = (await restore.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restoreId}", docelowy)).GetProperty("status").GetString().ShouldBe("Gotowy");

        (await api.GetJsonAsync($"{Baza}/importy", docelowy)).GetProperty("items").GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Baza}/profile", docelowy)).GetArrayLength().ShouldBe(1);
    }
}
