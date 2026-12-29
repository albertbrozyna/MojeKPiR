using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.PolaWlasne;
using MojeKpir.Domain.SharedKernel.Primitives;
using Npgsql;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class PolaWlasneTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Definicje = "/api/v1/pola-wlasne/definicje";

    private static readonly object[] SlownikKlas =
    [
        new { wartosc = "a", etykieta = "Klasa A" },
        new { wartosc = "b", etykieta = "Klasa B" },
        new { wartosc = "c", etykieta = "Klasa C" },
    ];

    private static readonly string[] TagX = ["x"];
    private static readonly string[] TagXy = ["x", "y"];
    private static readonly string[] TagY = ["y"];

    private static readonly object[] SlownikTagow = [new { wartosc = "x", etykieta = "Iks" }, new { wartosc = "y", etykieta = "Igrek" }];

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, Guid TenantId)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken, tenantId);
    }

    private static object Def(
        string klucz, string typ, string? etykieta = null, bool wymagane = false, object? domyslna = null, object? opcje = null, bool wrazliwe = false,
        bool przeszukiwalne = false, string? grupa = null, string typEncji = "kontrahent") =>
        new { typEncji, klucz, etykieta = etykieta ?? klucz, typ, wymagane, domyslna, opcje, wrazliwe, przeszukiwalne, grupa };

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> CreateDefAsync(AuthApi api, string token, object body)
    {
        using var response = await api.PostAsync(Definicje, body, token);
        return (await ReadAsync(response, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static object Kontrahent(string nazwa, object? pola = null) => new
    {
        rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci",
        rodzajIdentyfikatora = "brak",
        nazwa,
        kraj = "PL",
        dostawca = true,
        odbiorca = false,
        polaWlasne = pola,
    };

    private static async Task<Guid> CreateKontrahentAsync(AuthApi api, string token, string nazwa, object? pola = null)
    {
        using var response = await api.PostAsync("/api/v1/kontrahenci", Kontrahent(nazwa, pola), token);
        return (await ReadAsync(response, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private static async Task<string[]> NazwyAsync(AuthApi api, string token, string query) =>
        [.. (await api.GetJsonAsync($"/api/v1/kontrahenci?{query}", token)).GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nazwa").GetString()!)];

    private async Task<string> RawAsync(Guid tenantId, Guid kontrahentId)
    {
        await using var conn = new NpgsqlConnection(factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", tenantId.ToString());
            await set.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        await using var cmd = new NpgsqlCommand("SELECT pola_wlasne::text FROM kontrahenci WHERE id = @id", conn);
        cmd.Parameters.AddWithValue("id", kontrahentId);
        return (string)(await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    // ---------- definicje ----------

    [Fact]
    public async Task Definicje_authz_i_walidacja()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, Definicje, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/pola-wlasne/typy", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, Definicje, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/pola-wlasne/typy", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Definicje, viewer, Def("uwagi", "text"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/kolejnosc", viewer, new { typEncji = "kontrahent", ids = new[] { Guid.CreateVersion7() } })).ShouldBe(HttpStatusCode.Forbidden);

        var zle = new (string Powod, object Body)[]
        {
            ("klucz wielką literą", Def("Uwagi", "text")),
            ("klucz ze spacją", Def("moje uwagi", "text")),
            ("pusta etykieta", Def("uwagi", "text", etykieta: " ")),
            ("nieznany typ", Def("uwagi", "nieznany")),
            ("nieznana encja", new { typEncji = "nieistniejaca", klucz = "uwagi", etykieta = "U", typ = "text" }),
            ("choice bez słownika", Def("klasa", "choice")),
            ("choice z pustym słownikiem", Def("klasa", "choice", opcje: new { wartosci = Array.Empty<object>() })),
            ("nieznana opcja tekstu", Def("uwagi", "text", opcje: new { cos = 1 })),
            ("niepoprawny wzorzec", Def("uwagi", "text", opcje: new { pattern = "(" })),
            ("domyślna niezgodna z typem", Def("limit", "integer", domyslna: "abc")),
            ("domyślna spoza słownika", Def("klasa", "choice", opcje: new { wartosci = SlownikKlas }, domyslna: "z")),
            ("wrażliwe i przeszukiwalne", Def("pin", "text", wrazliwe: true, przeszukiwalne: true)),
            ("wrażliwe z domyślną", Def("pin", "text", wrazliwe: true, domyslna: "1234")),
            ("referencja do nieznanej encji", Def("partner", "reference", opcje: new { encja = "nieznana" })),
        };
        foreach (var (powod, body) in zle)
        {
            (await api.StatusOfAsync(HttpMethod.Post, Definicje, owner, body)).ShouldBe(HttpStatusCode.BadRequest, powod);
        }

        // Każdy typ ma co najmniej jeden operator filtra, więc przeszukiwalność jest dozwolona (longtext: contains).
        (await api.StatusOfAsync(HttpMethod.Post, Definicje, owner, Def("regulamin", "longtext", przeszukiwalne: true))).ShouldBe(HttpStatusCode.Created);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Definicje}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/{Guid.CreateVersion7()}", owner, new { etykieta = "x" })).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Definicje_cykl_zycia_niezmienne_pola_archiwizacja_i_kolejnosc()
    {
        var (api, owner, viewer, other, _) = await SetupAsync();

        using var created = await api.PostAsync(Definicje, Def("uwagi", "text", "Uwagi", grupa: "Handel", opcje: new { maxLength = 50 }), owner);
        created.Headers.Location.ShouldNotBeNull();
        var body = await ReadAsync(created, HttpStatusCode.Created);
        var id = body.GetProperty("id").GetGuid();
        body.GetProperty("typ").GetString().ShouldBe("text");
        body.GetProperty("kolejnosc").GetInt32().ShouldBe(10);
        body.GetProperty("opcje").GetProperty("maxLength").GetInt32().ShouldBe(50);
        var drugi = await CreateDefAsync(api, owner, Def("limit", "money"));
        var trzeci = await CreateDefAsync(api, owner, Def("waga", "decimal"));

        (await api.StatusOfAsync(HttpMethod.Post, Definicje, owner, Def("uwagi", "text"))).ShouldBe(HttpStatusCode.Conflict);
        (await api.GetJsonAsync($"{Definicje}/{id}", viewer)).GetProperty("klucz").GetString().ShouldBe("uwagi");
        (await api.GetJsonAsync($"{Definicje}?typEncji=kontrahent", viewer)).EnumerateArray().Select(d => d.GetProperty("klucz").GetString()).ShouldBe(["uwagi", "limit", "waga"]);

        // Zmiana: etykieta, wymagalność i opcje — tak; typ, klucz i wrażliwość są niezmienne.
        using var zmiana = await api.SendAsync(HttpMethod.Put, $"{Definicje}/{id}", new { etykieta = "Uwagi handlowe", wymagane = false, przeszukiwalne = true, grupa = "Handel", opcje = new { maxLength = 80 } }, owner);
        var zmieniona = await ReadAsync(zmiana, HttpStatusCode.OK);
        zmieniona.GetProperty("etykieta").GetString().ShouldBe("Uwagi handlowe");
        zmieniona.GetProperty("przeszukiwalne").GetBoolean().ShouldBeTrue();
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/{id}", owner, new { etykieta = "x", typ = "integer" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/{id}", owner, new { etykieta = "x", klucz = "inny" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/{id}", owner, new { etykieta = "x", wrazliwe = true })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/{id}", owner, new { etykieta = "", wymagane = false })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/{id}", viewer, new { etykieta = "x" })).ShouldBe(HttpStatusCode.Forbidden);

        // Kolejność.
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/kolejnosc", owner, new { typEncji = "kontrahent", ids = new[] { trzeci, id, drugi } })).ShouldBe(HttpStatusCode.NoContent);
        (await api.GetJsonAsync($"{Definicje}?typEncji=kontrahent", owner)).EnumerateArray().Select(d => d.GetProperty("klucz").GetString()).ShouldBe(["waga", "uwagi", "limit"]);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/kolejnosc", owner, new { typEncji = "kontrahent", ids = new[] { id, id } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/kolejnosc", owner, new { typEncji = "kontrahent", ids = new[] { Guid.CreateVersion7() } })).ShouldBe(HttpStatusCode.BadRequest);

        // Archiwizacja: znika z domyślnej listy, nigdy nie jest usuwana, klucz nie wraca do użycia.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Definicje}/{id}/archiwizuj", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Definicje}/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Definicje}/{id}/archiwizuj", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.GetJsonAsync(Definicje, owner)).EnumerateArray().Select(d => d.GetProperty("klucz").GetString()).ShouldBe(["waga", "limit"]);
        (await api.GetJsonAsync($"{Definicje}?zarchiwizowane=true", owner)).EnumerateArray().Select(d => d.GetProperty("klucz").GetString()).ShouldBe(["uwagi"]);
        (await api.StatusOfAsync(HttpMethod.Post, Definicje, owner, Def("uwagi", "text"))).ShouldBe(HttpStatusCode.Conflict);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Definicje}/{id}", owner, new { etykieta = "x" })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Definicje}/{id}/przywroc", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Definicje}/{id}/przywroc", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Inny tenant nie widzi cudzych definicji.
        (await api.GetJsonAsync(Definicje, other)).GetArrayLength().ShouldBe(0);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Definicje}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);

        // Historia zmian definicji = dziennik audytu.
        var audyt = await api.GetJsonAsync($"/api/v1/audyt?zasob=pole-wlasne-definicja&idZasobu={id}", owner);
        audyt.ToString().ShouldContain("ArchiwizujDefinicjePola");
    }

    [Fact]
    public async Task Katalog_typow_zawiera_wszystkie_typy_ze_schematami_i_rozszerzalne_encje()
    {
        var (api, owner, _, _, _) = await SetupAsync();

        var katalog = await api.GetJsonAsync("/api/v1/pola-wlasne/typy", owner);

        var typy = katalog.GetProperty("typy").EnumerateArray().ToList();
        typy.Select(t => t.GetProperty("klucz").GetString()).ShouldBe(
            ["bool", "choice", "date", "decimal", "email", "integer", "longtext", "money", "multichoice", "reference", "slownik", "text", "url"]);
        typy.ShouldAllBe(t => t.GetProperty("schematOpcji").GetProperty("type").GetString() == "object" && t.GetProperty("schematWartosci").ValueKind == JsonValueKind.Object);
        typy.Single(t => t.GetProperty("klucz").GetString() == "money").GetProperty("operatoryFiltra").EnumerateArray().Select(o => o.GetString()).ShouldBe(["gt", "lt"]);
        katalog.GetProperty("encje").EnumerateArray().Select(e => e.GetProperty("klucz").GetString()).ShouldContain("kontrahent");
        katalog.GetProperty("celeReferencji").EnumerateArray().Select(e => e.GetString()).ShouldContain("kontrahent");
    }

    // ---------- wartości na kontrahencie ----------

    [Fact]
    public async Task Kontrahent_wartosci_walidacja_wymagalnosc_domyslne_i_scalanie()
    {
        var (api, owner, viewer, other, tenantId) = await SetupAsync();
        await CreateDefAsync(api, owner, Def("klasa", "choice", "Klasa", wymagane: true, domyslna: "b", opcje: new { wartosci = SlownikKlas }, przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("limit", "money", "Limit kredytowy"));
        await CreateDefAsync(api, owner, Def("pin", "text", "PIN", wrazliwe: true));
        await CreateDefAsync(api, owner, Def("tagi", "multichoice", opcje: new { wartosci = SlownikTagow }));

        // Domyślna jest zastosowana, a brak pola wymaganego bez domyślnej blokuje zapis.
        var domyslny = await CreateKontrahentAsync(api, owner, "Domyślny");
        (await api.GetJsonAsync($"/api/v1/kontrahenci/{domyslny}", owner)).GetProperty("data").GetProperty("kontrahent").GetProperty("polaWlasne").GetProperty("klasa").GetString().ShouldBe("b");
        await CreateDefAsync(api, owner, Def("region", "text", wymagane: true));
        using (var brak = await api.PostAsync("/api/v1/kontrahenci", Kontrahent("Bez regionu"), owner))
        {
            var problem = await ReadAsync(brak, HttpStatusCode.BadRequest);
            problem.ToString().ShouldContain("polaWlasne.region");
        }

        var pelny = new { klasa = "a", region = "Mazowsze", limit = new { kwota = "1500.5", waluta = "PLN" }, pin = "PIN-4321", tagi = new[] { "y", "x" } };
        var id = await CreateKontrahentAsync(api, owner, "Pełny", pelny);
        var szczegoly = (await api.GetJsonAsync($"/api/v1/kontrahenci/{id}", viewer)).GetProperty("data").GetProperty("kontrahent").GetProperty("polaWlasne");
        szczegoly.GetProperty("klasa").GetString().ShouldBe("a");
        szczegoly.GetProperty("limit").GetProperty("kwota").GetString().ShouldBe("1500.50");
        szczegoly.GetProperty("pin").GetString().ShouldBe("PIN-4321");
        szczegoly.GetProperty("tagi").EnumerateArray().Select(t => t.GetString()).ShouldBe(["x", "y"]);

        // Pole wrażliwe jest zaszyfrowane w bazie, a lista go nie ujawnia.
        var raw = await RawAsync(tenantId, id);
        raw.ShouldNotContain("PIN-4321");
        raw.ShouldContain("$enc");
        var wLiscie = (await api.GetJsonAsync("/api/v1/kontrahenci?q=Pełny", owner)).GetProperty("items")[0].GetProperty("polaWlasne");
        wLiscie.TryGetProperty("pin", out _).ShouldBeFalse();
        wLiscie.GetProperty("region").GetString().ShouldBe("Mazowsze");

        // Walidacja wartości: nieznany klucz, zły typ, spoza słownika, zła waluta, brak wymaganego (null).
        foreach (var zla in new object[]
        {
            new { nieznane = 1, region = "x" },
            new { region = "x", klasa = "z" },
            new { region = "x", limit = new { kwota = "1.234", waluta = "PLN" } },
            new { region = "x", limit = new { kwota = "1", waluta = "XXX" } },
            new { region = "x", tagi = Array.Empty<string>() },
            new { region = (string?)null },
        })
        {
            using var r = await api.PostAsync("/api/v1/kontrahenci", Kontrahent("Zły", zla), owner);
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest, JsonSerializer.Serialize(zla));
        }

        // Scalanie przy edycji: brak polaWlasne = bez zmian, null usuwa wartość, brakujące klucze zostają.
        var dane = new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Pełny", kraj = "PL", dostawca = true, odbiorca = false };
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", owner, dane)).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync($"/api/v1/kontrahenci/{id}", owner)).GetProperty("data").GetProperty("kontrahent").GetProperty("polaWlasne").GetProperty("pin").GetString().ShouldBe("PIN-4321");
        var scalone = new { dane.rodzaj, dane.rodzajIdentyfikatora, dane.nazwa, dane.kraj, dane.dostawca, dane.odbiorca, polaWlasne = new { klasa = "c", limit = (object?)null } };
        using (var put = await api.SendAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", scalone, owner))
        {
            var pola = (await ReadAsync(put, HttpStatusCode.OK)).GetProperty("polaWlasne");
            pola.GetProperty("klasa").GetString().ShouldBe("c");
            pola.TryGetProperty("limit", out _).ShouldBeFalse();
            pola.GetProperty("region").GetString().ShouldBe("Mazowsze");
            pola.GetProperty("pin").GetString().ShouldBe("PIN-4321");
        }

        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", viewer, scalone)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", owner, new { dane.rodzaj, dane.rodzajIdentyfikatora, dane.nazwa, dane.kraj, dane.dostawca, dane.odbiorca, polaWlasne = new { klasa = "zzz" } }))
            .ShouldBe(HttpStatusCode.BadRequest);

        // Audyt zawiera zmianę pól własnych, ale bez jawnych wartości pól wrażliwych (maska) i bez szyfrogramu.
        var historia = (await api.GetJsonAsync($"/api/v1/kontrahenci/{id}/historia", owner)).ToString();
        historia.ShouldContain("PolaWlasne");
        historia.ShouldContain("***");
        historia.ShouldNotContain("PIN-4321");
        historia.ShouldNotContain("$enc");

        // Inny tenant: brak definicji, więc klucz jest nieznany; referencja do cudzego kontrahenta nie przechodzi.
        using (var obce = await api.PostAsync("/api/v1/kontrahenci", Kontrahent("Cudzy", new { klasa = "a" }), other))
        {
            obce.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        await CreateDefAsync(api, other, Def("partner", "reference", opcje: new { encja = "kontrahent" }));
        var cudzyKontrahent = await CreateKontrahentAsync(api, other, "Własny innej firmy");
        using var wRefObcej = await api.PostAsync("/api/v1/kontrahenci", Kontrahent("Odwołanie", new { partner = id }), other);
        wRefObcej.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var wRefWlasnej = await api.PostAsync("/api/v1/kontrahenci", Kontrahent("Odwołanie 2", new { partner = cudzyKontrahent }), other);
        wRefWlasnej.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Kontrahent_filtrowanie_i_sortowanie_po_polach_wlasnych()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        await CreateDefAsync(api, owner, Def("klasa", "choice", opcje: new { wartosci = SlownikKlas }, przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("limit", "money", przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("waga", "decimal", przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("umowa", "date", przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("tagi", "multichoice", opcje: new { wartosci = SlownikTagow }, przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("uwagi", "text", przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("aktywny", "bool", przeszukiwalne: true));
        await CreateDefAsync(api, owner, Def("pin", "text", wrazliwe: true));
        await CreateDefAsync(api, owner, Def("ukryte", "text"));

        await CreateKontrahentAsync(api, owner, "Alfa", new { klasa = "a", limit = new { kwota = "100", waluta = "PLN" }, waga = 5.5, umowa = "2026-01-15", tagi = TagX, uwagi = "Ala ma kota 100%", aktywny = true, pin = "1", ukryte = "t" });
        await CreateKontrahentAsync(api, owner, "Beta", new { klasa = "b", limit = new { kwota = "1000", waluta = "PLN" }, waga = 20, umowa = "2026-06-01", tagi = TagXy, uwagi = "Ola ma psa", aktywny = false });
        await CreateKontrahentAsync(api, owner, "Gamma", new { klasa = "c", limit = new { kwota = "50", waluta = "EUR" }, waga = 12.25, umowa = "2025-12-31", tagi = TagY, uwagi = "Ala_ma ptaka" });
        await CreateKontrahentAsync(api, owner, "Delta"); // bez żadnych wartości

        (await NazwyAsync(api, owner, "polaWlasne.klasa=a")).ShouldBe(["Alfa"]);
        (await NazwyAsync(api, owner, "polaWlasne.klasa.eq=c")).ShouldBe(["Gamma"]);
        (await NazwyAsync(api, owner, "polaWlasne.waga.gt=10&sort=nazwa")).ShouldBe(["Beta", "Gamma"]);
        (await NazwyAsync(api, owner, "polaWlasne.waga.lt=12.25")).ShouldBe(["Alfa"]);
        (await NazwyAsync(api, owner, "polaWlasne.waga=20")).ShouldBe(["Beta"]);
        (await NazwyAsync(api, owner, "polaWlasne.limit.gt=60&sort=nazwa")).ShouldBe(["Alfa", "Beta"]);
        (await NazwyAsync(api, owner, "polaWlasne.limit.lt=60")).ShouldBe(["Gamma"]);
        (await NazwyAsync(api, owner, "polaWlasne.umowa.gt=2026-01-01&sort=nazwa")).ShouldBe(["Alfa", "Beta"]);
        (await NazwyAsync(api, owner, "polaWlasne.umowa.lt=2026-01-01")).ShouldBe(["Gamma"]);
        (await NazwyAsync(api, owner, "polaWlasne.umowa=2026-06-01")).ShouldBe(["Beta"]);
        (await NazwyAsync(api, owner, "polaWlasne.tagi.contains=y&sort=nazwa")).ShouldBe(["Beta", "Gamma"]);
        (await NazwyAsync(api, owner, "polaWlasne.aktywny=true")).ShouldBe(["Alfa"]);
        (await NazwyAsync(api, owner, "polaWlasne.uwagi.contains=ala&sort=nazwa")).ShouldBe(["Alfa", "Gamma"]);
        (await NazwyAsync(api, owner, "polaWlasne.uwagi.contains=100%25")).ShouldBe(["Alfa"]); // % jest escapowany
        (await NazwyAsync(api, owner, "polaWlasne.uwagi.contains=a_m")).ShouldBe(["Gamma"]); // _ jest escapowany (nie dopasowuje „a m”)
        (await NazwyAsync(api, owner, "polaWlasne.uwagi=Ola ma psa")).ShouldBe(["Beta"]);
        (await NazwyAsync(api, owner, "polaWlasne.klasa=a&polaWlasne.waga.gt=1")).ShouldBe(["Alfa"]);
        (await NazwyAsync(api, owner, "polaWlasne.klasa=a&polaWlasne.waga.gt=10")).ShouldBeEmpty();

        // Wstrzyknięcie SQL w kluczu/wartości jest zwykłym (parametryzowanym) tekstem.
        (await NazwyAsync(api, owner, "polaWlasne.uwagi=x'%20OR%20'1'='1")).ShouldBeEmpty();
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?polaWlasne.uwagi'%20OR%201=1--=x", owner)).ShouldBe(HttpStatusCode.BadRequest);

        // Niedozwolone: pole wrażliwe, nieprzeszukiwalne, nieznane, zły operator, zła wartość, za dużo filtrów.
        foreach (var zle in new[]
        {
            "polaWlasne.pin=1", "polaWlasne.ukryte=t", "polaWlasne.nieznane=1", "polaWlasne.klasa.gt=a", "polaWlasne.waga.gt=abc", "polaWlasne.umowa.gt=1.1.2026",
            "polaWlasne.limit.eq=100", "polaWlasne.klasa=", "polaWlasne.aktywny=maybe",
            "polaWlasne.a=1&polaWlasne.b=1&polaWlasne.c=1&polaWlasne.d=1&polaWlasne.e=1&polaWlasne.f=1",
        })
        {
            (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kontrahenci?{zle}", owner)).ShouldBe(HttpStatusCode.BadRequest, zle);
        }

        // Sortowanie rosnąco/malejąco (liczbowe, nie tekstowe: 5.5 < 12.25 < 20), kwota po kwocie, tekst, data; braki wartości na końcu przy rosnącym.
        (await NazwyAsync(api, owner, "sort=polaWlasne.waga")).ShouldBe(["Alfa", "Gamma", "Beta", "Delta"]);
        (await NazwyAsync(api, owner, "sort=-polaWlasne.waga")).ShouldBe(["Delta", "Beta", "Gamma", "Alfa"]);
        (await NazwyAsync(api, owner, "sort=polaWlasne.limit")).ShouldBe(["Gamma", "Alfa", "Beta", "Delta"]);
        (await NazwyAsync(api, owner, "sort=polaWlasne.umowa")).ShouldBe(["Gamma", "Alfa", "Beta", "Delta"]);
        (await NazwyAsync(api, owner, "sort=polaWlasne.klasa")).ShouldBe(["Alfa", "Beta", "Gamma", "Delta"]);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?sort=polaWlasne.pin", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?sort=polaWlasne.tagi", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?sort=polaWlasne.nieznane", owner)).ShouldBe(HttpStatusCode.BadRequest);

        // Kursor zachowuje sortowanie po polu własnym.
        var strona1 = await api.GetJsonAsync("/api/v1/kontrahenci?sort=polaWlasne.waga&limit=2", owner);
        strona1.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("nazwa").GetString()).ShouldBe(["Alfa", "Gamma"]);
        var kursor = Uri.EscapeDataString(strona1.GetProperty("nextCursor").GetString()!);
        (await api.GetJsonAsync($"/api/v1/kontrahenci?sort=polaWlasne.waga&limit=2&cursor={kursor}", owner)).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("nazwa").GetString()).ShouldBe(["Beta", "Delta"]);
    }

    [Fact]
    public async Task Archiwizacja_definicji_ukrywa_wartosci_ale_ich_nie_usuwa()
    {
        var (api, owner, _, _, tenantId) = await SetupAsync();
        var defId = await CreateDefAsync(api, owner, Def("uwagi", "text", przeszukiwalne: true));
        var id = await CreateKontrahentAsync(api, owner, "Alfa", new { uwagi = "zachowaj" });

        (await api.StatusOfAsync(HttpMethod.Post, $"{Definicje}/{defId}/archiwizuj", owner)).ShouldBe(HttpStatusCode.NoContent);

        var po = (await api.GetJsonAsync($"/api/v1/kontrahenci/{id}", owner)).GetProperty("data").GetProperty("kontrahent");
        (po.TryGetProperty("polaWlasne", out var pola) ? pola.ValueKind : JsonValueKind.Null).ShouldBe(JsonValueKind.Null);
        (await RawAsync(tenantId, id)).ShouldContain("zachowaj");
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kontrahenci?polaWlasne.uwagi=zachowaj", owner)).ShouldBe(HttpStatusCode.BadRequest);
        var dane = new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Alfa", kraj = "PL", dostawca = true, odbiorca = false };
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", owner, new { dane.rodzaj, dane.rodzajIdentyfikatora, dane.nazwa, dane.kraj, dane.dostawca, dane.odbiorca, polaWlasne = new { uwagi = "x" } }))
            .ShouldBe(HttpStatusCode.BadRequest);
        var metaPo = await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", owner);
        metaPo.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldNotContain("polaWlasne.uwagi");

        // Edycja innych danych nie niszczy ukrytej wartości.
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{id}", owner, new { dane.rodzaj, dane.rodzajIdentyfikatora, nazwa = "Alfa 2", dane.kraj, dane.dostawca, dane.odbiorca })).ShouldBe(HttpStatusCode.OK);
        (await RawAsync(tenantId, id)).ShouldContain("zachowaj");

        (await api.StatusOfAsync(HttpMethod.Post, $"{Definicje}/{defId}/przywroc", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.GetJsonAsync($"/api/v1/kontrahenci/{id}", owner)).GetProperty("data").GetProperty("kontrahent").GetProperty("polaWlasne").GetProperty("uwagi").GetString().ShouldBe("zachowaj");
    }

    [Fact]
    public async Task Metadane_ui_zawieraja_pola_wlasne_dynamicznie_per_tenant()
    {
        var (api, owner, viewer, other, _) = await SetupAsync();
        await CreateDefAsync(api, owner, Def("klasa", "choice", "Klasa klienta", wymagane: true, opcje: new { wartosci = SlownikKlas }, przeszukiwalne: true, grupa: "Handel"));
        await CreateDefAsync(api, owner, Def("waga", "decimal", "Waga", przeszukiwalne: true, opcje: new { min = 0, max = 100, scale = 1 }));
        await CreateDefAsync(api, owner, Def("pin", "text", "PIN", wrazliwe: true));

        var pola = (await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", owner)).GetProperty("pola").EnumerateArray().ToList();
        var klasa = pola.Single(p => p.GetProperty("name").GetString() == "polaWlasne.klasa");
        klasa.GetProperty("type").GetString().ShouldBe("enum");
        klasa.GetProperty("label").GetString().ShouldBe("Klasa klienta");
        klasa.GetProperty("section").GetString().ShouldBe("Handel");
        klasa.GetProperty("required").GetBoolean().ShouldBeTrue();
        klasa.GetProperty("editable").GetBoolean().ShouldBeTrue();
        klasa.GetProperty("options").EnumerateArray().Select(o => o.GetProperty("label").GetString()).ShouldBe(["Klasa A", "Klasa B", "Klasa C"]);
        var waga = pola.Single(p => p.GetProperty("name").GetString() == "polaWlasne.waga");
        decimal.Parse(waga.GetProperty("min").GetString()!, System.Globalization.CultureInfo.InvariantCulture).ShouldBe(0);
        decimal.Parse(waga.GetProperty("max").GetString()!, System.Globalization.CultureInfo.InvariantCulture).ShouldBe(100);
        waga.GetProperty("section").GetString().ShouldBe("Pola własne");
        pola.Select(p => p.GetProperty("order").GetInt32()).ShouldBe(pola.Select(p => p.GetProperty("order").GetInt32()).Order());

        var viewerPola = (await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", viewer)).GetProperty("pola").EnumerateArray().ToList();
        viewerPola.Single(p => p.GetProperty("name").GetString() == "polaWlasne.klasa").GetProperty("editable").GetBoolean().ShouldBeFalse();

        var lista = await api.GetJsonAsync("/api/v1/kontrahenci/metadane-listy", owner);
        lista.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ShouldContain("polaWlasne.waga");
        lista.GetProperty("columns").EnumerateArray().Select(c => c.GetProperty("name").GetString()).ShouldNotContain("polaWlasne.pin");
        lista.GetProperty("filters").EnumerateArray().Select(f => f.GetProperty("name").GetString()).ShouldBe(["polaWlasne.klasa", "polaWlasne.waga", "q", "oznaczenie", "kraj", "zarchiwizowani"], ignoreOrder: true);
        var sorts = lista.GetProperty("sorts").EnumerateArray().Select(s => s.GetString()!).ToList();
        sorts.ShouldBe(["nazwa", "polaWlasne.klasa", "polaWlasne.waga", "utworzono"], ignoreOrder: true);
        foreach (var sort in sorts)
        {
            (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/kontrahenci?sort={sort}", owner)).ShouldBe(HttpStatusCode.OK, sort);
        }

        // Inny tenant widzi tylko pola podstawowe.
        (await api.GetJsonAsync("/api/v1/kontrahenci/metadane-formularza", other)).GetProperty("pola").EnumerateArray()
            .Select(p => p.GetProperty("name").GetString()).ShouldAllBe(n => !n!.StartsWith("polaWlasne.", StringComparison.Ordinal));
        (await api.GetJsonAsync("/api/v1/kontrahenci/metadane-listy", other)).GetProperty("sorts").EnumerateArray().Select(s => s.GetString()).ShouldBe(["nazwa", "utworzono"]);
    }

    [Fact]
    public async Task Rownolegla_edycja_definicji_konczy_sie_konfliktem_wspolbieznosci()
    {
        var (api, owner, _, _, tenantId) = await SetupAsync();
        var id = await CreateDefAsync(api, owner, Def("konflikt", "text"));

        async Task<(IServiceScope Scope, IUnitOfWork Uow, DefinicjaPola Pole)> OtworzAsync()
        {
            var scope = factory.Services.CreateScope();
            var sp = scope.ServiceProvider;
            sp.GetRequiredService<ITenantContext>().Set(new TenantId(tenantId), null);
            var uow = sp.GetRequiredService<IUnitOfWork>();
            await uow.BeginAsync(TestContext.Current.CancellationToken);
            var pole = await sp.GetRequiredService<IDefinicjaPolaRepository>().GetAsync(new DefinicjaPolaId(id), TestContext.Current.CancellationToken);
            return (scope, uow, pole!);
        }

        var (scopeA, uowA, poleA) = await OtworzAsync();
        var (scopeB, uowB, poleB) = await OtworzAsync();
        using (scopeA)
        using (scopeB)
        {
            poleA.UstawKolejnosc(7).IsSuccess.ShouldBeTrue();
            await uowA.CommitAsync(TestContext.Current.CancellationToken);

            poleB.UstawKolejnosc(9).IsSuccess.ShouldBeTrue();
            await Should.ThrowAsync<ConcurrencyConflictException>(() => uowB.CommitAsync(TestContext.Current.CancellationToken));
        }

        (await api.GetJsonAsync($"{Definicje}/{id}", owner)).GetProperty("kolejnosc").GetInt32().ShouldBe(7);
    }

    [Fact]
    public async Task Indeks_GIN_i_funkcje_sql_pol_wlasnych_dzialaja_na_bazie()
    {
        await using var conn = new NpgsqlConnection(factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var tx = await conn.BeginTransactionAsync(TestContext.Current.CancellationToken);

        async Task<string> ScalarAsync(string sql)
        {
            await using var cmd = new NpgsqlCommand(sql, conn, tx);
            return Convert.ToString(await cmd.ExecuteScalarAsync(TestContext.Current.CancellationToken), System.Globalization.CultureInfo.InvariantCulture)!;
        }

        (await ScalarAsync("SELECT pola_wlasne_liczba('{\"a\":12.5}'::jsonb, 'a')")).ShouldBe("12.5");
        (await ScalarAsync("SELECT pola_wlasne_kwota('{\"k\":{\"kwota\":\"7.25\",\"waluta\":\"PLN\"}}'::jsonb, 'k')")).ShouldBe("7.25");
        (await ScalarAsync("SELECT pola_wlasne_tekst('{\"t\":\"abc\"}'::jsonb, 't')")).ShouldBe("abc");

        // Indeks GIN (jsonb_path_ops) obsługuje filtry „@>”; planer (z predykatem RLS tenanta) może wybrać inny indeks na pustej tabeli,
        // więc sprawdzamy definicję indeksu, a nie plan.
        var definicja = await ScalarAsync("SELECT indexdef FROM pg_indexes WHERE indexname = 'ix_kontrahenci_pola_wlasne_gin'");
        definicja.ShouldContain("USING gin");
        definicja.ShouldContain("jsonb_path_ops");
        definicja.ShouldContain("pola_wlasne");
    }
}
