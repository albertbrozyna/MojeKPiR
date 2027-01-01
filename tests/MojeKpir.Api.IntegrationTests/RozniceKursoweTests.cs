using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Różnice kursowe (11a, ADR-088): zapłata dokumentu w walucie → wyliczenie wg kursów → zapis w księdze, a cofnięcie zapłaty go wycofuje albo odwraca.</summary>
public sealed class RozniceKursoweTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/roznice-kursowe";
    private const string Platnosci = "/api/v1/platnosci";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";
    private static readonly string[] TypyFv = ["FV"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Kontrahent);

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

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

    /// <summary>Kursy: dokument z 10.11 → 0,60; zapłata 2.12 → 0,65; zapłata 15.12 → 0,55.</summary>
    private async Task<Stan> SetupAsync(string waluta)
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        factory.KursyNbp.Dodaj(waluta, TabelaKursow.A, new DateOnly(2026, 11, 9), 0.60m);
        factory.KursyNbp.Dodaj(waluta, TabelaKursow.A, new DateOnly(2026, 12, 1), 0.65m);
        factory.KursyNbp.Dodaj(waluta, TabelaKursow.A, new DateOnly(2026, 12, 14), 0.55m);
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = true, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        foreach (var (rodzaj, wartosc) in new[] { ("status-vat", "CzynnyPodatnik"), ("okres-vat", "Miesieczny") })
        {
            await BodyAsync(await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{rodzaj}", new { odDnia = "2026-01-01", wartosc }, owner), HttpStatusCode.OK);
        }

        return new Stan(api, tenantId, owner, viewer.AccessToken, other, kontrahent);
    }

    private async Task<Guid> FakturaAsync(Stan s, string waluta)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", new
        {
            dataWystawienia = "2026-11-10", dataSprzedazy = "2026-11-10", kontrahentId = s.Kontrahent, waluta,
            pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = "1000", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return await RozrachunekAsync(s, id);
    }

    private async Task<Guid> ZakupAsync(Stan s, string waluta)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = "Z/1", dataWystawienia = "2026-11-10", waluta, rodzajZagraniczny = "import-uslug-ue",
            dostawca = new { nazwa = "Lieferant GmbH", nip = "DE123456789", kodKraju = "DE", adresL1 = "Hauptstr. 1", adresL2 = "10115 Berlin" },
            pozycje = new[] { new { opis = "Usługa", kategoria = "uslugi_obce", netto = "1000", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{id}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return await RozrachunekAsync(s, id);
    }

    private static async Task<Guid> RozrachunekAsync(Stan s, Guid dokument) => Id((await ListaAsync(s, $"/api/v1/rozrachunki?dokumentId={dokument}")).Single());

    private static async Task<List<JsonElement>> ListaAsync(Stan s, string url) => [.. (await s.Api.GetJsonAsync(url, s.Owner)).GetProperty("items").EnumerateArray()];

    private async Task<Guid> ZaplacAsync(Stan s, Guid rozrachunek, string kwota, string data, string? kurs = null, string kierunek = "Wplyw")
    {
        var p = Id(await BodyAsync(
            await s.Api.PostAsync(Platnosci, new { kierunek, data, kwota, kurs, forma = "przelew", alokacje = new[] { new { rozrachunekId = rozrachunek } } }, s.Owner), HttpStatusCode.Created));
        await factory.DrainOutboxAsync();
        return p;
    }

    private async Task AnulujAsync(Stan s, Guid platnosc)
    {
        await BodyAsync(await s.Api.PostAsync($"{Platnosci}/{platnosc}/anuluj", new { powod = "zwrot banku" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
    }

    /// <summary>Kwoty zapisów grudnia w podanej kolumnie (sprzedaż i zakup są w listopadzie).</summary>
    private static async Task<IReadOnlyList<decimal>> KsiegaAsync(Stan s, string kolumna) =>
        [.. (await ListaAsync(s, "/api/v1/kpir/wpisy?rok=2026&miesiac=12")).Select(w => w.GetProperty("kwoty")).Where(k => k.TryGetProperty(kolumna, out _)).Select(k => Dec(k, kolumna)).Order()];

    [Fact]
    public async Task Zaplaty_czesciowe_ida_do_ksiegi_a_cofniecie_je_wycofuje_albo_odwraca()
    {
        var s = await SetupAsync("DKK");
        var r = await FakturaAsync(s, "DKK");
        var zysk = await ZaplacAsync(s, r, "615", "2026-12-02");
        var strata = await ZaplacAsync(s, r, "615", "2026-12-15");

        // Połowa z 1000 netto: 500 × (0,65 − 0,60) i 500 × (0,55 − 0,60); VAT nie jest przychodem.
        (await ListaAsync(s, $"{Url}?sort=data")).Select(x => (Tekst(x, "rodzaj"), Dec(x, "kwotaWaluty"), Dec(x, "kursZaplaty"), Tekst(x, "dataTabeli"), Dec(x, "kwota")))
            .ShouldBe([("Dodatnia", 500m, 0.65m, "2026-12-01", 25m), ("Ujemna", 500m, 0.55m, "2026-12-14", 25m)]);
        (await KsiegaAsync(s, "przychod_pozostaly")).ShouldBe([25m]);
        (await KsiegaAsync(s, "pozostale_wydatki")).ShouldBe([25m]);

        // Zapis z bufora znika.
        await AnulujAsync(s, strata);
        (await KsiegaAsync(s, "pozostale_wydatki")).ShouldBeEmpty();
        (await ListaAsync(s, $"{Url}?platnoscId={strata}")).Single().GetProperty("cofnieta").GetBoolean().ShouldBeTrue();

        // Zaksięgowanego nie wolno usunąć — powstaje zapis z kwotą przeciwną.
        await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { okres = "2026-11" }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { okres = "2026-12" }, s.Owner), HttpStatusCode.OK);
        await AnulujAsync(s, zysk);
        (await KsiegaAsync(s, "przychod_pozostaly")).ShouldBe([-25m, 25m]);
        (await ListaAsync(s, $"{Url}?platnoscId={zysk}")).Select(x => Dec(x, "kwota")).Order().ShouldBe([-25m, 25m]);

        var raport = await BodyAsync(
            await s.Api.PostAsync("/api/v1/raporty/rozrachunki.roznice_kursowe/wykonaj", new { parametry = new { od = "2026-12-01", @do = "2026-12-31" } }, s.Owner), HttpStatusCode.OK);
        raport.GetProperty("wiersze").GetArrayLength().ShouldBe(2); // wycofana z bufora nie ma śladu w księdze
        foreach (var sql in new[] { "UPDATE roznice_kursowe SET kwota = kwota + 1", "DELETE FROM roznice_kursowe" })
        {
            await Should.ThrowAsync<Npgsql.PostgresException>(() => WBazieAsync(s, sql));
        }
    }

    [Fact]
    public async Task Zakup_kurs_banku_i_ponowne_przeliczenie()
    {
        var s = await SetupAsync("NOK");
        var r = await ZakupAsync(s, "NOK");
        await ZaplacAsync(s, r, "1000", "2026-12-15", "0.7", "Wyplyw");
        var x = (await ListaAsync(s, Url)).Single();
        (Tekst(x, "rodzaj"), Dec(x, "kwota"), x.GetProperty("kursFaktyczny").GetBoolean(), x.GetProperty("kursDoWyjasnienia").GetBoolean()).ShouldBe(("Ujemna", 100m, true, true));
        (await KsiegaAsync(s, "pozostale_wydatki")).ShouldBe([100m]);

        async Task<int> PrzeliczAsync() =>
            (await BodyAsync(await s.Api.PostAsync($"{Url}/przelicz", new { od = "2026-12-01", @do = "2026-12-31" }, s.Owner), HttpStatusCode.OK)).GetProperty("zmian").GetInt32();
        (await PrzeliczAsync()).ShouldBe(0);
        await WBazieAsync(s, "UPDATE roznice_kursowe SET cofnieta = true");
        (await PrzeliczAsync()).ShouldBe(1);
        (await PrzeliczAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task Kurs_tylko_dla_waluty_obcej_a_zerowa_roznica_nie_trafia_do_ksiegi()
    {
        var s = await SetupAsync("ISK");
        var r = await FakturaAsync(s, "ISK");
        await BodyAsync(await s.Api.PostAsync(Platnosci, new { kierunek = "Wplyw", data = "2026-12-01", kwota = "10", waluta = "PLN", kurs = "1.5", forma = "przelew" }, s.Owner), HttpStatusCode.BadRequest);
        await ZaplacAsync(s, r, "1230", "2026-11-10", "0.6");
        var x = (await ListaAsync(s, Url)).Single();
        Dec(x, "kwota").ShouldBe(0m);
        (await KsiegaAsync(s, "przychod_pozostaly")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Authz_walidacja_i_obca_firma()
    {
        var s = await SetupAsync("CZK");
        await ZaplacAsync(s, await FakturaAsync(s, "CZK"), "1230", "2026-12-02");
        var zakres = new { od = "2026-12-01", @do = "2026-12-31" };
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/przelicz", string.Empty, zakres)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/przelicz", s.Viewer, zakres)).ShouldBe(HttpStatusCode.Forbidden);
        foreach (var url in new[] { Url, $"{Url}/metadane-listy" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Viewer)).ShouldBe(HttpStatusCode.OK, url);
        }

        (await ListaAsync(s, Url)).Count.ShouldBe(1);
        (await ListaAsync(s with { Owner = s.Other }, Url)).ShouldBeEmpty();
        (await BodyAsync(await s.Api.PostAsync($"{Url}/przelicz", zakres, s.Other), HttpStatusCode.OK)).GetProperty("zmian").GetInt32().ShouldBe(0);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}?rodzaj=inna", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/przelicz", s.Owner, new { od = "2026-12-31", @do = "2026-12-01" })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_roznice_bez_ponownego_naliczania()
    {
        var s = await SetupAsync("HUF");
        await ZaplacAsync(s, await FakturaAsync(s, "HUF"), "1230", "2026-12-02");
        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Owner);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());
        var u = await BodyAsync(await s.Api.PostAsync($"{Url}/przelicz", new { od = "2026-12-01", @do = "2026-12-31" }, docelowy), HttpStatusCode.OK);
        u.GetProperty("zmian").GetInt32().ShouldBe(0);
        Dec((await ListaAsync(s with { Owner = docelowy }, Url)).Single(), "kwota").ShouldBe(50m);
    }

    private async Task WBazieAsync(Stan s, params string[] polecenia)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var sql in polecenia)
        {
            await db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken);
        }
    }

    private const string MetodaKasowa = "/api/v1/kpir/metoda-kasowa/2026";

    private static async Task WlaczMetodeKasowaAsync(Stan s) =>
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, MetodaKasowa, new { przychodPoprzedniegoRoku = "1000", kontynuacja = true }, s.Owner), HttpStatusCode.OK);

    /// <summary>11m: przy metodzie kasowej przychód ma kurs sprzed dnia zapłaty (art. 11a ust. 1), a koszt — kurs dokumentu i różnicę kursową.</summary>
    [Fact]
    public async Task Metoda_kasowa_w_walucie()
    {
        var s = await SetupAsync("ISK");
        await WlaczMetodeKasowaAsync(s);
        var faktura = await FakturaAsync(s, "ISK");
        var zakup = await ZakupAsync(s, "ISK");
        (await ListaAsync(s, "/api/v1/kpir/wpisy?rok=2026")).ShouldBeEmpty();

        await ZaplacAsync(s, faktura, "615", "2026-12-02");
        await ZaplacAsync(s, faktura, "615", "2026-12-15", kurs: "0.56");
        (await KsiegaAsync(s, "przychod_sprzedaz")).ShouldBe([275m, 325m]);
        (await KsiegaAsync(s, "przychod_pozostaly")).ShouldBe([5m]);

        await ZaplacAsync(s, zakup, "1000", "2026-12-02", kierunek: "Wyplyw");
        (await KsiegaAsync(s, "pozostale_wydatki")).ShouldBe([50m, 600m]);
    }

    [Fact]
    public async Task Wlaczenie_metody_kasowej_zmienia_kurs_przychodu_i_roznice()
    {
        var s = await SetupAsync("TRY");
        var faktura = await FakturaAsync(s, "TRY");
        await ZaplacAsync(s, faktura, "1230", "2026-12-02");
        (await KsiegaAsync(s, "przychod_pozostaly")).ShouldBe([50m]);

        await WlaczMetodeKasowaAsync(s);
        await BodyAsync(await s.Api.PostAsync($"{MetodaKasowa}/przelicz", null, s.Owner), HttpStatusCode.OK);
        ((await KsiegaAsync(s, "przychod_sprzedaz")).Single(), (await KsiegaAsync(s, "przychod_pozostaly")).Count).ShouldBe((650m, 0));

        (await s.Api.StatusOfAsync(HttpMethod.Delete, MetodaKasowa, s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        await BodyAsync(await s.Api.PostAsync($"{MetodaKasowa}/przelicz", null, s.Owner), HttpStatusCode.OK);
        ((await KsiegaAsync(s, "przychod_sprzedaz")).Count, (await KsiegaAsync(s, "przychod_pozostaly")).Single()).ShouldBe((0, 50m));
    }
}
