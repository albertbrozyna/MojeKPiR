using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Układy interfejsu (ADR-062): authz, walidacja, rozwiązywanie użytkownik &gt; firma &gt; domyślny, historia, przywracanie, metadane z układem.</summary>
public sealed class UkladyUiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Uklady = "/api/v1/uklady";
    private const string Formularz = "kontrahent.formularz";
    private const string Lista = "kontrahent.lista";

    private static object Pola(params object[] pola) => new { wersjaSchematu = 1, pola, sekcje = new object[] { new { id = "glowna", etykieta = "Główne", kolumny = 12 } } };

    private static object Pole(string klucz, bool widoczne = true, string? etykieta = null, int kolejnosc = 0, string? sekcja = "glowna", int? wiersz = null, int? kolumna = null, int? szerokosc = null, bool? tylkoDoOdczytu = null) =>
        new { klucz, widoczne, etykieta, kolejnosc, sekcja, wiersz, kolumna, szerokosc, tylkoDoOdczytu };

    private static object Nowy(string zasob, string zakres, object uklad, string nazwa = "Mój układ", bool aktywuj = true) => new { zasob, zakres, nazwa, uklad, aktywuj };

    private async Task<(AuthApi Api, string Owner, string Accountant, string Viewer, string NoPerms, string Other)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, accountant.AccessToken, viewer.AccessToken, none.AccessToken, otherToken);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        r.StatusCode.ShouldBe(expected, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> UtworzAsync(AuthApi api, string token, object body)
    {
        using var r = await api.PostAsync(Uklady, body, token);
        return (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> FormularzMetaAsync(AuthApi api, string token) => await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", token);

    private static JsonElement Pole(JsonElement meta, string nazwa) => meta.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == nazwa);

    [Fact]
    public async Task Authz_brak_tokena_brak_uprawnien_viewer_ksiegowy_wlasciciel()
    {
        var (api, owner, accountant, viewer, none, _) = await SetupAsync();
        var id = Guid.CreateVersion7();
        var wszystkie = new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, $"{Uklady}/zasoby", null), (HttpMethod.Get, $"{Uklady}/rozwiaz?zasob={Formularz}", null), (HttpMethod.Get, Uklady, null), (HttpMethod.Get, $"{Uklady}/{id}", null),
            (HttpMethod.Get, $"{Uklady}/{id}/historia", null), (HttpMethod.Post, Uklady, Nowy(Formularz, "ja", Pola())),
            (HttpMethod.Put, $"{Uklady}/{id}", new { nazwa = "x", uklad = Pola(), oczekiwanaWersja = 1 }), (HttpMethod.Post, $"{Uklady}/{id}/aktywuj", null),
            (HttpMethod.Post, $"{Uklady}/resetuj", new { zasob = Formularz, zakres = "ja" }), (HttpMethod.Post, $"{Uklady}/{id}/przywroc", new { numer = 1 }),
            (HttpMethod.Post, $"{Uklady}/{id}/udostepnij-firmie", new { aktywuj = true }), (HttpMethod.Delete, $"{Uklady}/{id}", null),
        };
        foreach (var (m, p, body) in wszystkie)
        {
            (await api.StatusOfAsync(m, p, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
            using var odp = await api.SendAsync(m, p, body, none);
            odp.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"{m} {p} (bez uprawnień): {await odp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
        }

        // Viewer: odczyt tak, zapis nie (uklady.preferencje).
        (await api.StatusOfAsync(HttpMethod.Get, $"{Uklady}/zasoby", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Uklady}/rozwiaz?zasob={Formularz}", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Uklady, viewer, Nowy(Formularz, "ja", Pola()))).ShouldBe(HttpStatusCode.Forbidden);

        // Księgowy: układ osobisty tak, firmowy (uklady.firma) nie.
        (await api.StatusOfAsync(HttpMethod.Post, Uklady, accountant, Nowy(Formularz, "firma", Pola()))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, Uklady, accountant, Nowy(Formularz, "ja", Pola()))).ShouldBe(HttpStatusCode.Created);

        // Właściciel: układ firmowy tak.
        (await api.StatusOfAsync(HttpMethod.Post, Uklady, owner, Nowy(Formularz, "firma", Pola()))).ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Walidacja_nieznane_pole_ukrycie_wymaganego_xss_rozmiar_zakres()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        async Task<JsonElement> Bad(object body)
        {
            using var r = await api.PostAsync(Uklady, body, owner);
            return await BodyAsync(r, HttpStatusCode.BadRequest);
        }

        // Nieznane pole.
        var nieznane = await Bad(Nowy(Formularz, "ja", Pola(Pole("nie.ma.takiego"))));
        nieznane.GetRawText().ShouldContain("pola[nie.ma.takiego]");

        // Ukrycie pola wymaganego (nazwa) → 400; ukrycie opcjonalnego (telefon) → OK.
        (await Bad(Nowy(Formularz, "ja", Pola(Pole("nazwa", widoczne: false))))).GetRawText().ShouldContain("pola[nazwa]");
        (await api.StatusOfAsync(HttpMethod.Post, Uklady, owner, Nowy(Formularz, "ja", Pola(Pole("telefon", widoczne: false))))).ShouldBe(HttpStatusCode.Created);

        // Etykieta z HTML i znakami sterującymi odrzucona (XSS: etykiety to czysty tekst).
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email", etykieta: "<img src=x onerror=alert(1)>"))));
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email", etykieta: "a\u0007b"))));
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email", etykieta: new string('x', 81)))));
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email")), nazwa: "<b>x</b>"));

        // Sekcja/zakres siatki/duplikat/pole poza siatką.
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email", sekcja: "brak"))));
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email", kolumna: 10, szerokosc: 5))));
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email", szerokosc: 13))));
        await Bad(Nowy(Formularz, "ja", Pola(Pole("email"), Pole("email"))));

        // Rozmiar: zbyt wiele pól.
        await Bad(Nowy(Formularz, "ja", Pola([.. Enumerable.Range(0, 401).Select(i => Pole($"pole{i}"))])));

        // Zasób nieznany, zły zakres, lista z polami formularza, lista ze złym sortowaniem, wszystkie kolumny ukryte.
        await Bad(Nowy("nie.ma", "ja", Pola()));
        await Bad(Nowy(Formularz, "wszyscy", Pola()));
        await Bad(Nowy(Lista, "ja", Pola(Pole("nazwa"))));
        await Bad(Nowy(Lista, "ja", new { wersjaSchematu = 1, kolumny = new object[] { new { klucz = "nazwa" } }, sortowanie = new { klucz = "telefon", kierunek = "asc" } }));
        await Bad(Nowy(Lista, "ja", new { wersjaSchematu = 1, kolumny = new object[] { new { klucz = "nazwa", widoczna = false } } }));
        await Bad(Nowy(Formularz, "ja", new { wersjaSchematu = 2, pola = Array.Empty<object>() }));
    }

    [Fact]
    public async Task Uklad_jest_zwracany_w_metadanych_i_rozwiazywany_uzytkownik_firma_domyslny()
    {
        var (api, owner, accountant, _, _, _) = await SetupAsync();

        // Domyślny: brak układu, pola jak w katalogu.
        var domyslne = await FormularzMetaAsync(api, accountant);
        domyslne.TryGetProperty("uklad", out var brak).ShouldBeTrue();
        brak.ValueKind.ShouldBe(JsonValueKind.Null);
        var etykietaDomyslna = Pole(domyslne, "telefon").GetProperty("label").GetString();

        // Firmowy: etykieta + kolejność + tylko do odczytu.
        var firmowyId = await UtworzAsync(api, owner, Nowy(Formularz, "firma", Pola(
            Pole("nazwa", kolejnosc: 5, wiersz: 1, kolumna: 1, szerokosc: 6), Pole("telefon", etykieta: "Tel. firmowy", kolejnosc: 6, tylkoDoOdczytu: true)), "Firmowy"));
        var zFirmy = await FormularzMetaAsync(api, accountant);
        zFirmy.GetProperty("uklad").GetProperty("zrodlo").GetString().ShouldBe("firma");
        zFirmy.GetProperty("uklad").GetProperty("id").GetGuid().ShouldBe(firmowyId);
        Pole(zFirmy, "telefon").GetProperty("label").GetString().ShouldBe("Tel. firmowy");
        Pole(zFirmy, "telefon").GetProperty("editable").GetBoolean().ShouldBeFalse();
        Pole(zFirmy, "nazwa").GetProperty("order").GetInt32().ShouldBe(5);
        zFirmy.GetProperty("pola").EnumerateArray().First().GetProperty("name").GetString().ShouldBe("nazwa");
        // Układ firmy jest "oczyszczony": zawiera także pola dopisane z katalogu.
        zFirmy.GetProperty("uklad").GetProperty("uklad").GetProperty("pola").GetArrayLength().ShouldBe(zFirmy.GetProperty("pola").GetArrayLength());

        // Osobisty księgowego przesłania firmowy.
        var osobistyId = await UtworzAsync(api, accountant, Nowy(Formularz, "ja", Pola(Pole("telefon", etykieta: "Mój telefon")), "Osobisty"));
        var zOsobistego = await FormularzMetaAsync(api, accountant);
        zOsobistego.GetProperty("uklad").GetProperty("zrodlo").GetString().ShouldBe("uzytkownik");
        Pole(zOsobistego, "telefon").GetProperty("label").GetString().ShouldBe("Mój telefon");
        Pole(zOsobistego, "telefon").GetProperty("editable").GetBoolean().ShouldBeTrue();

        // Właściciel nadal widzi firmowy (osobisty księgowego jest prywatny).
        (await FormularzMetaAsync(api, owner)).GetProperty("uklad").GetProperty("zrodlo").GetString().ShouldBe("firma");

        // Rozwiązanie dla edytora: układ + katalog pól.
        var rozwiazany = await api.GetJsonAsync($"{Uklady}/rozwiaz?zasob={Formularz}", accountant);
        rozwiazany.GetProperty("uklad").GetProperty("id").GetGuid().ShouldBe(osobistyId);
        rozwiazany.GetProperty("rodzaj").GetString().ShouldBe("formularz");
        rozwiazany.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("klucz").GetString() == "nazwa").GetProperty("moznaUkryc").GetBoolean().ShouldBeFalse();

        // Reset osobistego → wraca firmowy; reset firmowego → domyślny.
        using (var r = await api.PostAsync($"{Uklady}/resetuj", new { zasob = Formularz, zakres = "ja" }, accountant))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        var poResecie = await FormularzMetaAsync(api, accountant);
        poResecie.GetProperty("uklad").GetProperty("zrodlo").GetString().ShouldBe("firma");
        Pole(poResecie, "telefon").GetProperty("label").GetString().ShouldBe("Tel. firmowy");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Uklady}/resetuj", accountant, new { zasob = Formularz, zakres = "firma" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Uklady}/resetuj", owner, new { zasob = Formularz, zakres = "firma" })).ShouldBe(HttpStatusCode.NoContent);
        var koniec = await FormularzMetaAsync(api, accountant);
        koniec.GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Null);
        Pole(koniec, "telefon").GetProperty("label").GetString().ShouldBe(etykietaDomyslna);

        // Reaktywacja osobistego (aktywuj) i usunięcie.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Uklady}/{osobistyId}/aktywuj", accountant)).ShouldBe(HttpStatusCode.OK);
        (await FormularzMetaAsync(api, accountant)).GetProperty("uklad").GetProperty("id").GetGuid().ShouldBe(osobistyId);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Uklady}/{osobistyId}", accountant)).ShouldBe(HttpStatusCode.NoContent);
        (await FormularzMetaAsync(api, accountant)).GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Metadane_listy_zawieraja_uklad_ukryte_kolumny_znikaja_kolejnosc_i_szerokosc()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var domyslne = await api.GetJsonAsync("/api/v1/kontrahenci/metadane-listy", owner);
        var nazwyDomyslne = domyslne.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()!).ToArray();
        nazwyDomyslne.Length.ShouldBeGreaterThan(2);
        var pierwsza = nazwyDomyslne[0];
        var ukryta = nazwyDomyslne[1];
        var trzecia = nazwyDomyslne[2];

        var uklad = new
        {
            wersjaSchematu = 1,
            kolumny = new object[]
            {
                new { klucz = ukryta, widoczna = false, kolejnosc = 0 },
                new { klucz = pierwsza, widoczna = true, kolejnosc = 1000, szerokosc = 300, wyrownanie = "right", etykieta = "Pierwsza?" },
                new { klucz = trzecia, widoczna = true, kolejnosc = -5 },
            },
        };
        await UtworzAsync(api, owner, Nowy(Lista, "ja", uklad));
        var meta = await api.GetJsonAsync("/api/v1/kontrahenci/metadane-listy", owner);
        var nazwy = meta.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()!).ToArray();
        nazwy.ShouldNotContain(ukryta);
        nazwy.ShouldContain(pierwsza);
        nazwy[0].ShouldBe(trzecia);
        meta.GetProperty("columns").EnumerateArray().Single(c => c.GetProperty("name").GetString() == pierwsza).GetProperty("label").GetString().ShouldBe("Pierwsza?");
        var kolumnaUkladu = meta.GetProperty("uklad").GetProperty("uklad").GetProperty("kolumny").EnumerateArray().Single(k => k.GetProperty("klucz").GetString() == pierwsza);
        kolumnaUkladu.GetProperty("szerokosc").GetInt32().ShouldBe(300);
        kolumnaUkladu.GetProperty("wyrownanie").GetString().ShouldBe("right");
        // Filtry i sortowania pozostają nietknięte (whitelista zapytania).
        meta.GetProperty("sorts").GetArrayLength().ShouldBe(domyslne.GetProperty("sorts").GetArrayLength());
    }

    [Fact]
    public async Task Historia_przywracanie_konflikt_wersji_i_udostepnianie()
    {
        var (api, owner, accountant, _, _, _) = await SetupAsync();
        var id = await UtworzAsync(api, owner, Nowy(Formularz, "ja", Pola(Pole("telefon", etykieta: "v1")), "Wersjonowany"));

        // Zmiana z poprawną wersją → v2; ze starą → 409.
        using (var r = await api.SendAsync(HttpMethod.Put, $"{Uklady}/{id}", new { nazwa = "Wersjonowany", uklad = Pola(Pole("telefon", etykieta: "v2")), oczekiwanaWersja = 1 }, owner))
        {
            (await BodyAsync(r, HttpStatusCode.OK)).GetProperty("wersja").GetInt32().ShouldBe(2);
        }

        (await api.StatusOfAsync(HttpMethod.Put, $"{Uklady}/{id}", owner, new { nazwa = "x", uklad = Pola(Pole("telefon", etykieta: "v3")), oczekiwanaWersja = 1 })).ShouldBe(HttpStatusCode.Conflict);
        Pole(await FormularzMetaAsync(api, owner), "telefon").GetProperty("label").GetString().ShouldBe("v2");

        // Historia: 2 wersje, najnowsza pierwsza; przywrócenie v1 tworzy v3 (historia nie jest nadpisywana).
        var historia = await api.GetJsonAsync($"{Uklady}/{id}/historia", owner);
        historia.EnumerateArray().Select(w => w.GetProperty("numer").GetInt32()).ToArray().ShouldBe([2, 1]);
        using (var r = await api.PostAsync($"{Uklady}/{id}/przywroc", new { numer = 1 }, owner))
        {
            (await BodyAsync(r, HttpStatusCode.OK)).GetProperty("wersja").GetInt32().ShouldBe(3);
        }

        Pole(await FormularzMetaAsync(api, owner), "telefon").GetProperty("label").GetString().ShouldBe("v1");
        (await api.GetJsonAsync($"{Uklady}/{id}/historia", owner)).GetArrayLength().ShouldBe(3);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Uklady}/{id}/przywroc", owner, new { numer = 99 })).ShouldBe(HttpStatusCode.NotFound);

        // Udostępnienie firmie: księgowy nie może; właściciel tak; księgowy widzi układ firmy.
        var cudzyId = await UtworzAsync(api, accountant, Nowy(Formularz, "ja", Pola(Pole("email", etykieta: "Poczta")), "Księgowego"));
        (await api.StatusOfAsync(HttpMethod.Post, $"{Uklady}/{cudzyId}/udostepnij-firmie", accountant, new { aktywuj = true })).ShouldBe(HttpStatusCode.Forbidden);
        // Cudzy osobisty układ jest dla właściciela niewidoczny.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Uklady}/{cudzyId}/udostepnij-firmie", owner, new { aktywuj = true })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Uklady}/{cudzyId}", owner)).ShouldBe(HttpStatusCode.NotFound);
        using (var r = await api.PostAsync($"{Uklady}/{id}/udostepnij-firmie", new { aktywuj = true }, owner))
        {
            var udostepniony = await BodyAsync(r, HttpStatusCode.Created);
            udostepniony.GetProperty("zakres").GetString().ShouldBe("firma");
        }

        var listaKsiegowego = await api.GetJsonAsync($"{Uklady}?zasob={Formularz}", accountant);
        listaKsiegowego.EnumerateArray().Select(u => u.GetProperty("zakres").GetString()).ShouldBe(["ja", "firma"], ignoreOrder: true);
    }

    [Fact]
    public async Task Pola_wlasne_sa_w_katalogu_i_mozna_je_ukladac_a_obce_pole_nie()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        using (var r = await api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "kontrahent", klucz = "klasa", etykieta = "Klasa klienta", typ = "text", wymagane = true, przeszukiwalne = true }, owner))
        {
            r.StatusCode.ShouldBe(HttpStatusCode.Created, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        var rozwiazany = await api.GetJsonAsync($"{Uklady}/rozwiaz?zasob={Formularz}", owner);
        var wpis = rozwiazany.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("klucz").GetString() == "polaWlasne.klasa");
        wpis.GetProperty("wlasne").GetBoolean().ShouldBeTrue();
        wpis.GetProperty("moznaUkryc").GetBoolean().ShouldBeFalse();
        (await api.StatusOfAsync(HttpMethod.Post, Uklady, owner, Nowy(Formularz, "ja", Pola(Pole("polaWlasne.klasa", etykieta: "Segment"))))).ShouldBe(HttpStatusCode.Created);
        (await api.StatusOfAsync(HttpMethod.Post, Uklady, owner, Nowy(Formularz, "ja", Pola(Pole("polaWlasne.klasa", widoczne: false))))).ShouldBe(HttpStatusCode.BadRequest);
        Pole(await FormularzMetaAsync(api, owner), "polaWlasne.klasa").GetProperty("label").GetString().ShouldBe("Segment");
    }

    [Fact]
    public async Task Firma_formularz_i_katalog_zasobow()
    {
        var (api, owner, _, viewer, _, _) = await SetupAsync();
        var zasoby = await api.GetJsonAsync($"{Uklady}/zasoby", viewer);
        zasoby.EnumerateArray().Select(z => z.GetProperty("klucz").GetString()).ShouldContain("firma.formularz");
        await UtworzAsync(api, owner, Nowy("firma.formularz", "ja", Pola(Pole("email", etykieta: "Poczta firmowa"))));
        var meta = await api.GetJsonAsync("/api/v1/firma/metadane-formularza", owner);
        meta.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "email").GetProperty("label").GetString().ShouldBe("Poczta firmowa");
        meta.GetProperty("uklad").GetProperty("zrodlo").GetString().ShouldBe("uzytkownik");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Uklady}/rozwiaz?zasob=nie.ma", owner)).ShouldBe(HttpStatusCode.NotFound);
    }
}
