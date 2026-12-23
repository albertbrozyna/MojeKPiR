using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Tłumaczenia po stronie serwera (ADR-064): język żądania, katalogi, nadpisania firmy, ustawienia języka, e-maile.</summary>
public sealed class TlumaczeniaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Baza = "/api/v1/tlumaczenia";
    private const string BrakKontrahenta = "kontrahent.nie_istnieje";

    private async Task<(AuthApi Api, string Owner, string Accountant, string Viewer, string NoPerms, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna firma");
        return (api, token, accountant.AccessToken, viewer.AccessToken, none.AccessToken, otherToken);
    }

    private static async Task<HttpResponseMessage> SendAsync(AuthApi api, HttpMethod method, string path, string? token, string? language = null, object? body = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (language is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", language).ShouldBeTrue();
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

    private static async Task<string> TitleOf(AuthApi api, string path, string? token, string? language, HttpStatusCode expected = HttpStatusCode.NotFound)
    {
        using var response = await SendAsync(api, HttpMethod.Get, path, token, language);
        response.StatusCode.ShouldBe(expected);
        return (await JsonOf(response)).GetProperty("title").GetString()!;
    }

    private static string Kontrahent => $"/api/v1/kontrahenci/{Guid.CreateVersion7()}";

    // ---------- język żądania i ProblemDetails ----------

    [Fact]
    public async Task Accept_Language_en_daje_angielski_ProblemDetails_a_kod_pozostaje_staly()
    {
        var api = new AuthApi(factory);
        var body = new { email = AuthApi.NewEmail(), password = "zle-haslo-zle-haslo" };

        using var pl = await SendAsync(api, HttpMethod.Post, "/api/v1/auth/login", null, null, body);
        using var en = await SendAsync(api, HttpMethod.Post, "/api/v1/auth/login", null, "en-US,en;q=0.9", body);

        pl.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var plJson = await JsonOf(pl);
        var enJson = await JsonOf(en);
        plJson.GetProperty("title").GetString().ShouldBe("Nieprawidłowy adres e-mail lub hasło.");
        enJson.GetProperty("title").GetString().ShouldBe("Invalid e-mail address or password.");
        enJson.GetProperty("code").GetString().ShouldBe(plJson.GetProperty("code").GetString());
        enJson.GetProperty("status").GetInt32().ShouldBe(401);
        en.Content.Headers.ContentLanguage.ShouldBe(["en"]);
        pl.Content.Headers.ContentLanguage.ShouldBe(["pl"]);
    }

    [Fact]
    public async Task Nieznany_jezyk_wraca_do_polskiego_a_wage_q_uwzgledniamy()
    {
        var api = new AuthApi(factory);
        var body = new { email = AuthApi.NewEmail(), password = "zle-haslo-zle-haslo" };

        using var unknown = await SendAsync(api, HttpMethod.Post, "/api/v1/auth/login", null, "xx-YY, zz;q=0.8", body);
        (await JsonOf(unknown)).GetProperty("title").GetString().ShouldBe("Nieprawidłowy adres e-mail lub hasło.");
        unknown.Content.Headers.ContentLanguage.ShouldBe(["pl"]);

        using var weighted = await SendAsync(api, HttpMethod.Post, "/api/v1/auth/login", null, "xx;q=1.0, en;q=0.5", body);
        (await JsonOf(weighted)).GetProperty("title").GetString().ShouldBe("Invalid e-mail address or password.");

        using var garbage = await SendAsync(api, HttpMethod.Post, "/api/v1/auth/login", null, "';DROP TABLE;--, <>;q=abc", body);
        garbage.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Komunikaty_walidacji_sa_tlumaczone_a_klucze_pol_bez_zmian()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var dane = new { rodzaj = "Firma", nazwa = "", kraj = "PL", rodzajIdentyfikatora = "Brak" };

        using var pl = await SendAsync(api, HttpMethod.Post, "/api/v1/kontrahenci", owner, null, dane);
        using var en = await SendAsync(api, HttpMethod.Post, "/api/v1/kontrahenci", owner, "en", dane);

        pl.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var plJson = await JsonOf(pl);
        var enJson = await JsonOf(en);
        plJson.GetProperty("code").GetString().ShouldBe("validation.failed");
        plJson.GetProperty("title").GetString().ShouldBe("Dane wejściowe są niepoprawne.");
        enJson.GetProperty("title").GetString().ShouldBe("The input data is invalid.");
        var plErrors = plJson.GetProperty("errors").EnumerateObject().ToList();
        var enErrors = enJson.GetProperty("errors").EnumerateObject().ToList();
        plErrors.Select(e => e.Name).ShouldBe(enErrors.Select(e => e.Name));
        string.Join(' ', plErrors.SelectMany(e => e.Value.EnumerateArray()).Select(v => v.GetString())).ShouldContain("wymagane");
        string.Join(' ', enErrors.SelectMany(e => e.Value.EnumerateArray()).Select(v => v.GetString())).ShouldContain("required");
    }

    [Fact]
    public async Task Preferencja_konta_firma_i_naglowek_maja_ustalona_kolejnosc()
    {
        var (api, owner, _, viewer, _, other) = await SetupAsync();
        const string polski = "Kontrahent nie istnieje.";
        const string angielski = "The contractor does not exist.";

        // Domyślnie pl; język firmy en dotyczy członków bez własnej preferencji.
        (await TitleOf(api, Kontrahent, viewer, null)).ShouldBe(polski);
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/firma", owner, null, new { jezyk = "en" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TitleOf(api, Kontrahent, viewer, null)).ShouldBe(angielski);
        (await TitleOf(api, Kontrahent, other, null)).ShouldBe(polski);

        // Własny wybór konta wygrywa z językiem firmy; nagłówek wygrywa z kontem.
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/uzytkownik", viewer, null, new { jezyk = "pl" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TitleOf(api, Kontrahent, viewer, null)).ShouldBe(polski);
        (await TitleOf(api, Kontrahent, viewer, "en")).ShouldBe(angielski);

        using var ustawienia = await SendAsync(api, HttpMethod.Get, $"{Baza}/ustawienia", viewer);
        var json = await JsonOf(ustawienia);
        json.GetProperty("uzytkownik").GetString().ShouldBe("pl");
        json.GetProperty("firma").GetString().ShouldBe("en");
        json.GetProperty("domyslny").GetString().ShouldBe("pl");

        // Wyczyszczenie preferencji wraca do języka firmy.
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/uzytkownik", viewer, null, new { jezyk = (string?)null })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TitleOf(api, Kontrahent, viewer, null)).ShouldBe(angielski);
    }

    [Fact]
    public async Task Ustawienia_jezyka_walidacja_i_authz()
    {
        var (api, owner, accountant, viewer, none, _) = await SetupAsync();

        (await SendAsync(api, HttpMethod.Get, $"{Baza}/ustawienia", null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/uzytkownik", null, null, new { jezyk = "en" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/firma", null, null, new { jezyk = "en" })).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        foreach (var token in new[] { none, viewer, accountant })
        {
            (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/firma", token, null, new { jezyk = "en" })).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        // Walidacja: zły kod i nieznany język.
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/uzytkownik", owner, null, new { jezyk = "../../x" })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/firma", owner, null, new { jezyk = (string?)null })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var unknown = await SendAsync(api, HttpMethod.Put, $"{Baza}/ustawienia/firma", owner, null, new { jezyk = "tlh" });
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await JsonOf(unknown)).GetProperty("code").GetString().ShouldBe("tlumaczenia.jezyk_nieznany");
    }

    // ---------- katalogi publiczne ----------

    [Fact]
    public async Task Jezyki_i_katalog_sa_publiczne_z_ETag()
    {
        var api = new AuthApi(factory);

        var jezyki = await api.GetJsonAnonymousAsync($"{Baza}/jezyki");
        var kody = jezyki.EnumerateArray().Select(j => j.GetProperty("kod").GetString()).ToList();
        kody.ShouldContain("pl");
        kody.ShouldContain("en");
        jezyki.EnumerateArray().Single(j => j.GetProperty("kod").GetString() == "pl").GetProperty("domyslny").GetBoolean().ShouldBeTrue();

        using var response = await SendAsync(api, HttpMethod.Get, $"{Baza}/en", null);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var etag = response.Headers.ETag!.Tag;
        var katalog = await JsonOf(response);
        katalog.GetProperty("jezyk").GetString().ShouldBe("en");
        katalog.GetProperty("komunikaty").GetProperty("kontrahent.nie_istnieje").GetString().ShouldBe("The contractor does not exist.");
        // Fallback do języka źródłowego dla kluczy, których en jeszcze nie ma (np. moduły niezmigrowane).
        katalog.GetProperty("komunikaty").GetProperty("webhooki.nie_istnieje").ValueKind.ShouldBe(JsonValueKind.String);

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{Baza}/en", UriKind.Relative));
        request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(etag));
        using var notModified = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
        notModified.StatusCode.ShouldBe(HttpStatusCode.NotModified);

        (await SendAsync(api, HttpMethod.Get, $"{Baza}/tlh", null)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var region = await SendAsync(api, HttpMethod.Get, $"{Baza}/en-GB", null);
        (await JsonOf(region)).GetProperty("jezyk").GetString().ShouldBe("en");
    }

    // ---------- nadpisania firmy ----------

    [Fact]
    public async Task Nadpisanie_firmy_wygrywa_a_obca_firma_go_nie_widzi()
    {
        var (api, owner, _, viewer, _, other) = await SetupAsync();
        const string wlasne = "Nie ma takiego kontrahenta w naszej firmie.";

        using var put = await SendAsync(api, HttpMethod.Put, $"{Baza}/nadpisania", owner, null, new { jezyk = "pl", klucz = BrakKontrahenta, tekst = wlasne });
        put.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await TitleOf(api, Kontrahent, owner, null)).ShouldBe(wlasne);
        (await TitleOf(api, Kontrahent, viewer, null)).ShouldBe(wlasne);
        (await TitleOf(api, Kontrahent, other, null)).ShouldBe("Kontrahent nie istnieje.");

        // Katalog dla frontendu: tylko członek tej firmy widzi nadpisanie; anonim i obca firma — nie.
        var mine = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/pl", owner));
        mine.GetProperty("komunikaty").GetProperty(BrakKontrahenta).GetString().ShouldBe(wlasne);
        var theirs = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/pl", other));
        theirs.GetProperty("komunikaty").GetProperty(BrakKontrahenta).GetString().ShouldBe("Kontrahent nie istnieje.");
        var anonymous = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/pl", null));
        anonymous.GetProperty("komunikaty").GetProperty(BrakKontrahenta).GetString().ShouldBe("Kontrahent nie istnieje.");
        mine.GetProperty("wersja").GetString().ShouldNotBe(theirs.GetProperty("wersja").GetString());

        // Lista i eksport widoczne tylko w swojej firmie.
        (await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/nadpisania", owner))).GetArrayLength().ShouldBe(1);
        (await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/nadpisania", other))).GetArrayLength().ShouldBe(0);
        var export = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/eksport?jezyk=pl", owner));
        export.GetProperty("messages").GetProperty(BrakKontrahenta).GetString().ShouldBe(wlasne);

        // Usunięcie przywraca tekst katalogu.
        (await SendAsync(api, HttpMethod.Delete, $"{Baza}/nadpisania?jezyk=pl&klucz={BrakKontrahenta}", owner)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await TitleOf(api, Kontrahent, owner, null)).ShouldBe("Kontrahent nie istnieje.");
        (await SendAsync(api, HttpMethod.Delete, $"{Baza}/nadpisania?jezyk=pl&klucz={BrakKontrahenta}", owner)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Nadpisanie_obsluguje_placeholdery_i_dziala_per_jezyk()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        using var put = await SendAsync(api, HttpMethod.Put, $"{Baza}/nadpisania", owner, null,
            new { jezyk = "en", klucz = "kontrahent.rachunki_limit", tekst = "Max {max, plural, one {# account} other {# accounts}} here." });
        put.StatusCode.ShouldBe(HttpStatusCode.OK);

        (await TitleOf(api, Kontrahent, owner, "en")).ShouldBe("The contractor does not exist.");
        var katalog = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/en", owner));
        katalog.GetProperty("komunikaty").GetProperty("kontrahent.rachunki_limit").GetString().ShouldStartWith("Max {max, plural");
        var pl = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/pl", owner));
        pl.GetProperty("komunikaty").GetProperty("kontrahent.rachunki_limit").GetString().ShouldStartWith("Najwyżej");
    }

    [Fact]
    public async Task Nadpisania_authz_brak_tokena_zla_rola_obcy_tenant()
    {
        var (api, owner, accountant, viewer, none, other) = await SetupAsync();
        var put = new { jezyk = "pl", klucz = BrakKontrahenta, tekst = "x" };
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/nadpisania", owner, null, put)).StatusCode.ShouldBe(HttpStatusCode.OK);

        var odczyt = new (HttpMethod, string)[] { (HttpMethod.Get, $"{Baza}/nadpisania"), (HttpMethod.Get, $"{Baza}/eksport?jezyk=pl") };
        var zapis = new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Put, $"{Baza}/nadpisania", put),
            (HttpMethod.Delete, $"{Baza}/nadpisania?jezyk=pl&klucz={BrakKontrahenta}", null),
            (HttpMethod.Post, $"{Baza}/nadpisania/import", new { plik = new { language = "pl", messages = new Dictionary<string, string> { [BrakKontrahenta] = "y" } } }),
        };

        foreach (var (m, p) in odczyt)
        {
            (await SendAsync(api, m, p, null)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
            (await SendAsync(api, m, p, none)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{m} {p} (bez uprawnień)");
            (await SendAsync(api, m, p, viewer)).StatusCode.ShouldBe(HttpStatusCode.OK, $"{m} {p} (widz)");
            (await SendAsync(api, m, p, accountant)).StatusCode.ShouldBe(HttpStatusCode.OK, $"{m} {p} (księgowy)");
        }

        foreach (var (m, p, b) in zapis)
        {
            (await SendAsync(api, m, p, null, null, b)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
            foreach (var token in new[] { none, viewer, accountant })
            {
                (await SendAsync(api, m, p, token, null, b)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{m} {p}");
            }
        }

        // Obcy tenant: własny zapis nie dotyka cudzych danych (usunięcie cudzego klucza = 404 w jego firmie).
        (await SendAsync(api, HttpMethod.Delete, $"{Baza}/nadpisania?jezyk=pl&klucz={BrakKontrahenta}", other)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/nadpisania", owner))).GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Nadpisania_walidacja_wejscia()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();

        foreach (var body in new object[]
        {
            new { jezyk = "pl", klucz = "x y", tekst = "a" },
            new { jezyk = "p", klucz = BrakKontrahenta, tekst = "a" },
            new { jezyk = "pl", klucz = BrakKontrahenta, tekst = "" },
            new { jezyk = "pl", klucz = BrakKontrahenta, tekst = new string('a', 4001) },
        })
        {
            (await SendAsync(api, HttpMethod.Put, $"{Baza}/nadpisania", owner, null, body)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        using var unknownKey = await SendAsync(api, HttpMethod.Put, $"{Baza}/nadpisania", owner, null, new { jezyk = "pl", klucz = "nie.ma.takiego.klucza", tekst = "a" });
        unknownKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await JsonOf(unknownKey)).GetProperty("code").GetString().ShouldBe("tlumaczenia.klucz_nieznany");
        (await SendAsync(api, HttpMethod.Put, $"{Baza}/nadpisania", owner, null, new { jezyk = "tlh", klucz = BrakKontrahenta, tekst = "a" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await SendAsync(api, HttpMethod.Get, $"{Baza}/eksport?jezyk=tlh", owner)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Import_i_eksport_katalogu_round_trip()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var plik = new
        {
            language = "pl",
            messages = new Dictionary<string, string> { [BrakKontrahenta] = "Import 1", ["kontrahent.niepoprawny"] = "Import 2", ["nie.ma.klucza"] = "pominięty" },
        };

        using var import = await SendAsync(api, HttpMethod.Post, $"{Baza}/nadpisania/import", owner, null, new { plik });
        import.StatusCode.ShouldBe(HttpStatusCode.OK);
        var wynik = await JsonOf(import);
        wynik.GetProperty("dodano").GetInt32().ShouldBe(2);
        wynik.GetProperty("pominieto").GetInt32().ShouldBe(1);

        var eksport = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/eksport?jezyk=pl", owner));
        eksport.GetProperty("messages").EnumerateObject().Count().ShouldBe(2);

        // Zastąp: nadpisania języka spoza pliku są usuwane.
        var drugi = new { language = "pl", messages = new Dictionary<string, string> { [BrakKontrahenta] = "Import 3" } };
        using var replace = await SendAsync(api, HttpMethod.Post, $"{Baza}/nadpisania/import", owner, null, new { plik = drugi, zastap = true });
        var r = await JsonOf(replace);
        r.GetProperty("zmieniono").GetInt32().ShouldBe(1);
        r.GetProperty("usunieto").GetInt32().ShouldBe(1);
        (await TitleOf(api, Kontrahent, owner, null)).ShouldBe("Import 3");

        // Eksport katalogu modułów jako baza do tłumaczenia.
        var katalog = await JsonOf(await SendAsync(api, HttpMethod.Get, $"{Baza}/eksport?jezyk=en&zakres=katalog", owner));
        katalog.GetProperty("messages").GetProperty("auth.unauthenticated").GetString().ShouldBe("Authentication required.");
    }

    // ---------- e-maile ----------

    [Fact]
    public async Task Email_rejestracji_jest_w_jezyku_zadania()
    {
        var api = new AuthApi(factory);
        var polski = AuthApi.NewEmail();
        var angielski = AuthApi.NewEmail();

        (await SendAsync(api, HttpMethod.Post, "/api/v1/auth/register", null, null, new { email = polski, password = AuthApi.Password })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await SendAsync(api, HttpMethod.Post, "/api/v1/auth/register", null, "en", new { email = angielski, password = AuthApi.Password })).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await factory.DrainOutboxAsync();

        factory.Emails.Last(polski, "potwierdź adres").ShouldNotBeNull().TextBody.ShouldContain("Aby potwierdzić adres e-mail");
        var en = factory.Emails.Last(angielski, "confirm your e-mail").ShouldNotBeNull();
        en.TextBody.ShouldContain("To confirm your e-mail address");
        en.TextBody.ShouldContain("token=");
    }
}
