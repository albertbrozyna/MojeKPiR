using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 11k (ADR-122): przy metodzie kasowej PIT przychód i koszt trafiają do księgi w dniu zapłaty.</summary>
public sealed partial class RozrachunkiTests
{
    private const string Rejestr = "/api/v1/kpir/autoksiegowanie";
    private const string MetodaKasowa2026 = "/api/v1/kpir/metoda-kasowa/2026";

    private static async Task WlaczMetodeKasowaAsync(Stan s) =>
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, MetodaKasowa2026, new { przychodPoprzedniegoRoku = "1000", kontynuacja = true }, s.Owner), HttpStatusCode.OK);

    private static async Task<List<(string Data, decimal Kwota)>> KsiegaAsync(Stan s, string pole, int rok = 2026) =>
    [
        .. (await s.Api.GetJsonAsync($"/api/v1/kpir/wpisy?rok={rok}&limit=100", s.Owner)).GetProperty("items").EnumerateArray()
            .Where(w => w.GetProperty("kwoty").TryGetProperty(pole, out _)).Select(w => (Tekst(w, "dataZdarzenia")!, Dec(w.GetProperty("kwoty"), pole))).Order(),
    ];

    private static async Task<JsonElement> RekordAsync(Stan s, Guid dokument) =>
        (await s.Api.GetJsonAsync($"{Rejestr}?limit=200", s.Owner)).EnumerateArray().Single(r => r.GetProperty("dokumentId").GetGuid() == dokument);

    [Fact]
    public async Task Metoda_kasowa_ksieguje_przychod_i_koszt_w_dniu_zaplaty()
    {
        var s = await SetupAsync();
        await WlaczMetodeKasowaAsync(s);
        var faktura = Id(await DokumentuAsync(s, await FakturaAsync(s, "2026-11-10")));
        var zakup = Id(await DokumentuAsync(s, await ZakupAsync(s, "Z/1", "2026-11-12", "100.01")));
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBeEmpty();
        (await KsiegaAsync(s, "pozostale_wydatki")).ShouldBeEmpty();

        await ZaplacAsync(s, Zaplata("500", "2026-11-20", "Wplyw", new { rozrachunekId = faktura, kwota = "500" }));
        var reszta = Id(await ZaplacAsync(s, Zaplata("730", "2026-12-05", "Wplyw", new { rozrachunekId = faktura, kwota = "730" })));
        await ZaplacAsync(s, Zaplata("60", "2026-11-25", "Wyplyw", new { rozrachunekId = zakup, kwota = "60" }));
        await ZaplacAsync(s, Zaplata("63.01", "2026-12-15", "Wyplyw", new { rozrachunekId = zakup, kwota = "63.01" }));
        await factory.DrainOutboxAsync();

        // 500/1230 × 1000 zł netto; ostatnia część domyka sumę co do grosza.
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-20", 406.50m), ("2026-12-05", 593.50m)]);
        var koszty = await KsiegaAsync(s, "pozostale_wydatki");
        koszty.Select(k => k.Data).ShouldBe(["2026-11-25", "2026-12-15"]);
        koszty.Sum(k => k.Kwota).ShouldBe(100.01m);

        // Cofnięta zapłata usuwa szkic zapisu.
        await BodyAsync(await s.Api.PostAsync($"{Platnosci}/{reszta}/anuluj", new { powod = "pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-20", 406.50m)]);
    }

    [Fact]
    public async Task Metoda_kasowa_wlaczona_pozniej_i_wylaczona_dla_faktury()
    {
        var s = await SetupAsync();
        var pierwsza = await FakturaAsync(s, "2026-11-10");
        var druga = await FakturaAsync(s, "2026-11-11", "200");
        var r = Id(await DokumentuAsync(s, pierwsza));
        await ZaplacAsync(s, Zaplata("1230", "2026-12-01", "Wplyw", new { rozrachunekId = r, kwota = "1230" }));
        await factory.DrainOutboxAsync();
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-10", 1000m), ("2026-11-11", 200m)]);

        const string przelicz = $"{MetodaKasowa2026}/przelicz";
        (await s.Api.StatusOfAsync(HttpMethod.Post, przelicz, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Post, przelicz, s.Viewer)).ShouldBe(HttpStatusCode.Forbidden);
        await WlaczMetodeKasowaAsync(s);
        for (var i = 0; i < 2; i++)
        {
            (await BodyAsync(await s.Api.PostAsync(przelicz, null, s.Owner), HttpStatusCode.OK)).GetProperty("doWystornowania").GetArrayLength().ShouldBe(0);
            (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-12-01", 1000m)]);
        }

        var rekord = await RekordAsync(s, druga);
        Tekst(rekord, "dokument").ShouldStartWith("FV/");
        Tekst(rekord, "powod").ShouldNotBeNullOrEmpty();
        var wybor = $"{Rejestr}/{Id(rekord)}/metoda-kasowa";
        (await s.Api.StatusOfAsync(HttpMethod.Put, wybor, string.Empty, new { stosuj = false })).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Put, wybor, s.Viewer, new { stosuj = false })).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Put, wybor, s.Other, new { stosuj = false })).ShouldBe(HttpStatusCode.NotFound);
        Tekst(await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, wybor, new { stosuj = false }, s.Owner), HttpStatusCode.OK), "status").ShouldBe("WpisUtworzony");
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-11", 200m), ("2026-12-01", 1000m)]);
        (await BodyAsync(await s.Api.PostAsync(przelicz, null, s.Owner), HttpStatusCode.OK)).GetProperty("dokumentow").GetInt32().ShouldBe(2);
        (await KsiegaAsync(s, "przychod_sprzedaz")).Count.ShouldBe(2);

        // Faktura opłacona i wyłączona: przychód wraca na dzień sprzedaży, a zapis z dnia zapłaty znika.
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Rejestr}/{Id(await RekordAsync(s, pierwsza))}/metoda-kasowa", new { stosuj = false }, s.Owner), HttpStatusCode.OK);
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-10", 1000m), ("2026-11-11", 200m)]);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, wybor, new { stosuj = true }, s.Owner), HttpStatusCode.OK);
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-10", 1000m)]);
    }

    [Fact]
    public async Task Metoda_kasowa_zakup_bez_NIP_i_korekta_po_zaplacie()
    {
        var s = await SetupAsync();
        await WlaczMetodeKasowaAsync(s);

        // Zakup od osoby bez NIP nie podlega metodzie kasowej, więc jest kosztem od razu.
        var paragon = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = "U/1", dataWystawienia = "2026-11-12", dostawca = new { nazwa = "Jan Nowak", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Usługa", kategoria = "uslugi_obce", netto = "50", stawkaVat = "zw" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{paragon}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await KsiegaAsync(s, "pozostale_wydatki")).ShouldBe([("2026-11-12", 50m)]);

        // Korekta opłaconej faktury z 1000 na 800 zł netto działa w dniu zwrotu pieniędzy.
        var faktura = await FakturaAsync(s, "2026-11-10");
        var r = Id(await DokumentuAsync(s, faktura));
        await ZaplacAsync(s, Zaplata("1230", "2026-11-20", "Wplyw", new { rozrachunekId = r, kwota = "1230" }));
        await factory.DrainOutboxAsync();
        await KorektaAsync(s, faktura, "2026-11-10", "800", "opust");
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-20", 1000m)]);
        await ZaplacAsync(s, Zaplata("246", "2026-12-18", "Wyplyw", new { rozrachunekId = r, kwota = "246" }));
        await factory.DrainOutboxAsync();
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-20", 1000m), ("2026-12-18", -200m)]);
    }

    private static async Task<Guid> ZaksiegujPrzychodAsync(Stan s)
    {
        var id = Id((await s.Api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026&limit=100", s.Owner)).GetProperty("items").EnumerateArray().Single(w => Tekst(w, "status") == "Roboczy"));
        await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { ids = new[] { id } }, s.Owner), HttpStatusCode.OK);
        return id;
    }

    [Fact]
    public async Task Metoda_kasowa_a_zapisy_bedace_juz_w_ksiedze()
    {
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-11-10");
        var r = Id(await DokumentuAsync(s, faktura));
        var wpis = await ZaksiegujPrzychodAsync(s);
        await WlaczMetodeKasowaAsync(s);

        const string przelicz = $"{MetodaKasowa2026}/przelicz";
        (await BodyAsync(await s.Api.PostAsync(przelicz, null, s.Owner), HttpStatusCode.OK)).GetProperty("doWystornowania").GetArrayLength().ShouldBe(1);
        await BodyAsync(await s.Api.PostAsync($"/api/v1/kpir/wpisy/{wpis}/storno", new { data = "2026-11-10", uzasadnienie = "metoda kasowa" }, s.Owner), HttpStatusCode.Created);
        (await BodyAsync(await s.Api.PostAsync(przelicz, null, s.Owner), HttpStatusCode.OK)).GetProperty("doWystornowania").GetArrayLength().ShouldBe(0);
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-10", -1000m), ("2026-11-10", 1000m)]);

        // Zapłata zaksięgowana i cofnięta: w księdze zostaje zapis z kwotą przeciwną, a ponowna zapłata dolicza przychód.
        var platnosc = Id(await ZaplacAsync(s, Zaplata("1230", "2026-12-01", "Wplyw", new { rozrachunekId = r, kwota = "1230" })));
        await factory.DrainOutboxAsync();
        await ZaksiegujPrzychodAsync(s);
        await BodyAsync(await s.Api.PostAsync($"{Platnosci}/{platnosc}/anuluj", new { powod = "pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldContain(("2026-12-01", -1000m));
        await ZaplacAsync(s, Zaplata("1230", "2026-12-10", "Wplyw", new { rozrachunekId = r, kwota = "1230" }));
        await factory.DrainOutboxAsync();
        (await KsiegaAsync(s, "przychod_sprzedaz")).Skip(2).ShouldBe([("2026-12-01", -1000m), ("2026-12-01", 1000m), ("2026-12-10", 1000m)]);

        // Wyłączenie faktury z metody wraca do zapisu w dniu sprzedaży mimo wcześniejszego storna.
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Rejestr}/{Id(await RekordAsync(s, faktura))}/metoda-kasowa", new { stosuj = false }, s.Owner), HttpStatusCode.OK);
        (await KsiegaAsync(s, "przychod_sprzedaz")).Sum(w => w.Kwota).ShouldBe(1000m);
    }

    /// <summary>Art. 14c ust. 2 pkt 1: niezapłacona część faktury z 10.11.2026 staje się przychodem 10.11.2028.</summary>
    [Fact]
    public async Task Metoda_kasowa_po_dwoch_latach_niezaplacona_czesc_jest_przychodem()
    {
        var s = await SetupAsync();
        var ksiegowa = await s.Api.AddMemberAsync(factory, s.Owner, s.Tenant, "Accountant");
        await WlaczMetodeKasowaAsync(s);
        var faktura = await FakturaAsync(s, "2026-11-10");
        var r = Id(await DokumentuAsync(s, faktura));
        await ZaplacAsync(s, Zaplata("246", "2026-11-20", "Wplyw", new { rozrachunekId = r, kwota = "246" }));
        await factory.DrainOutboxAsync();
        await KorektaAsync(s, await FakturaAsync(s, "2026-11-09", "400"), "2026-11-09", "0", "opust");

        await DniaAsync(new DateOnly(2028, 11, 10), SprawdzTerminAsync);
        (await KsiegaAsync(s, "przychod_sprzedaz", 2028)).ShouldBeEmpty();
        for (var i = 0; i < 2; i++)
        {
            await DniaAsync(new DateOnly(2028, 11, 11), SprawdzTerminAsync);
            (await KsiegaAsync(s, "przychod_sprzedaz", 2028)).ShouldBe([("2028-11-10", 800m)]);
        }

        // Wpłata sprzed terminu dopisana po czasie zmniejsza część, która stała się przychodem bez zapłaty.
        await ZaplacAsync(s, Zaplata("615", "2026-12-10", "Wplyw", new { rozrachunekId = r, kwota = "615" }));
        await DniaAsync(new DateOnly(2028, 11, 12), () => factory.DrainOutboxAsync());
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([("2026-11-20", 200m), ("2026-12-10", 500m)]);
        (await KsiegaAsync(s, "przychod_sprzedaz", 2028)).ShouldBe([("2028-11-10", 300m)]);

        // Zapłata po terminie nie dodaje przychodu drugi raz.
        await DniaAsync(new DateOnly(2028, 11, 20), async () =>
        {
            var token = await s.Api.SwitchAsync((await s.Api.LoginAsync(ksiegowa.Email)).AccessToken, s.Tenant);
            await ZaplacAsync(s with { Owner = token }, Zaplata("369", "2028-11-15", "Wplyw", new { rozrachunekId = r, kwota = "369" }));
            await factory.DrainOutboxAsync();
            (await KsiegaAsync(s with { Owner = token }, "przychod_sprzedaz", 2028)).ShouldBe([("2028-11-10", 300m)]);

            // Faktura skorygowana do zera nie staje się przychodem także po przeliczeniu roku.
            await BodyAsync(await s.Api.PostAsync($"{MetodaKasowa2026}/przelicz", null, token), HttpStatusCode.OK);
            (await KsiegaAsync(s with { Owner = token }, "przychod_sprzedaz", 2028)).ShouldBe([("2028-11-10", 300m)]);

            // Korekta do 800 zł i zwrot nadpłaty z wpłaty po terminie: razem zostaje 200 + 500 + 100 zł.
            await KorektaAsync(s with { Owner = token }, faktura, "2026-11-10", "800", "opust");
            await ZaplacAsync(s with { Owner = token }, Zaplata("246", "2028-11-18", "Wyplyw", new { rozrachunekId = r, kwota = "246" }));
            await factory.DrainOutboxAsync();
            (await KsiegaAsync(s with { Owner = token }, "przychod_sprzedaz", 2028)).ShouldBe([("2028-11-10", 100m)]);
        });
    }

    private async Task SprawdzTerminAsync()
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetServices<IRecurringJob>().Single(j => j.Name == "metoda-kasowa-termin").ExecuteAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>Wykonuje krok z datą w przyszłości i wraca do daty testu, bo token logowania jest na nią wystawiony.</summary>
    private async Task DniaAsync(DateOnly dzien, Func<Task> krok)
    {
        var teraz = factory.TimeProvider.GetUtcNow();
        factory.TimeProvider.AdjustTime(new DateTimeOffset(dzien, new TimeOnly(10, 0), TimeSpan.Zero));
        try
        {
            await krok();
        }
        finally
        {
            factory.TimeProvider.AdjustTime(teraz);
        }
    }
}
