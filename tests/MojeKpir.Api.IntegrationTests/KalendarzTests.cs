using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kalendarz;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class KalendarzTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Baza = "/api/v1/kalendarz";
    private const string Pow = "/api/v1/powiadomienia";

    private sealed record Firma(AuthApi Api, string Owner, string OwnerEmail, Guid OwnerId, string Accountant, string Viewer, Guid ViewerId, string NoPerms, string Other);

    private static string[] K(params string[] k) => k;

    private static object Dane(
        string tytul = "Termin testowy", string data = "2026-03-10", string czestotliwosc = "Brak", int interwal = 1, string przesuniecie = "Brak", int[]? przypomnienia = null,
        Guid? adresat = null, string? doDaty = null, int? liczba = null) =>
        new { tytul, data, czestotliwosc, interwal, przesuniecie, przypomnijDniWczesniej = przypomnienia ?? [7, 1], adresatUserId = adresat, powtarzajDo = doDaty, liczbaWystapien = liczba, aktywny = true };

    private async Task<Firma> SetupAsync()
    {
        var api = new AuthApi(factory);
        var email = AuthApi.NewEmail();
        var owner = await api.RegisterAndLoginAsync(email);
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var ownerId = (await api.GetJsonAsync("/api/v1/account", token)).GetProperty("id").GetGuid();
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var none = await api.AddMemberWithoutPermissionsAsync(factory, token, tenantId);
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return new Firma(api, token, email, ownerId, accountant.AccessToken, viewer.AccessToken, viewer.UserId, none.AccessToken, otherToken);
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        r.StatusCode.ShouldBe(expected, await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return await r.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    private static async Task<Guid> CreateAsync(Firma f, object? dane = null)
    {
        using var r = await f.Api.PostAsync($"{Baza}/terminy", dane ?? Dane(), f.Owner);
        return (await BodyAsync(r, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    private async Task RunRemindersAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KalendarzJobRunner>().RunRemindersOnceAsync(TestContext.Current.CancellationToken);
    }

    private async Task RunDigestAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<KalendarzJobRunner>().RunDigestOnceAsync(TestContext.Current.CancellationToken);
    }

    private static async Task<JsonElement[]> ListAsync(Firma f, string token, string query = "") =>
        [.. (await f.Api.GetJsonAsync($"{Pow}{query}", token)).EnumerateArray()];

    [Fact]
    public async Task Authz_kalendarza_brak_tokena_zla_rola_i_obcy_tenant()
    {
        var f = await SetupAsync();
        var id = await CreateAsync(f);
        var wszystkie = new (HttpMethod, string)[]
        {
            (HttpMethod.Get, $"{Baza}?dataOd=2026-03-01&dataDo=2026-03-31"), (HttpMethod.Get, $"{Baza}/zrodla"), (HttpMethod.Put, $"{Baza}/zrodla"), (HttpMethod.Get, $"{Baza}/terminy"),
            (HttpMethod.Post, $"{Baza}/terminy"), (HttpMethod.Get, $"{Baza}/terminy/{id}"), (HttpMethod.Put, $"{Baza}/terminy/{id}"), (HttpMethod.Delete, $"{Baza}/terminy/{id}"),
            (HttpMethod.Post, $"{Baza}/terminy/{id}/ukoncz"), (HttpMethod.Put, $"{Baza}/wykonane"), (HttpMethod.Get, $"{Baza}/eksport.ics?dataOd=2026-03-01&dataDo=2026-03-31"),
        };

        foreach (var (m, p) in wszystkie)
        {
            object? body = p.EndsWith("zrodla", StringComparison.Ordinal) && m == HttpMethod.Put ? new { kod = "vat", wlaczone = true } : p.EndsWith("wykonane", StringComparison.Ordinal) ? new { id = "vat:jpk:2026-01", wykonany = true } : m == HttpMethod.Put || (m == HttpMethod.Post && p.EndsWith("terminy", StringComparison.Ordinal)) ? Dane() : null;
            (await f.Api.StatusOfAsync(m, p, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
            (await f.Api.StatusOfAsync(m, p, f.NoPerms, body)).ShouldBe(HttpStatusCode.Forbidden, $"{m} {p} (bez uprawnień)");
        }

        // Viewer czyta, ale nie zarządza.
        (await f.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}?dataOd=2026-03-01&dataDo=2026-03-31", f.Viewer)).ShouldBe(HttpStatusCode.OK);
        (await f.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}/terminy/{id}", f.Viewer)).ShouldBe(HttpStatusCode.OK);
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/terminy", f.Viewer, Dane())).ShouldBe(HttpStatusCode.Forbidden);
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Baza}/terminy/{id}", f.Viewer, Dane())).ShouldBe(HttpStatusCode.Forbidden);
        (await f.Api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/terminy/{id}", f.Viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/terminy/{id}/ukoncz", f.Viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Baza}/zrodla", f.Viewer, new { kod = "vat", wlaczone = true })).ShouldBe(HttpStatusCode.Forbidden);

        // Księgowy zarządza.
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/terminy", f.Accountant, Dane())).ShouldBe(HttpStatusCode.Created);

        // Obcy tenant: 404, nie 403; lista pusta.
        (await f.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}/terminy/{id}", f.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Baza}/terminy/{id}", f.Other, Dane())).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/terminy/{id}", f.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/terminy/{id}/ukoncz", f.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.GetJsonAsync($"{Baza}/terminy", f.Other)).GetArrayLength().ShouldBe(0);
        (await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-03-01&dataDo=2026-03-31", f.Other)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Walidacja_terminow_zakresu_i_zrodel()
    {
        var f = await SetupAsync();
        var obcy = (await f.Api.GetJsonAsync("/api/v1/account", f.Other)).GetProperty("id").GetGuid();

        foreach (var dane in new[]
                 {
                     Dane(tytul: ""), Dane(tytul: new string('x', 121)), Dane(czestotliwosc: "Co-chwile"), Dane(przesuniecie: "Wczoraj"), Dane(czestotliwosc: "Miesiecznie", interwal: 0),
                     Dane(przypomnienia: [-1]), Dane(przypomnienia: [366]), Dane(przypomnienia: [1, 2, 3, 4, 5, 6]), Dane(czestotliwosc: "Dziennie", doDaty: "2020-01-01"),
                     Dane(czestotliwosc: "Dziennie", liczba: 0), Dane(data: "1999-01-01"), Dane(adresat: obcy), Dane(adresat: Guid.CreateVersion7()),
                 })
        {
            (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/terminy", f.Owner, dane)).ShouldBe(HttpStatusCode.BadRequest, JsonSerializer.Serialize(dane));
        }

        (await f.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}?dataOd=2026-03-10&dataDo=2026-03-01", f.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await f.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}?dataOd=2026-01-01&dataDo=2027-12-31", f.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Baza}/zrodla", f.Owner, new { kod = "nie-ma-takiego", wlaczone = true })).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Baza}/zrodla", f.Owner, new { kod = "", wlaczone = true })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Termin_cykliczny_z_przesunieciem_na_dzien_roboczy_cykl_zycia()
    {
        var f = await SetupAsync();

        // 10 marca 2026 (wtorek), co miesiąc; 10 maja to niedziela → poniedziałek 11 maja.
        var id = await CreateAsync(f, Dane(czestotliwosc: "Miesiecznie", przesuniecie: "Nastepny"));
        var widok = await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-03-01&dataDo=2026-06-30", f.Owner);
        widok.EnumerateArray().Select(w => w.GetProperty("data").GetString()).ShouldBe(["2026-03-10", "2026-04-10", "2026-05-11", "2026-06-10"]);
        widok[0].GetProperty("status").GetString().ShouldBe("Wlasny");
        widok[0].GetProperty("terminId").GetGuid().ShouldBe(id);

        // Zmiana tytułu i końca powtarzania.
        using var put = await f.Api.SendAsync(HttpMethod.Put, $"{Baza}/terminy/{id}", Dane(tytul: "Zmieniony", czestotliwosc: "Miesiecznie", przesuniecie: "Nastepny", liczba: 2), f.Owner);
        (await BodyAsync(put, HttpStatusCode.OK)).GetProperty("tytul").GetString().ShouldBe("Zmieniony");
        (await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-03-01&dataDo=2026-06-30", f.Owner)).GetArrayLength().ShouldBe(2);

        // Cykliczny nie jest „wykonany”.
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Baza}/terminy/{id}/ukoncz", f.Owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Jednorazowy: ukończenie usuwa z widoku.
        var jednorazowy = await CreateAsync(f, Dane(tytul: "Jednorazowy", data: "2026-08-03"));
        (await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-08-01&dataDo=2026-08-31", f.Owner)).GetArrayLength().ShouldBe(1);
        using var ukoncz = await f.Api.PostAsync($"{Baza}/terminy/{jednorazowy}/ukoncz", null, f.Owner);
        (await BodyAsync(ukoncz, HttpStatusCode.OK)).GetProperty("ukonczony").GetBoolean().ShouldBeTrue();
        (await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-08-01&dataDo=2026-08-31", f.Owner)).GetArrayLength().ShouldBe(0);

        (await f.Api.StatusOfAsync(HttpMethod.Delete, $"{Baza}/terminy/{id}", f.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await f.Api.StatusOfAsync(HttpMethod.Get, $"{Baza}/terminy/{id}", f.Owner)).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.GetJsonAsync($"{Baza}/terminy", f.Owner)).GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Zrodla_terminow_firmy_wlaczone_a_przyklad_niezweryfikowany_wylaczony_domyslnie()
    {
        var f = await SetupAsync();
        var zrodla = (await f.Api.GetJsonAsync($"{Baza}/zrodla", f.Viewer)).EnumerateArray().ToDictionary(z => z.GetProperty("kod").GetString()!);

        foreach (var kod in K("vat", "zus", "pit"))
        {
            zrodla[kod].GetProperty("wlaczone").GetBoolean().ShouldBeTrue();
            zrodla[kod].GetProperty("status").GetString().ShouldBe("Zweryfikowane");
        }

        zrodla["przyklad-niezweryfikowany"].GetProperty("wlaczone").GetBoolean().ShouldBeFalse();
        zrodla["przyklad-niezweryfikowany"].GetProperty("status").GetString().ShouldBe("Niezweryfikowane");
        (await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-02-01&dataDo=2026-04-30", f.Owner)).GetArrayLength().ShouldBe(0);

        using var wl = await f.Api.SendAsync(HttpMethod.Put, $"{Baza}/zrodla", new { kod = "przyklad-niezweryfikowany", wlaczone = true }, f.Owner);
        (await BodyAsync(wl, HttpStatusCode.OK)).GetProperty("wlaczone").GetBoolean().ShouldBeTrue();
        var widok = await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-02-01&dataDo=2026-04-30", f.Owner);
        widok.EnumerateArray().Select(w => w.GetProperty("data").GetString()).ShouldBe(["2026-02-20", "2026-03-20", "2026-04-20"]);
        widok[0].GetProperty("status").GetString().ShouldBe("Niezweryfikowane");
        widok[0].GetProperty("tytul").GetString()!.ShouldContain("PRZYKŁAD");

        // Ustawienie jest per firma: obca firma nadal widzi pusty kalendarz.
        (await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-02-01&dataDo=2026-04-30", f.Other)).GetArrayLength().ShouldBe(0);

        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Baza}/zrodla", f.Owner, new { kod = "przyklad-niezweryfikowany", wlaczone = false })).ShouldBe(HttpStatusCode.OK);
        (await f.Api.GetJsonAsync($"{Baza}?dataOd=2026-02-01&dataDo=2026-04-30", f.Owner)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Przypomnienia_sa_idempotentne_adresowane_i_widoczne_tylko_dla_adresata()
    {
        var f = await SetupAsync();

        // Dziś (czas testowy) to 2026-01-01; termin za 3 dni z progami 7 i 1 → próg 7 („najbliższy aktualny”).
        await CreateAsync(f, Dane(tytul: "Dla wszystkich", data: "2026-01-04"));
        await CreateAsync(f, Dane(tytul: "Tylko dla widza", data: "2026-01-02", przypomnienia: [1], adresat: f.ViewerId));
        await RunRemindersAsync();
        await RunRemindersAsync();

        var wlasciciel = await ListAsync(f, f.Owner);
        wlasciciel.Length.ShouldBe(1);
        wlasciciel[0].GetProperty("tytul").GetString().ShouldBe("Termin za 3 dni: Dla wszystkich");
        wlasciciel[0].GetProperty("poziom").GetString().ShouldBe("Ostrzezenie");
        wlasciciel[0].GetProperty("link").GetString().ShouldBe("/kalendarz");
        var widz = await ListAsync(f, f.Viewer);
        widz.Length.ShouldBe(2);
        widz.Select(n => n.GetProperty("tytul").GetString()).ShouldContain("Termin jutro: Tylko dla widza");
        (await f.Api.GetJsonAsync($"{Pow}/liczba-nieprzeczytanych", f.Viewer)).GetInt32().ShouldBe(2);
        (await f.Api.GetJsonAsync($"{Pow}/liczba-nieprzeczytanych", f.Owner)).GetInt32().ShouldBe(1);

        // Cudzych powiadomień (innego użytkownika tej samej firmy ani innej firmy) nie widać ani nie można zmienić.
        var cudze = widz.First(n => n.GetProperty("tytul").GetString()!.Contains("jutro", StringComparison.Ordinal)).GetProperty("id").GetGuid();
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Pow}/{cudze}/przeczytane", f.Owner)).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.StatusOfAsync(HttpMethod.Delete, $"{Pow}/{cudze}", f.Owner)).ShouldBe(HttpStatusCode.NotFound);
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"{Pow}/{cudze}/przeczytane", f.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await ListAsync(f, f.Other)).Length.ShouldBe(0);

        // Oznaczanie, filtr nieprzeczytanych, usuwanie.
        using var read = await f.Api.PostAsync($"{Pow}/{cudze}/przeczytane", null, f.Viewer);
        (await BodyAsync(read, HttpStatusCode.OK)).GetProperty("przeczytane").GetBoolean().ShouldBeTrue();
        (await ListAsync(f, f.Viewer, "?tylkoNieprzeczytane=true")).Length.ShouldBe(1);
        using var all = await f.Api.PostAsync($"{Pow}/przeczytane", null, f.Viewer);
        (await BodyAsync(all, HttpStatusCode.OK)).GetInt32().ShouldBe(1);
        (await f.Api.GetJsonAsync($"{Pow}/liczba-nieprzeczytanych", f.Viewer)).GetInt32().ShouldBe(0);
        (await f.Api.StatusOfAsync(HttpMethod.Delete, $"{Pow}/{cudze}", f.Viewer)).ShouldBe(HttpStatusCode.NoContent);
        (await ListAsync(f, f.Viewer)).Length.ShouldBe(1);
        (await f.Api.StatusOfAsync(HttpMethod.Get, $"{Pow}?limit=0", f.Viewer)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Powiadomienia_authz_i_preferencje()
    {
        var f = await SetupAsync();
        var wszystkie = new (HttpMethod, string)[]
        {
            (HttpMethod.Get, Pow), (HttpMethod.Get, $"{Pow}/liczba-nieprzeczytanych"), (HttpMethod.Get, $"{Pow}/kanaly"), (HttpMethod.Get, $"{Pow}/preferencje"), (HttpMethod.Put, $"{Pow}/preferencje"),
            (HttpMethod.Post, $"{Pow}/przeczytane"), (HttpMethod.Post, $"{Pow}/{Guid.CreateVersion7()}/przeczytane"), (HttpMethod.Delete, $"{Pow}/{Guid.CreateVersion7()}"),
        };
        foreach (var (m, p) in wszystkie)
        {
            object? body = m == HttpMethod.Put ? new { kanaly = K("in-app"), tryb = "Natychmiast" } : null;
            (await f.Api.StatusOfAsync(m, p, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {p}");
            (await f.Api.StatusOfAsync(m, p, f.NoPerms, body)).ShouldBe(HttpStatusCode.Forbidden, $"{m} {p} (bez uprawnień)");
        }

        var kanaly = (await f.Api.GetJsonAsync($"{Pow}/kanaly", f.Viewer)).EnumerateArray().ToDictionary(k => k.GetProperty("kod").GetString()!);
        kanaly["in-app"].GetProperty("obowiazkowy").GetBoolean().ShouldBeTrue();
        kanaly["email"].GetProperty("obowiazkowy").GetBoolean().ShouldBeFalse();

        var domyslne = await f.Api.GetJsonAsync($"{Pow}/preferencje", f.Viewer);
        domyslne.GetProperty("kanaly").EnumerateArray().Select(k => k.GetString()).ShouldBe(["in-app"]);
        domyslne.GetProperty("tryb").GetString().ShouldBe("Natychmiast");

        foreach (var zle in new object[]
                 {
                     new { kanaly = K("sms"), tryb = "Natychmiast" }, new { kanaly = K("email"), tryb = "Kiedys" }, new { kanaly = K("BAD KOD"), tryb = "Natychmiast" },
                     new { kanaly = K("email"), tryb = "Natychmiast", wyciszoneTypy = K("ZLY TYP") },
                 })
        {
            (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Pow}/preferencje", f.Viewer, zle)).ShouldBeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.UnprocessableEntity);
        }

        // Preferencje są osobiste: ustawienie widza nie zmienia ustawień właściciela; skrzynka in-app zawsze włączona.
        using var put = await f.Api.SendAsync(HttpMethod.Put, $"{Pow}/preferencje", new { kanaly = K("email"), tryb = "Zestawienie", wyciszoneTypy = K("kalendarz.termin-zrodla") }, f.Viewer);
        var zapisane = await BodyAsync(put, HttpStatusCode.OK);
        zapisane.GetProperty("kanaly").EnumerateArray().Select(k => k.GetString()).ShouldBe(["email", "in-app"]);
        (await f.Api.GetJsonAsync($"{Pow}/preferencje", f.Owner)).GetProperty("tryb").GetString().ShouldBe("Natychmiast");
    }

    [Fact]
    public async Task Kanal_email_natychmiast_zestawienie_i_wyciszenie_typu()
    {
        var f = await SetupAsync();
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Pow}/preferencje", f.Owner, new { kanaly = K("email"), tryb = "Natychmiast" })).ShouldBe(HttpStatusCode.OK);
        await CreateAsync(f, Dane(tytul: "Mailowy termin", data: "2026-01-03", przypomnienia: [2]));
        await RunRemindersAsync();
        await factory.DrainOutboxAsync();

        var mail = factory.Emails.Last(f.OwnerEmail, "Termin za 2 dni");
        mail.ShouldNotBeNull();
        mail.TextBody.ShouldContain("Mailowy termin");
        mail.TextBody.ShouldContain("/kalendarz");
        factory.Emails.Messages.Count(m => string.Equals(m.To, f.OwnerEmail, StringComparison.OrdinalIgnoreCase) && m.Subject.Contains("Mailowy termin", StringComparison.Ordinal)).ShouldBe(1);

        // Tryb zestawienia: brak natychmiastowego e-maila, jedno zestawienie po jobie, drugi bieg nic nie wysyła.
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Pow}/preferencje", f.Owner, new { kanaly = K("email"), tryb = "Zestawienie" })).ShouldBe(HttpStatusCode.OK);
        await CreateAsync(f, Dane(tytul: "Zbiorczy termin", data: "2026-01-03", przypomnienia: [2]));
        await RunRemindersAsync();
        await factory.DrainOutboxAsync();
        factory.Emails.Last(f.OwnerEmail, "Zbiorczy termin").ShouldBeNull();

        await RunDigestAsync();
        await factory.DrainOutboxAsync();
        var zestawienie = factory.Emails.Last(f.OwnerEmail, "zestawienie powiadomień");
        zestawienie.ShouldNotBeNull();
        zestawienie.TextBody.ShouldContain("Zbiorczy termin");
        var liczba = factory.Emails.Messages.Count(m => string.Equals(m.To, f.OwnerEmail, StringComparison.OrdinalIgnoreCase) && m.Subject.Contains("zestawienie", StringComparison.Ordinal));
        await RunDigestAsync();
        await factory.DrainOutboxAsync();
        factory.Emails.Messages.Count(m => string.Equals(m.To, f.OwnerEmail, StringComparison.OrdinalIgnoreCase) && m.Subject.Contains("zestawienie", StringComparison.Ordinal)).ShouldBe(liczba);

        // Wyciszony typ nie tworzy powiadomień.
        (await f.Api.StatusOfAsync(HttpMethod.Put, $"{Pow}/preferencje", f.Owner, new { kanaly = K("in-app"), tryb = "Natychmiast", wyciszoneTypy = K("kalendarz.termin-wlasny") })).ShouldBe(HttpStatusCode.OK);
        var przed = (await ListAsync(f, f.Owner)).Length;
        await CreateAsync(f, Dane(tytul: "Wyciszony termin", data: "2026-01-03", przypomnienia: [2]));
        await RunRemindersAsync();
        (await ListAsync(f, f.Owner)).Length.ShouldBe(przed);
    }
}
