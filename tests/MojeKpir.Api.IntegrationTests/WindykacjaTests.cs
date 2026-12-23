using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;
using UglyToad.PdfPig;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Noty odsetkowe, wezwania do zapłaty i limit gotówki (11a, ADR-089).</summary>
public sealed class WindykacjaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/windykacja/pisma";
    private const string Rozrachunki = "/api/v1/rozrachunki";
    private static readonly string[] TypyNo = ["NO"];
    private static readonly string[] TypyWz = ["WZ"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Firma, Guid Osoba);

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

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
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        factory.KursyNbp.Dodaj("EUR", TabelaKursow.A, new DateOnly(2026, 5, 29), 4.25m);
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await FirmaAsync(api, owner, "ACME sp. z o.o.");
        async Task<Guid> KontrahentAsync(object dane) => Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", dane, owner), HttpStatusCode.Created));
        var firma = await KontrahentAsync(new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Dłużnik SA", kraj = "PL", dostawca = true, odbiorca = true, email = "dluznik@example.com",
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        });
        var osoba = await KontrahentAsync(new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Jan Kowalski", kraj = "PL", dostawca = false, odbiorca = true });
        foreach (var (kod, typy) in new[] { ("NO", TypyNo), ("WZ", TypyWz) })
        {
            await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod, nazwa = kod, typyDokumentow = typy, wzorzec = kod + "/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        }

        return new Stan(api, tenantId, owner, viewer.AccessToken, other, firma, osoba);
    }

    private static async Task FirmaAsync(AuthApi api, string token, string nazwa) => await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
    {
        nip = "5260250274", nazwaPelna = nazwa, dataRozpoczeciaEwidencji = "2026-01-01",
        adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
    }, token), HttpStatusCode.OK);

    private static async Task<Guid> DlugAsync(Stan s, Guid kontrahent, string kwota = "1230", string termin = "2026-06-26", string rodzaj = "Naleznosc", string numer = "FV/7") =>
        Id(await BodyAsync(await s.Api.PostAsync(Rozrachunki, new { rodzaj, numer, kontrahentId = kontrahent, dataDokumentu = "2026-06-10", termin, kwota }, s.Owner), HttpStatusCode.Created));

    private static async Task<JsonElement> ZaplacAsync(Stan s, Guid rozrachunek, string kwota, string data, string forma = "przelew", string kierunek = "Wplyw") =>
        await BodyAsync(await s.Api.PostAsync("/api/v1/platnosci", new { kierunek, data, kwota, forma, alokacje = new[] { new { rozrachunekId = rozrachunek } } }, s.Owner), HttpStatusCode.Created);

    private static async Task<JsonElement> PodgladAsync(Stan s, Guid dlug, string rodzaj = "nota_odsetkowa", string? rodzajOdsetek = null, bool rekompensata = false) =>
        await BodyAsync(await s.Api.PostAsync($"{Url}/podglad", new { rodzaj, rozrachunki = new[] { dlug }, rodzajOdsetek, rekompensata }, s.Viewer), HttpStatusCode.OK);

    private static async Task<JsonElement> WystawAsync(Stan s, Guid dlug, string rodzaj = "nota_odsetkowa", bool rekompensata = false, HttpStatusCode kod = HttpStatusCode.Created) =>
        await BodyAsync(await s.Api.PostAsync(Url, new { rodzaj, rozrachunki = new[] { dlug }, rekompensata }, s.Owner), kod);

    [Fact]
    public async Task Nota_liczy_odsetki_przedzialami_i_staje_sie_naleznoscia()
    {
        var s = await SetupAsync();
        var dlug = await DlugAsync(s, s.Firma);
        await ZaplacAsync(s, dlug, "230", "2026-08-01");

        var nota = await WystawAsync(s, dlug, rekompensata: true);
        nota.GetProperty("numer").GetString().ShouldBe("NO/1/2026");
        nota.GetProperty("rodzajOdsetek").GetString().ShouldBe("handlowe");
        var pozycja = nota.GetProperty("pozycje").EnumerateArray().Single();
        pozycja.GetProperty("okresy").EnumerateArray().Select(o => (o.GetProperty("dni").GetInt32(), Dec(o, "procent"), Dec(o, "odsetki"))).ShouldBe([(4, 14m, 1.89m), (32, 13.75m, 14.83m), (141, 13.75m, 53.12m)]);

        // 40 EUR × 4,25 z ostatniego dnia roboczego maja (dług wymagalny w czerwcu).
        (Dec(nota, "odsetki"), Dec(nota, "rekompensata"), Dec(nota, "razem")).ShouldBe((69.84m, 170m, 239.84m));

        var naleznosc = (await s.Api.GetJsonAsync($"{Rozrachunki}?dokumentId={Id(nota)}", s.Owner)).GetProperty("items").EnumerateArray().Single();
        (naleznosc.GetProperty("zrodlo").GetString(), naleznosc.GetProperty("numer").GetString(), Dec(naleznosc, "saldo")).ShouldBe(("Nota", "NO/1/2026", 239.84m));

        // Ten sam okres nie jest naliczany drugi raz; po anulowaniu noty znów jest dostępny.
        (await WystawAsync(s, dlug, rekompensata: true, kod: HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("windykacja.bez_kwoty");
        await BodyAsync(await s.Api.PostAsync($"{Url}/{Id(nota)}/anuluj", new { powod = "pomyłka" }, s.Owner), HttpStatusCode.OK);
        (await s.Api.GetJsonAsync($"{Rozrachunki}/{Id(naleznosc)}", s.Owner)).GetProperty("data").GetProperty("status").GetString().ShouldBe("Anulowany");
        (await WystawAsync(s, dlug)).GetProperty("numer").GetString().ShouldBe("NO/2/2026");
        await BodyAsync(await s.Api.PostAsync($"{Url}/{Id(nota)}/anuluj", new { powod = "drugi raz" }, s.Owner), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Zaplaconej_noty_nie_mozna_anulowac()
    {
        var s = await SetupAsync();
        var nota = await WystawAsync(s, await DlugAsync(s, s.Firma));
        var naleznosc = Id((await s.Api.GetJsonAsync($"{Rozrachunki}?dokumentId={Id(nota)}", s.Owner)).GetProperty("items").EnumerateArray().Single());
        await ZaplacAsync(s, naleznosc, "1", "2026-12-20");
        (await BodyAsync(await s.Api.PostAsync($"{Url}/{Id(nota)}/anuluj", new { powod = "x" }, s.Owner), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("rozrachunek.ma_zaplaty");
    }

    [Fact]
    public async Task Osoba_bez_nip_dostaje_odsetki_ustawowe_bez_rekompensaty()
    {
        var s = await SetupAsync();

        // Termin w sobotę 12.12 przesuwa się na poniedziałek 14.12, więc opóźnienie trwa od 15.12.
        var p = await PodgladAsync(s, await DlugAsync(s, s.Osoba, "1000", "2026-12-12"), rekompensata: true);
        p.GetProperty("rodzajOdsetek").GetString().ShouldBe("ustawowe");
        var okres = p.GetProperty("pozycje").EnumerateArray().Single().GetProperty("okresy").EnumerateArray().Single();
        (okres.GetProperty("od").GetString(), okres.GetProperty("dni").GetInt32(), Dec(okres, "procent")).ShouldBe(("2026-12-15", 6, 9.25m));
        (Dec(p, "odsetki"), Dec(p, "rekompensata")).ShouldBe((1.52m, 0m));
    }

    [Fact]
    public async Task Wezwanie_drukuje_sie_i_wychodzi_mailem()
    {
        var s = await SetupAsync();
        var wezwanie = await WystawAsync(s, await DlugAsync(s, s.Firma), "wezwanie");
        Dec(wezwanie, "razem").ShouldBe(1230m + Dec(wezwanie, "odsetki"));
        var id = Id(wezwanie);

        // Zmiana danych firmy po wystawieniu nie zmienia wydruku.
        await FirmaAsync(s.Api, s.Owner, "Nowa Nazwa");

        using var pdf = await s.Api.SendAsync(HttpMethod.Get, $"{Url}/{id}/pdf", null, s.Viewer);
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType!.MediaType.ShouldBe("application/pdf");
        using (var dokument = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)))
        {
            var tekst = string.Concat(dokument.GetPages().SelectMany(p => p.Text).Where(c => !char.IsWhiteSpace(c)));
            foreach (var fragment in new[] { "WezwaniedozapłatyWZ/1/2026", "ACMEsp.zo.o.", "5260250274", "DłużnikSA", "FV/7", "13,75%", "Strona1z1" })
            {
                tekst.ShouldContain(fragment);
            }
        }

        var propozycja = await s.Api.GetJsonAsync($"{Url}/{id}/wysylki/propozycja", s.Owner);
        propozycja.GetProperty("adresy").GetString().ShouldBe("dluznik@example.com");
        propozycja.GetProperty("temat").GetString().ShouldBe("Wezwanie do zapłaty WZ/1/2026");
        await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/wyslij-email", new { adresy = "zly-adres", temat = "t", tresc = "t" }, s.Owner), HttpStatusCode.BadRequest);
        await BodyAsync(
            await s.Api.PostAsync($"{Url}/{id}/wyslij-email", new { adresy = "wezwanie@example.com", temat = propozycja.GetProperty("temat").GetString(), tresc = propozycja.GetProperty("tresc").GetString() }, s.Owner),
            HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        factory.Emails.Last("wezwanie@example.com").ShouldNotBeNull().Attachments.Single().ContentType.ShouldBe("application/pdf");
        (await s.Api.GetJsonAsync($"{Url}/{id}/wysylki", s.Owner)).EnumerateArray().Single().GetProperty("status").GetString().ShouldBe("Wyslana");
        (await s.Api.GetJsonAsync($"{Url}?rodzaj=wezwanie&q=dłużnik", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Bledne_dane_i_brak_uprawnien_sa_odrzucane()
    {
        var s = await SetupAsync();
        var dlug = await DlugAsync(s, s.Firma);
        var osoby = await DlugAsync(s, s.Osoba);
        var zobowiazanie = await DlugAsync(s, s.Firma, rodzaj: "Zobowiazanie");
        var przyszly = await DlugAsync(s, s.Firma, termin: "2026-12-20");
        async Task<HttpStatusCode> KodAsync(object dane, string? token = null) => await s.Api.StatusOfAsync(HttpMethod.Post, Url, token ?? s.Owner, dane);

        (await KodAsync(new { rodzaj = "nieznany", rozrachunki = new[] { dlug } })).ShouldBe(HttpStatusCode.BadRequest);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = Array.Empty<Guid>() })).ShouldBe(HttpStatusCode.BadRequest);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = new[] { dlug, osoby } })).ShouldBe(HttpStatusCode.BadRequest);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = new[] { zobowiazanie } })).ShouldBe(HttpStatusCode.BadRequest);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = new[] { przyszly } })).ShouldBe(HttpStatusCode.BadRequest);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = new[] { dlug }, terminZaplaty = "2026-12-01" })).ShouldBe(HttpStatusCode.BadRequest);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = new[] { dlug }, rodzajOdsetek = "lichwa" })).ShouldBe(HttpStatusCode.BadRequest);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = new[] { dlug } }, s.Viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await KodAsync(new { rodzaj = "wezwanie", rozrachunki = new[] { dlug } }, s.Other)).ShouldNotBe(HttpStatusCode.Created);
        (await s.Api.StatusOfAsync(HttpMethod.Get, Url, "zly-token")).ShouldBe(HttpStatusCode.Unauthorized);

        // Nieudane próby nie zużyły numeru.
        (await WystawAsync(s, dlug, "wezwanie")).GetProperty("numer").GetString().ShouldBe("WZ/1/2026");
    }

    [Fact]
    public async Task Bez_danych_firmy_nie_ma_wierzyciela()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (_, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var dlug = Id(await BodyAsync(
            await api.PostAsync(Rozrachunki, new { rodzaj = "Naleznosc", numer = "BO/1", kontrahentNazwa = "Jan", dataDokumentu = "2026-06-10", termin = "2026-06-26", kwota = "10" }, token), HttpStatusCode.Created));
        (await BodyAsync(await api.PostAsync($"{Url}/podglad", new { rodzaj = "wezwanie", rozrachunki = new[] { dlug } }, token), HttpStatusCode.UnprocessableEntity))
            .GetProperty("code").GetString().ShouldBe("windykacja.brak_danych_firmy");
    }

    [Fact]
    public async Task Baza_nie_pozwala_zmienic_ani_usunac_wystawionego_pisma()
    {
        var s = await SetupAsync();
        await WystawAsync(s, await DlugAsync(s, s.Firma), "wezwanie");
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var sql in new[] { "UPDATE pisma_windykacyjne SET razem = razem + 1", "DELETE FROM pisma_windykacyjne" })
        {
            await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public async Task Gotowka_powyzej_limitu_ostrzega_tylko_przy_przedsiebiorcy()
    {
        var s = await SetupAsync();
        static string[] Ostrzezenia(JsonElement p) => [.. p.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()!)];
        async Task<string[]> GotowkaAsync(Guid kontrahent, string kwota, string rodzaj, string forma = "gotowka") => Ostrzezenia(
            await ZaplacAsync(s, await DlugAsync(s, kontrahent, kwota, rodzaj: rodzaj), "100", "2026-12-18", forma, rodzaj == "Naleznosc" ? "Wplyw" : "Wyplyw"));

        (await GotowkaAsync(s.Firma, "15000.01", "Zobowiazanie")).ShouldHaveSingleItem().ShouldContain("nie zalicza się do kosztów");
        (await GotowkaAsync(s.Firma, "15000.01", "Naleznosc")).ShouldHaveSingleItem().ShouldContain("powinna trafić na rachunek");
        (await GotowkaAsync(s.Firma, "15000", "Zobowiazanie")).ShouldBeEmpty();
        (await GotowkaAsync(s.Firma, "20000", "Zobowiazanie", "przelew")).ShouldBeEmpty();
        (await GotowkaAsync(s.Osoba, "20000", "Naleznosc")).ShouldBeEmpty();
    }
}
