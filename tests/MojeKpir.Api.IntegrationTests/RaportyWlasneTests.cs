using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Raporty użytkownika (12a-2, ADR-102): zapis, wersje, zakresy, uprawnienia źródła przy uruchomieniu, pola wrażliwe i kopia zapasowa.</summary>
public sealed class RaportyWlasneTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Raporty = "/api/v1/raporty";
    private const string Url = "/api/v1/raporty/definicje";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    private static readonly string[] RaportyIKontrahenci = ["raporty.odczyt", "raporty.wlasne", "raporty.eksport", "kontrahenci.odczyt"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Accountant, string Viewer, string Other, Tokens Login);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<Stan> SetupAsync()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenant, owner) = await api.CreateFirmAsync(login.AccessToken);
        var accountant = await api.AddMemberAsync(factory, owner, tenant, "Accountant");
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        return new Stan(api, tenant, owner, accountant.AccessToken, viewer.AccessToken, other, login);
    }

    private static object Def(string zrodlo = "kontrahenci", object? kolumny = null, object? filtry = null, object? sortowanie = null) =>
        new { zrodlo, kolumny = kolumny ?? new[] { new { pole = "nazwa" }, new { pole = "miejscowosc" } }, filtry, sortowanie };

    private static object[] Filtr(string pole, string op, bool pytaj, params string[] wartosci) => [new { pole, @operator = op, wartosci, pytaj }];

    private static object Nowy(string nazwa, object? definicja = null, string zakres = "ja") =>
        new { zakres, nazwa = new { pl = nazwa, en = nazwa + " EN" }, opis = new { pl = "Opis" }, definicja = definicja ?? Def() };

    private static async Task<JsonElement> UtworzAsync(Stan s, object body, string? token = null) => await BodyAsync(await s.Api.PostAsync(Url, body, token ?? s.Owner), HttpStatusCode.Created);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string Kod(JsonElement e) => e.GetProperty("kod").GetString()!;

    private static async Task KontrahentAsync(Stan s, string nazwa, string miasto, object? polaWlasne = null) =>
        await BodyAsync(await s.Api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa, kraj = "PL", dostawca = false, odbiorca = true, polaWlasne,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = miasto, kraj = "PL" },
        }, s.Owner), HttpStatusCode.Created);

    private async Task<(Guid UserId, string Token, Guid Rola)> CzlonekAsync(Stan s, string[] uprawnienia)
    {
        var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant);
        var rola = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "Rola raportów", uprawnienia }, s.Owner), HttpStatusCode.Created));
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        return (czlonek.UserId, czlonek.AccessToken, rola);
    }

    private static async Task<List<string>> KatalogAsync(Stan s, string token) =>
        [.. (await s.Api.GetJsonAsync(Raporty, token)).GetProperty("raporty").EnumerateArray().Select(Kod)];

    private static Task<HttpStatusCode> WykonajStatusAsync(Stan s, string kod, string token) => s.Api.StatusOfAsync(HttpMethod.Post, $"{Raporty}/{kod}/wykonaj", token, new { parametry = new { } });

    [Fact]
    public async Task Zapis_uruchomienie_eksport_wersje_przywrocenie_i_usuniecie()
    {
        var s = await SetupAsync();
        await KontrahentAsync(s, "Alfa", "Kraków");
        await KontrahentAsync(s, "Beta", "Gdańsk");
        await KontrahentAsync(s, "Gamma", "Kraków");

        var raport = await UtworzAsync(s, Nowy("Miasta", Def(
            kolumny: new object[] { new { pole = "miejscowosc" }, new { pole = "nazwa", funkcja = "liczba", etykieta = new { pl = "Ilu", en = "Count" } } },
            filtry: Filtr("miejscowosc", "zawiera", true, "kra"))));
        Kod(raport).ShouldStartWith("wlasny.");
        raport.GetProperty("wersja").GetInt32().ShouldBe(1);
        raport.GetProperty("moznaZmieniac").GetBoolean().ShouldBeTrue();

        var opis = (await s.Api.GetJsonAsync(Raporty, s.Owner)).GetProperty("raporty").EnumerateArray().Single(r => Kod(r) == Kod(raport));
        opis.GetProperty("wlasny").GetBoolean().ShouldBeTrue();
        opis.GetProperty("nazwa").GetString().ShouldBe("Miasta");

        var wynik = await BodyAsync(await s.Api.PostAsync($"{Raporty}/{Kod(raport)}/wykonaj", new { parametry = new { filtr1 = "kra" } }, s.Owner), HttpStatusCode.OK);
        var wiersz = wynik.GetProperty("wiersze").EnumerateArray().Single();
        wiersz[0].GetString().ShouldBe("Kraków");
        wiersz[1].GetDecimal().ShouldBe(2m);
        wynik.GetProperty("kolumny")[1].GetProperty("etykieta").GetString().ShouldBe("Ilu");
        using (var plik = await s.Api.PostAsync($"{Raporty}/{Kod(raport)}/eksport?format=csv", new { parametry = new { filtr1 = "kra" } }, s.Owner))
        {
            plik.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await plik.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("Kraków");
        }

        // Zmiana tworzy wersję, stara oczekiwana wersja = 409, przywrócenie wraca do treści jako kolejna wersja.
        var zmiana = new { nazwa = new { pl = "Lista" }, definicja = Def(), oczekiwanaWersja = 1 };
        (await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/{Id(raport)}", zmiana, s.Owner), HttpStatusCode.OK)).GetProperty("wersja").GetInt32().ShouldBe(2);
        (await s.Api.StatusOfAsync(HttpMethod.Put, $"{Url}/{Id(raport)}", s.Owner, zmiana)).ShouldBe(HttpStatusCode.Conflict);
        var przywrocony = await BodyAsync(await s.Api.PostAsync($"{Url}/{Id(raport)}/przywroc", new { numer = 1 }, s.Owner), HttpStatusCode.OK);
        przywrocony.GetProperty("wersja").GetInt32().ShouldBe(3);
        przywrocony.GetProperty("nazwa").GetProperty("pl").GetString().ShouldBe("Miasta");
        przywrocony.GetProperty("definicja").ToString().ShouldBe(raport.GetProperty("definicja").ToString());
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/{Id(raport)}/przywroc", s.Owner, new { numer = 99 })).ShouldBe(HttpStatusCode.NotFound);
        var historia = (await s.Api.GetJsonAsync($"{Url}/{Id(raport)}/historia", s.Owner)).EnumerateArray().ToList();
        historia.Select(h => h.GetProperty("numer").GetInt32()).ShouldBe([3, 2, 1]);
        historia[0].GetProperty("przywroconaWersja").GetInt32().ShouldBe(1);

        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{Id(raport)}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Id(raport)}", s.Owner)).ShouldBe(HttpStatusCode.NotFound);
        (await WykonajStatusAsync(s, Kod(raport), s.Owner)).ShouldBe(HttpStatusCode.NotFound);
        foreach (var akcja in new[] { "UtworzRaportWlasny", "ZmienRaportWlasny", "PrzywrocWersjeRaportu", "UsunRaportWlasny" })
        {
            var wpis = (await s.Api.GetJsonAsync($"/api/v1/audyt?akcja={akcja}", s.Owner)).GetProperty("items").EnumerateArray().First();
            wpis.GetProperty("resourceType").GetString().ShouldBe("raport-wlasny", akcja);
            wpis.GetProperty("resourceId").GetString().ShouldBe(Id(raport).ToString(), akcja);
        }
    }

    [Fact]
    public async Task Authz_zakresy_osobisty_i_firmowy_oraz_udostepnienie()
    {
        var s = await SetupAsync();
        var osobisty = await UtworzAsync(s, Nowy("Mój"), s.Accountant);
        var firmowy = await UtworzAsync(s, Nowy("Firmy", zakres: "firma"));
        var (osobistyUrl, firmowyUrl) = ($"{Url}/{Id(osobisty)}", $"{Url}/{Id(firmowy)}");
        var zmiana = new { nazwa = new { pl = "x" }, definicja = Def(), oczekiwanaWersja = 1 };

        (HttpMethod Metoda, string Adres, object? Tresc)[] zadania =
        [
            (HttpMethod.Get, $"{Raporty}/zrodla", null), (HttpMethod.Get, Url, null), (HttpMethod.Get, firmowyUrl, null), (HttpMethod.Get, $"{firmowyUrl}/historia", null),
            (HttpMethod.Post, Url, Nowy("x")), (HttpMethod.Post, $"{Url}/podglad", new { definicja = Def() }), (HttpMethod.Put, firmowyUrl, zmiana),
            (HttpMethod.Post, $"{firmowyUrl}/przywroc", new { numer = 1 }), (HttpMethod.Post, $"{firmowyUrl}/udostepnij", null), (HttpMethod.Delete, firmowyUrl, null),
        ];
        var bezUprawnien = (await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant)).AccessToken;
        foreach (var (metoda, adres, tresc) in zadania)
        {
            (await s.Api.StatusOfAsync(metoda, adres, null!, tresc)).ShouldBe(HttpStatusCode.Unauthorized, adres);
            (await s.Api.StatusOfAsync(metoda, adres, bezUprawnien, tresc)).ShouldBe(HttpStatusCode.Forbidden, adres);
            if (metoda != HttpMethod.Get)
            {
                (await s.Api.StatusOfAsync(metoda, adres, s.Viewer, tresc)).ShouldBe(HttpStatusCode.Forbidden, adres);
            }
        }

        // Raport osobisty widzi tylko autor; firmowy — wszyscy z uprawnieniem do źródła, a zmienia go osoba z raporty.firmowe.
        (await KatalogAsync(s, s.Accountant)).ShouldContain(Kod(osobisty));
        (await KatalogAsync(s, s.Owner)).ShouldNotContain(Kod(osobisty));
        (await s.Api.StatusOfAsync(HttpMethod.Get, osobistyUrl, s.Owner)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Put, osobistyUrl, s.Owner, zmiana)).ShouldBe(HttpStatusCode.NotFound);
        (await WykonajStatusAsync(s, Kod(osobisty), s.Owner)).ShouldBe(HttpStatusCode.NotFound);
        (await WykonajStatusAsync(s, Kod(firmowy), s.Viewer)).ShouldBe(HttpStatusCode.OK);
        (await s.Api.GetJsonAsync(firmowyUrl, s.Viewer)).GetProperty("moznaZmieniac").GetBoolean().ShouldBeFalse();
        (await KatalogAsync(s, s.Other)).ShouldNotContain(Kod(firmowy));

        var (_, pracownik, _) = await CzlonekAsync(s, RaportyIKontrahenci);
        (await s.Api.StatusOfAsync(HttpMethod.Post, Url, pracownik, Nowy("F", zakres: "firma"))).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Put, firmowyUrl, pracownik, zmiana)).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, firmowyUrl, pracownik)).ShouldBe(HttpStatusCode.Forbidden);

        var kopia = await BodyAsync(await s.Api.PostAsync($"{osobistyUrl}/udostepnij", null, s.Accountant), HttpStatusCode.Created);
        kopia.GetProperty("zakres").GetString().ShouldBe("firma");
        Id(kopia).ShouldNotBe(Id(osobisty));
        (await KatalogAsync(s, s.Viewer)).ShouldContain(Kod(kopia));
    }

    [Fact]
    public async Task Uprawnienia_zrodla_i_pol_wrazliwych_obowiazuja_przy_kazdym_uruchomieniu()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.PostAsync("/api/v1/pola-wlasne/definicje", new { typEncji = "kontrahent", klucz = "pin", etykieta = "PIN", typ = "text", wymagane = false, wrazliwe = true, przeszukiwalne = false }, s.Owner), HttpStatusCode.Created);
        await KontrahentAsync(s, "Alfa", "Kraków", new { pin = "4321" });
        var kolumny = new[] { new { pole = "nazwa" }, new { pole = "pole.pin" } };

        // Właściciel ma raporty.wrazliwe; księgowy nie widzi ani pola, ani raportu, który je zawiera.
        var wrazliwy = await UtworzAsync(s, Nowy("Z pinem", Def(kolumny: kolumny), "firma"));
        var wynik = await BodyAsync(await s.Api.PostAsync($"{Raporty}/{Kod(wrazliwy)}/wykonaj", new { parametry = new { } }, s.Owner), HttpStatusCode.OK);
        wynik.GetProperty("wiersze")[0][1].GetString().ShouldBe("4321");
        (await s.Api.GetJsonAsync($"{Raporty}/zrodla", s.Owner)).ToString().ShouldContain("pole.pin");
        (await s.Api.GetJsonAsync($"{Raporty}/zrodla", s.Accountant)).ToString().ShouldNotContain("pole.pin");
        (await KatalogAsync(s, s.Accountant)).ShouldNotContain(Kod(wrazliwy));
        (await WykonajStatusAsync(s, Kod(wrazliwy), s.Accountant)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Raporty}/{Kod(wrazliwy)}/eksport?format=csv", s.Accountant, new { parametry = new { } })).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Id(wrazliwy)}", s.Accountant)).ShouldBe(HttpStatusCode.NotFound);
        foreach (var definicja in new[] { Def(kolumny: kolumny), Def(filtry: Filtr("pole.pin", "zaczyna", false, "4")) })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Post, Url, s.Accountant, Nowy("x", definicja))).ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest);
            (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/podglad", s.Accountant, new { definicja })).ShouldBeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.BadRequest);
        }

        // Wartości pola szyfrowanego nie wolno zapisać jawnie w definicji.
        var zFiltrem = await BodyAsync(
            await s.Api.PostAsync(Url, Nowy("x", Def(filtry: Filtr("pole.pin", "rowne", false, "4321"))), s.Owner), HttpStatusCode.BadRequest);
        zFiltrem.ToString().ShouldContain("PIN");

        // Utrata uprawnienia do źródła działa od razu, także dla autora raportu.
        var (_, token, rola) = await CzlonekAsync(s, RaportyIKontrahenci);
        var wlasny = await UtworzAsync(s, Nowy("Mój"), token);
        (await WykonajStatusAsync(s, Kod(wlasny), token)).ShouldBe(HttpStatusCode.OK);

        // Źródło bez uprawnienia wygląda jak nieistniejące.
        (await s.Api.StatusOfAsync(HttpMethod.Post, Url, token, Nowy("x", Def("faktury", new[] { new { pole = "numer" } })))).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/role/{rola}/uprawnienia/kontrahenci.odczyt", s.Owner)).ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        (await WykonajStatusAsync(s, Kod(wlasny), token)).ShouldBe(HttpStatusCode.NotFound);
        (await KatalogAsync(s, token)).ShouldNotContain(Kod(wlasny));
        (await s.Api.GetJsonAsync(Url, token)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Podglad_i_walidacja_definicji()
    {
        var s = await SetupAsync();
        await KontrahentAsync(s, "Alfa", "Kraków");
        await KontrahentAsync(s, "Beta", "Gdańsk");
        var podglad = await BodyAsync(
            await s.Api.PostAsync($"{Url}/podglad", new { definicja = Def(filtry: Filtr("nazwa", "rowne", true, "alfa")), parametry = new { filtr1 = "beta" } }, s.Owner),
            HttpStatusCode.OK);
        podglad.GetProperty("parametry").EnumerateArray().Single().GetProperty("nazwa").GetString().ShouldBe("filtr1");
        podglad.GetProperty("wynik").GetProperty("wiersze").EnumerateArray().Single()[0].GetString().ShouldBe("Beta");

        object[] zle =
        [
            Nowy("x", Def("nieznane")), Nowy("x", Def(kolumny: Array.Empty<object>())), Nowy("x", Def(kolumny: new[] { new { pole = "haslo" } })),
            Nowy("x", Def(kolumny: new[] { new { pole = "nazwa", funkcja = "suma" } })), Nowy("x", Def(filtry: Filtr("nazwa", "sql", false, "1"))),
            Nowy("x", Def(sortowanie: new[] { new { kolumna = 9 } })), new { zakres = "ja", nazwa = new { pl = string.Empty }, definicja = Def() }, Nowy("<b>x</b>"), Nowy(new string('x', 101)), Nowy("x", zakres: "wszyscy"),
            new { zakres = "ja", nazwa = new { pl = "x" } }, new { zakres = "ja", nazwa = new { }, definicja = Def() },
        ];
        foreach (var body in zle)
        {
            (await s.Api.StatusOfAsync(HttpMethod.Post, Url, s.Owner, body)).ShouldBe(HttpStatusCode.BadRequest, JsonSerializer.Serialize(body));
        }

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/podglad", s.Owner, new { definicja = Def("nieznane") })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Guid.AllBitsSet}", s.Owner)).ShouldBe(HttpStatusCode.NotFound);
        foreach (var kod in new[] { "wlasny.", "wlasny.abc", $"wlasny.{Guid.AllBitsSet:N}" })
        {
            (await WykonajStatusAsync(s, kod, s.Owner)).ShouldBeOneOf(HttpStatusCode.NotFound, HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_raporty_firmy_z_historia_a_osobistych_nie()
    {
        var s = await SetupAsync();
        var firmowy = await UtworzAsync(s, Nowy("Firmowy", zakres: "firma"));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/{Id(firmowy)}", new { nazwa = new { pl = "Firmowy 2" }, definicja = Def(), oczekiwanaWersja = 1 }, s.Owner), HttpStatusCode.OK);
        await UtworzAsync(s, Nowy("Osobisty"));

        var kopia = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted));
        var runner = factory.Services.GetRequiredService<BackupJobRunner>();
        await runner.RunOnceAsync(TestContext.Current.CancellationToken);
        byte[] archiwum;
        using (var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{kopia}/plik", null, s.Owner))
        {
            plik.StatusCode.ShouldBe(HttpStatusCode.OK);
            archiwum = await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        }

        var (_, nowa) = await s.Api.CreateFirmAsync(s.Login.AccessToken, "Docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        var tresc = new ByteArrayContent(archiwum);
        tresc.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(tresc, "plik", "kopia.mkbk");
        var przywrocenie = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, nowa), HttpStatusCode.Accepted));
        await runner.RunOnceAsync(TestContext.Current.CancellationToken);
        (await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{przywrocenie}", nowa)).GetProperty("status").GetString().ShouldBe("Gotowy");

        var raport = (await s.Api.GetJsonAsync(Url, nowa)).EnumerateArray().Single();
        raport.GetProperty("nazwa").GetProperty("pl").GetString().ShouldBe("Firmowy 2");
        raport.GetProperty("zakres").GetString().ShouldBe("firma");
        (await s.Api.GetJsonAsync($"{Url}/{Id(raport)}/historia", nowa)).GetArrayLength().ShouldBe(2);
        (await WykonajStatusAsync(s, Kod(raport), nowa)).ShouldBe(HttpStatusCode.OK);
    }
}
