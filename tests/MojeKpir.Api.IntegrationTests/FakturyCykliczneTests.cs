using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Jobs;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Cykliczne;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Scenariusze przesuwają zegar o tygodnie, więc token i potwierdzenie tożsamości żyją dłużej niż zwykle; samo potwierdzenie sprawdza <see cref="FakturyCykliczneDostepTests"/>.</summary>
public sealed class CykliczneFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Identity:AccessTokenLifetime"] = "300.00:00:00", ["Security:StepUpWindow"] = "300.00:00:00",
        }));
    }
}

public abstract class CykliczneScenariusze(ApiFactory fabryka)
{
    protected const string Url = "/api/v1/faktury-cykliczne";
    protected const string Faktury = "/api/v1/faktury";
    private static readonly string[] TypyFv = ["FV"];
    private static readonly DateTimeOffset Start = new(2026, 3, 2, 10, 0, 0, TimeSpan.Zero);

    protected ApiFactory Fabryka { get; } = fabryka;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected DateOnly Dzis => DateOnly.FromDateTime(Fabryka.TimeProvider.GetUtcNow().UtcDateTime);

    protected static string Iso(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    protected static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode kod = HttpStatusCode.OK)
    {
        using (r)
        {
            var tresc = await r.Content.ReadAsStringAsync(Ct);
            r.StatusCode.ShouldBe(kod, tresc);
            return tresc.Length == 0 ? default : JsonDocument.Parse(tresc).RootElement.Clone();
        }
    }

    protected static async Task<JsonElement> KodAsync(HttpResponseMessage r, HttpStatusCode kod, string blad)
    {
        var b = await BodyAsync(r, kod);
        Tekst(b, "code").ShouldBe(blad);
        return b;
    }

    protected static string? Tekst(JsonElement e, string pole) => e.TryGetProperty(pole, out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;

    protected static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    protected async Task<Firma> FirmaAsync()
    {
        if (Fabryka.TimeProvider.GetUtcNow() < Start)
        {
            Fabryka.TimeProvider.SetUtcNow(Start);
        }

        var api = new AuthApi(Fabryka);
        var (tenant, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        return new Firma(api, tenant, token, await PrzygotujAsync(api, token));
    }

    /// <summary>Dane sprzedawcy, seria numeracji i kontrahent — tyle trzeba, żeby wystawić fakturę.</summary>
    protected static async Task<Guid> PrzygotujAsync(AuthApi api, string token)
    {
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01", email = "firma@example.com",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, token));
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, token), HttpStatusCode.Created);
        return Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", Klient(), token), HttpStatusCode.Created));
    }

    protected static object Klient(string nazwa = "Klient SA", string? email = "klient@example.com") => new
    {
        rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa, kraj = "PL", dostawca = false, odbiorca = true, email,
        adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
    };

    protected object Dane(
        Guid kontrahent, string nazwa = "Abonament", string cena = "100", string czestotliwosc = "Tydzien", DateOnly? od = null, int? liczba = null, string waluta = "PLN", string jezyk = "pl",
        string pozycja = "Abonament {nr}", object? pierwsza = null, string dataSprzedazy = "DzienWystawienia") => new
        {
            nazwa, kontrahentId = kontrahent, czestotliwosc, co = 1, dataPoczatku = Iso(od ?? Dzis), liczbaWystawien = liczba, dniPlatnosci = 14, waluta, jezyk, dataSprzedazy,
            mechanizmPodzielonejPlatnosci = false, uwagi = "Okres {okres}",
            pozycje = new[] { pierwsza ?? new { nazwa = pozycja, jednostka = "usl", ilosc = "1", cenaJednostkowa = cena, stawkaVat = "23" } },
        };

    protected static async Task<Guid> UtworzAsync(Firma f, object dane) => Id(await BodyAsync(await f.Api.PostAsync(Url, dane, f.Token), HttpStatusCode.Created));

    protected static async Task<Guid> AktywnyAsync(Firma f, object dane)
    {
        var id = await UtworzAsync(f, dane);
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/uruchom", null, f.Token));
        return id;
    }

    protected static async Task<JsonElement> StanAsync(Firma f, Guid id) => (await f.Api.GetJsonAsync($"{Url}/{id}", f.Token)).GetProperty("data");

    protected static async Task<HttpResponseMessage> AutomatAsync(Firma f, Guid id, string tryb = "Wystaw", string? token = null) =>
        await f.Api.PostAsync($"{Url}/{id}/automat", new { tryb, odcisk = Tekst(await StanAsync(f, id), "odcisk") }, token ?? f.Token);

    protected static async Task<List<JsonElement>> HistoriaAsync(Firma f, Guid id) => [.. (await f.Api.GetJsonAsync($"{Url}/{id}/historia", f.Token)).GetProperty("items").EnumerateArray()];

    protected static async Task<JsonElement> FakturaAsync(Firma f, JsonElement wpis) => (await f.Api.GetJsonAsync($"{Faktury}/{wpis.GetProperty("fakturaId").GetGuid()}", f.Token)).GetProperty("data");

    protected static async Task<List<JsonElement>> PowiadomieniaAsync(Firma f) =>
        [.. (await f.Api.GetJsonAsync("/api/v1/powiadomienia", f.Token)).EnumerateArray().Where(p => Tekst(p, "typ") == "faktury.cykliczne")];

    protected async Task PrzebiegAsync(int dni = 0)
    {
        Fabryka.TimeProvider.Advance(TimeSpan.FromDays(dni));
        using var zakres = Fabryka.Services.CreateScope();
        await zakres.ServiceProvider.GetRequiredService<CykliczneJobRunner>().RunOnceAsync(Ct);
    }

    protected async Task<string?> SqlAsync(string sql, Guid tenant, bool wlasciciel = true)
    {
        await using var conn = new NpgsqlConnection(wlasciciel ? Fabryka.OwnerConnectionString : Fabryka.AppConnectionString);
        await conn.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand($"SELECT set_config('app.current_tenant', '{tenant}', false); {sql}", conn);
        await using var czytnik = await cmd.ExecuteReaderAsync(Ct);
        await czytnik.NextResultAsync(Ct);
        return await czytnik.ReadAsync(Ct) ? czytnik.GetValue(0).ToString() : null;
    }

    protected sealed record Firma(AuthApi Api, Guid Tenant, string Token, Guid Kontrahent);
}

/// <summary>Etap 24 (ADR-104): przebieg harmonogramów — szkice, automat, zaległości, równoległość, błędy, kopia zapasowa.</summary>
public sealed class FakturyCykliczneTests(CykliczneFactory factory) : CykliczneScenariusze(factory), IClassFixture<CykliczneFactory>
{
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";

    [Fact]
    public async Task Termin_daje_jeden_szkic_z_powiadomieniem_i_nic_nie_trafia_do_ksef()
    {
        var f = await FirmaAsync();
        var roboczy = await UtworzAsync(f, Dane(f.Kontrahent, "Roboczy"));
        var id = await AktywnyAsync(f, Dane(f.Kontrahent, dataSprzedazy: "KoniecOkresu"));
        await PrzebiegAsync();
        await PrzebiegAsync();

        (await HistoriaAsync(f, roboczy)).ShouldBeEmpty();
        var wpis = (await HistoriaAsync(f, id)).ShouldHaveSingleItem();
        (Tekst(wpis, "wynik"), Tekst(wpis, "fakturaStatus"), Tekst(wpis, "brutto"), wpis.GetProperty("automat").GetBoolean()).ShouldBe(("Szkic", "Szkic", "123.00", true));
        var faktura = await FakturaAsync(f, wpis);
        (Tekst(faktura, "dataWystawienia"), Tekst(faktura, "dataSprzedazy"), Tekst(faktura, "terminPlatnosci"), Tekst(faktura, "numer")).ShouldBe((Iso(Dzis), Tekst(wpis, "okresDo"), Iso(Dzis.AddDays(14)), null));
        Tekst(faktura.GetProperty("pozycje")[0], "nazwa").ShouldBe("Abonament 1");
        Tekst(faktura, "uwagi")!.ShouldNotContain("{");

        var stan = await StanAsync(f, id);
        (stan.GetProperty("wystawiono").GetInt32(), Tekst(stan, "nastepnaData")).ShouldBe((1, Iso(Dzis.AddDays(7))));
        var powiadomienie = (await PowiadomieniaAsync(f)).ShouldHaveSingleItem();
        Tekst(powiadomienie, "link").ShouldBe($"/faktury/{Id(faktura)}");
        Tekst(powiadomienie, "tresc")!.ShouldContain("Klient SA");
        (await SqlAsync("SELECT actor_type || ':' || coalesce(actor_id::text, '-') FROM audit_entries WHERE action = 'cykliczne.szkic' LIMIT 1", f.Tenant)).ShouldBe("System:-");
        (await SqlAsync("SELECT (SELECT count(*) FROM ksef_wysylki) + (SELECT count(*) FROM ksef_offline)", f.Tenant)).ShouldBe("0");
    }

    [Fact]
    public async Task Automat_wystawia_i_wysyla_a_zmiana_danych_istotnych_cofa_zgode_do_szkicow()
    {
        var f = await FirmaAsync();
        var id = await AktywnyAsync(f, Dane(f.Kontrahent));
        await KodAsync(await f.Api.PostAsync($"{Url}/{id}/automat", new { tryb = "Wystaw", odcisk = new string('a', 64) }, f.Token), HttpStatusCode.Conflict, "cykliczne.odcisk_nieaktualny");
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/automat", new { tryb = "Szkic", odcisk = "x" }, f.Token), HttpStatusCode.BadRequest);
        var stan = await BodyAsync(await AutomatAsync(f, id, "WystawIWyslij"));
        (Tekst(stan, "tryb"), stan.GetProperty("wymagaPotwierdzenia").GetBoolean()).ShouldBe(("WystawIWyslij", false));

        Fabryka.Emails.Clear();
        await PrzebiegAsync();
        var wpis = (await HistoriaAsync(f, id)).ShouldHaveSingleItem();
        (Tekst(wpis, "wynik"), Tekst(wpis, "fakturaNumer"), Tekst(wpis, "uwaga")).ShouldBe(("Wystawiona", $"FV/1/{Dzis.Year}", null));
        await Fabryka.DrainOutboxAsync();
        Fabryka.Emails.Messages.Count(m => m.To == "klient@example.com").ShouldBe(1);
        (await SqlAsync("SELECT (SELECT count(*) FROM ksef_wysylki) + (SELECT count(*) FROM ksef_offline)", f.Tenant)).ShouldBe("0");

        // Nazwa harmonogramu nie jest na fakturze, więc zgoda zostaje; cena już tak.
        (await BodyAsync(await f.Api.SendAsync(HttpMethod.Put, $"{Url}/{id}", Dane(f.Kontrahent, "Inna nazwa", od: Dzis), f.Token))).GetProperty("wymagaPotwierdzenia").GetBoolean().ShouldBeFalse();
        (await BodyAsync(await f.Api.SendAsync(HttpMethod.Put, $"{Url}/{id}", Dane(f.Kontrahent, cena: "200", od: Dzis), f.Token))).GetProperty("wymagaPotwierdzenia").GetBoolean().ShouldBeTrue();
        await PrzebiegAsync(7);
        wpis = (await HistoriaAsync(f, id))[0];
        (Tekst(wpis, "wynik"), Tekst(wpis, "uwaga") is null).ShouldBe(("Szkic", false));

        // Zmiana kontrahenta poza harmonogramem też wymaga ponownej zgody.
        await BodyAsync(await AutomatAsync(f, id));
        await BodyAsync(await f.Api.SendAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{f.Kontrahent}", Klient("Klient po zmianie SA"), f.Token));
        await PrzebiegAsync(7);
        Tekst((await HistoriaAsync(f, id))[0], "wynik").ShouldBe("Szkic");
        (await StanAsync(f, id)).GetProperty("wymagaPotwierdzenia").GetBoolean().ShouldBeTrue();

        await BodyAsync(await AutomatAsync(f, id));
        await PrzebiegAsync(7);
        Tekst((await HistoriaAsync(f, id))[0], "wynik").ShouldBe("Wystawiona");
        Tekst(await BodyAsync(await f.Api.SendAsync(HttpMethod.Delete, $"{Url}/{id}/automat", null, f.Token)), "tryb").ShouldBe("Szkic");
    }

    [Fact]
    public async Task Bez_adresu_kontrahenta_faktura_jest_wystawiona_a_wyslanie_zostaje_czlowiekowi()
    {
        var f = await FirmaAsync();
        var id = await AktywnyAsync(f, Dane(f.Kontrahent));
        await BodyAsync(await f.Api.SendAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{f.Kontrahent}", Klient(email: null), f.Token));
        await BodyAsync(await AutomatAsync(f, id, "WystawIWyslij"));
        await PrzebiegAsync();
        var wpis = (await HistoriaAsync(f, id)).ShouldHaveSingleItem();
        (Tekst(wpis, "wynik"), Tekst(wpis, "uwaga")!.Contains("e-mail", StringComparison.Ordinal)).ShouldBe(("Wystawiona", true));
    }

    [Fact]
    public async Task Utrata_uprawnien_przez_osobe_ktora_wyrazila_zgode_wylacza_automat()
    {
        var f = await FirmaAsync();
        var drugi = await f.Api.AddMemberAsync(Fabryka, f.Token, f.Tenant, "Viewer");
        var rola = await f.Api.RoleIdAsync(f.Token, "Owner");
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{drugi.UserId}/role/{rola}", f.Token)).ShouldBe(HttpStatusCode.NoContent);
        var id = await AktywnyAsync(f, Dane(f.Kontrahent));
        await BodyAsync(await AutomatAsync(f, id, token: drugi.AccessToken));
        (await f.Api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{drugi.UserId}/role/{rola}", f.Token)).ShouldBe(HttpStatusCode.NoContent);
        await PrzebiegAsync();
        Tekst((await HistoriaAsync(f, id)).ShouldHaveSingleItem(), "wynik").ShouldBe("Szkic");
        (await StanAsync(f, id)).GetProperty("wymagaPotwierdzenia").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Rownolegle_przebiegi_daja_jedna_fakture_na_termin()
    {
        var f = await FirmaAsync();
        var ids = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            ids.Add(await AktywnyAsync(f, Dane(f.Kontrahent, $"Nr {i}")));
            await BodyAsync(await AutomatAsync(f, ids[i]));
        }

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => PrzebiegAsync(), Ct)));
        await PrzebiegAsync();
        foreach (var id in ids)
        {
            Tekst((await HistoriaAsync(f, id)).ShouldHaveSingleItem(), "wynik").ShouldBe("Wystawiona");
        }

        (await SqlAsync("SELECT count(*) || '/' || count(DISTINCT numer) FROM faktury", f.Tenant)).ShouldBe("4/4");
    }

    [Fact]
    public async Task Baza_odrzuca_drugi_wpis_na_ten_sam_termin_i_zmiane_historii()
    {
        var f = await FirmaAsync();
        var id = await AktywnyAsync(f, Dane(f.Kontrahent));
        await PrzebiegAsync();
        const string Kopia = "INSERT INTO faktury_cykliczne_wystawienia (id, tenant_id, harmonogram_id, termin, data_wystawienia, okres_od, okres_do, wynik, utworzono_o) "
            + "SELECT gen_random_uuid(), tenant_id, harmonogram_id, termin, data_wystawienia, okres_od, okres_do, 'Pominiety', now() FROM faktury_cykliczne_wystawienia";
        (await Should.ThrowAsync<PostgresException>(() => SqlAsync(Kopia, f.Tenant))).SqlState.ShouldBe(PostgresErrorCodes.UniqueViolation);
        foreach (var wlasciciel in new[] { true, false })
        {
            foreach (var sql in new[] { "UPDATE faktury_cykliczne_wystawienia SET uwaga = 'x'", "DELETE FROM faktury_cykliczne_wystawienia", $"DELETE FROM faktury_cykliczne WHERE id = '{id}'" })
            {
                (await Should.ThrowAsync<PostgresException>(() => SqlAsync(sql, f.Tenant, wlasciciel))).SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
            }
        }

        (await SqlAsync("SELECT count(*) FROM faktury_cykliczne", Guid.CreateVersion7(), wlasciciel: false)).ShouldBe("0");
    }

    [Fact]
    public async Task Po_przestoju_zalegle_terminy_sa_szkicami_z_dzisiejsza_data()
    {
        var f = await FirmaAsync();
        var poczatek = Dzis;
        var id = await AktywnyAsync(f, Dane(f.Kontrahent));
        await BodyAsync(await AutomatAsync(f, id));
        await PrzebiegAsync(14);
        var historia = await HistoriaAsync(f, id);
        historia.Select(h => Tekst(h, "wynik")).ShouldBe(["Wystawiona", "ZaleglySzkic", "ZaleglySzkic"]);
        var zalegla = await FakturaAsync(f, historia[2]);
        (Tekst(zalegla, "status"), Tekst(zalegla, "dataWystawienia"), Tekst(zalegla, "dataSprzedazy")).ShouldBe(("Szkic", Iso(Dzis), Iso(poczatek)));
    }

    [Fact]
    public async Task Pominiecie_wstrzymanie_i_wznowienie()
    {
        var f = await FirmaAsync();
        var start = Dzis;
        var id = await AktywnyAsync(f, Dane(f.Kontrahent, od: start.AddDays(7), liczba: 5));
        var pomin = $"{Url}/{id}/terminy/{Iso(start.AddDays(7))}/pomin";
        await BodyAsync(await f.Api.PostAsync(pomin, null, f.Token));
        await BodyAsync(await f.Api.SendAsync(HttpMethod.Delete, pomin, null, f.Token));
        await BodyAsync(await f.Api.PostAsync(pomin, null, f.Token));
        await KodAsync(await f.Api.PostAsync($"{Url}/{id}/terminy/{Iso(start.AddDays(8))}/pomin", null, f.Token), HttpStatusCode.BadRequest, "cykliczne.nieznany_termin");
        (await f.Api.GetJsonAsync($"{Url}/{id}/terminy?liczba=6", f.Token)).EnumerateArray().Select(t => t.GetProperty("pominiety").GetBoolean()).ShouldBe([true, false, false, false, false, false]);

        await PrzebiegAsync(7);
        Tekst((await HistoriaAsync(f, id)).ShouldHaveSingleItem(), "wynik").ShouldBe("Pominiety");
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/wstrzymaj", null, f.Token));
        await KodAsync(await f.Api.PostAsync($"{Url}/{id}/przygotuj", null, f.Token), HttpStatusCode.UnprocessableEntity, "cykliczne.nie_aktywny");
        await PrzebiegAsync(8);
        (await HistoriaAsync(f, id)).Count.ShouldBe(1);

        // Wznowienie bez zaległości zapisuje je jako pominięte; z zaległościami — powstają szkice.
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/wznow", new { zalegle = false }, f.Token));
        await PrzebiegAsync();
        (await HistoriaAsync(f, id)).Select(h => Tekst(h, "wynik")).ShouldBe(["Pominiety", "Pominiety"]);
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/wstrzymaj", null, f.Token));
        Fabryka.TimeProvider.Advance(TimeSpan.FromDays(7));
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/wznow", new { zalegle = true }, f.Token));
        await PrzebiegAsync();
        (await HistoriaAsync(f, id)).Select(h => Tekst(h, "wynik")).ShouldBe(["ZaleglySzkic", "Pominiety", "Pominiety"]);

        // Szkic przed terminem robi człowiek — i jest to odróżnione w historii.
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/przygotuj", null, f.Token));
        var reczny = (await HistoriaAsync(f, id))[0];
        (Tekst(reczny, "wynik"), reczny.GetProperty("automat").GetBoolean()).ShouldBe(("Szkic", false));
        (await StanAsync(f, id)).GetProperty("wystawiono").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Blad_jednego_harmonogramu_wstrzymuje_tylko_jego()
    {
        var f = await FirmaAsync();
        var inna = await FirmaAsync();
        var klient = Id(await BodyAsync(await f.Api.PostAsync("/api/v1/kontrahenci", new { rodzaj = "osobaFizycznaNieprowadzacaDzialalnosci", rodzajIdentyfikatora = "brak", nazwa = "Jan Kowalski", kraj = "PL", dostawca = false, odbiorca = true, adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" } }, f.Token), HttpStatusCode.Created));
        var zly = await AktywnyAsync(f, Dane(klient, "Zły"));
        var dobry = await AktywnyAsync(f, Dane(f.Kontrahent, "Dobry"));
        var obcy = await AktywnyAsync(inna, Dane(inna.Kontrahent));
        (await f.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kontrahenci/{klient}/archiwizuj", f.Token)).ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        await PrzebiegAsync();

        var stan = await StanAsync(f, zly);
        (Tekst(stan, "status"), Tekst(stan.GetProperty("powod"), "kod")).ShouldBe(("Wstrzymany", "cykliczne.kontrahent_zarchiwizowany"));
        (await HistoriaAsync(f, zly)).ShouldBeEmpty();
        (await HistoriaAsync(f, dobry)).Count.ShouldBe(1);
        (await HistoriaAsync(inna, obcy)).Count.ShouldBe(1);
        (await PowiadomieniaAsync(f)).ShouldContain(p => Tekst(p, "link") == $"/faktury-cykliczne/{zly}" && Tekst(p, "poziom") == "Ostrzezenie");
        (await SqlAsync("SELECT count(*) FROM faktury", f.Tenant)).ShouldBe("1");
        await BodyAsync(await f.Api.PostAsync($"{Url}/{zly}/wznow", new { zalegle = true }, f.Token), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Brak_kursu_nie_wystawia_faktury_i_ponawia()
    {
        var f = await FirmaAsync();
        for (var i = 1; i <= 5; i++)
        {
            Fabryka.KursyNbp.Dodaj("EUR", TabelaKursow.A, Dzis.AddDays(-i), 4.25m);
        }

        Fabryka.KursyNbp.Niedostepne = true;
        var id = await AktywnyAsync(f, Dane(f.Kontrahent, waluta: "EUR"));
        await BodyAsync(await AutomatAsync(f, id));
        await PrzebiegAsync();
        await PrzebiegAsync();
        var stan = await StanAsync(f, id);
        (Tekst(stan, "status"), Tekst(stan.GetProperty("powod"), "kod")).ShouldBe(("Aktywny", "cykliczne.brak_kursu"));
        (await PowiadomieniaAsync(f)).ShouldHaveSingleItem();
        (await SqlAsync("SELECT count(*) FROM audit_entries WHERE action = 'cykliczne.blad'", f.Tenant)).ShouldBe("1");
        (await HistoriaAsync(f, id)).ShouldBeEmpty();
        (await SqlAsync("SELECT count(*) FROM faktury", f.Tenant)).ShouldBe("0");

        Fabryka.KursyNbp.Niedostepne = false;
        await PrzebiegAsync();
        Tekst((await HistoriaAsync(f, id)).ShouldHaveSingleItem(), "wynik").ShouldBe("Wystawiona");
        (await StanAsync(f, id)).GetProperty("powod").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Zadanie_w_tle_nie_dziala_w_nocy_i_uzywa_czasu_polskiego()
    {
        var f = await FirmaAsync();
        var jutro = Dzis.AddDays(1);
        var id = await AktywnyAsync(f, Dane(f.Kontrahent, od: jutro));
        async Task ZadanieAsync(int godzinaUtc)
        {
            Fabryka.TimeProvider.SetUtcNow(new DateTimeOffset(jutro, new TimeOnly(godzinaUtc, 0), TimeSpan.Zero));
            await Fabryka.Services.GetServices<IRecurringJob>().Single(j => j.Name == "faktury-cykliczne").ExecuteAsync(Ct);
        }

        await ZadanieAsync(2);
        (await HistoriaAsync(f, id)).ShouldBeEmpty();
        await ZadanieAsync(6);
        (await HistoriaAsync(f, id)).Count.ShouldBe(1);
        Fabryka.TimeProvider.Advance(TimeSpan.FromHours(4));
    }

    [Fact]
    public async Task Cena_z_katalogu_jest_aktualna_a_stala_zmienia_sie_od_dnia()
    {
        var f = await FirmaAsync();
        static object Towar(string cena, string waluta = "PLN") => new { kod = "ABO", nazwa = "Abonament", rodzaj = "usluga", jednostka = "usl", cenaNetto = cena, waluta, stawkaVat = "23" };
        var towar = Id(await BodyAsync(await f.Api.PostAsync("/api/v1/katalog", Towar("50"), f.Token), HttpStatusCode.Created));
        var zKatalogu = await AktywnyAsync(f, Dane(f.Kontrahent, pierwsza: new { nazwa = "Abonament", jednostka = "usl", ilosc = "1", stawkaVat = "23", pozycjaKataloguId = towar, zrodloCeny = "Katalog" }));
        var stala = await AktywnyAsync(f, Dane(f.Kontrahent, pierwsza: new
        {
            nazwa = "Stała", jednostka = "usl", ilosc = "1", cenaJednostkowa = "100", stawkaVat = "23", zmianyCeny = new[] { new { od = Iso(Dzis.AddDays(7)), cena = "110" } },
        }));
        (await f.Api.GetJsonAsync($"{Url}/{stala}/terminy?liczba=3", f.Token)).EnumerateArray().Select(t => Tekst(t, "netto")).ShouldBe(["100", "110", "110"]);
        await BodyAsync(await f.Api.SendAsync(HttpMethod.Put, $"/api/v1/katalog/{towar}", Towar("60"), f.Token));
        await PrzebiegAsync();
        Tekst((await HistoriaAsync(f, zKatalogu)).ShouldHaveSingleItem(), "brutto").ShouldBe("73.80");

        (await f.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/katalog/{towar}/archiwizuj", f.Token)).ShouldBeOneOf(HttpStatusCode.OK, HttpStatusCode.NoContent);
        await PrzebiegAsync(7);
        var stan = await StanAsync(f, zKatalogu);
        (Tekst(stan, "status"), Tekst(stan.GetProperty("powod"), "kod")).ShouldBe(("Wstrzymany", "cykliczne.cena_z_katalogu"));
    }

    [Fact]
    public async Task Podglad_podstawia_zmienne_w_jezyku_faktury_i_przesuwa_dni_wolne()
    {
        var f = await FirmaAsync();
        var dane = new
        {
            nazwa = "X", kontrahentId = f.Kontrahent, czestotliwosc = "Miesiac", dataPoczatku = "2027-01-31", dzienMiesiaca = 31, przesuniecie = "Poprzedni", jezyk = "en", mechanizmPodzielonejPlatnosci = false,
            pozycje = new[] { new { nazwa = "Support {miesiac} {rok}", ilosc = "2", cenaJednostkowa = "10.50", stawkaVat = "23" } },
        };
        var terminy = (await BodyAsync(await f.Api.PostAsync($"{Url}/podglad?liczba=2", dane, f.Token))).EnumerateArray().ToList();
        terminy.Select(t => (Tekst(t, "termin"), Tekst(t, "dataWystawienia"), Tekst(t, "brutto"))).ShouldBe([("2027-01-31", "2027-01-29", "25.83"), ("2027-02-28", "2027-02-26", "25.83")]);
        Tekst(terminy[1].GetProperty("pozycje")[0], "nazwa").ShouldBe("Support February 2027");
        (await f.Api.GetJsonAsync(Url, f.Token)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await f.Api.GetJsonAsync($"{Url}/zmienne?jezyk=en", f.Token)).EnumerateArray().Select(z => Tekst(z, "kod")).ShouldContain("miesiac");
    }

    [Fact]
    public async Task Walidacja_danych()
    {
        var f = await FirmaAsync();
        async Task<List<string>> BledyAsync(object dane) => [.. (await BodyAsync(await f.Api.PostAsync(Url, dane, f.Token), HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().Select(e => e.Name)];
        (await BledyAsync(Dane(f.Kontrahent, pozycja: "Abonament {cena}"))).ShouldContain("pozycje[0].nazwa");
        (await BledyAsync(Dane(f.Kontrahent, czestotliwosc: "Dzien"))).ShouldContain("czestotliwosc");
        (await BledyAsync(Dane(f.Kontrahent, nazwa: " "))).ShouldContain("nazwa");
        (await BledyAsync(Dane(f.Kontrahent, liczba: 0))).ShouldContain("liczbaWystawien");
        (await BledyAsync(Dane(f.Kontrahent, jezyk: "xx"))).ShouldContain("jezyk");
        (await BledyAsync(Dane(Guid.CreateVersion7()))).ShouldContain("kontrahentId");
        (await BledyAsync(Dane(f.Kontrahent, pierwsza: new { nazwa = "X", ilosc = "1", cenaJednostkowa = "1", stawkaVat = "22" }))).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Harmonogram_z_faktury_i_usuwanie()
    {
        var f = await FirmaAsync();
        var faktura = Id(await BodyAsync(await f.Api.PostAsync(Faktury, new
        {
            dataWystawienia = Iso(Dzis), dataSprzedazy = Iso(Dzis), kontrahentId = f.Kontrahent, terminPlatnosci = Iso(Dzis.AddDays(10)), mechanizmPodzielonejPlatnosci = false,
            pozycje = new[] { new { nazwa = "Hosting", jednostka = "mies", ilosc = "1", cenaJednostkowa = "80", stawkaVat = "23" } },
        }, f.Token), HttpStatusCode.Created));
        (await f.Api.GetJsonAsync($"{Faktury}/{faktura}", f.Token)).GetProperty("_actions").EnumerateArray().Select(a => Tekst(a, "id") ?? a.ToString()).ShouldContain("powtarzaj");
        var dane = await f.Api.GetJsonAsync($"{Url}/z-faktury/{faktura}", f.Token);
        (dane.GetProperty("dniPlatnosci").GetInt32(), Tekst(dane, "czestotliwosc"), Tekst(dane.GetProperty("pozycje")[0], "cenaJednostkowa")).ShouldBe((10, "Miesiac", "80"));
        DateOnly.Parse(Tekst(dane, "dataPoczatku")!, CultureInfo.InvariantCulture).ShouldBeGreaterThan(Dzis);

        var id = await UtworzAsync(f, dane);
        (await StanAsync(f, id)).GetProperty("dane").GetProperty("pozycje").GetArrayLength().ShouldBe(1);
        await BodyAsync(await f.Api.SendAsync(HttpMethod.Delete, $"{Url}/{id}", null, f.Token), HttpStatusCode.NoContent);
        var aktywny = await AktywnyAsync(f, dane);
        await KodAsync(await f.Api.SendAsync(HttpMethod.Delete, $"{Url}/{aktywny}", null, f.Token), HttpStatusCode.UnprocessableEntity, "cykliczne.ma_historie");
        var kalendarz = await f.Api.GetJsonAsync($"/api/v1/kalendarz?dataOd={Iso(Dzis)}&dataDo={Iso(Dzis.AddDays(40))}", f.Token);
        kalendarz.ToString().ShouldContain("faktury-cykliczne");
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_harmonogram_wstrzymany_i_bez_zgody()
    {
        var f = await FirmaAsync();
        var towar = Id(await BodyAsync(await f.Api.PostAsync("/api/v1/katalog", new { kod = "ABO", nazwa = "Abonament", rodzaj = "usluga", jednostka = "usl", cenaNetto = "50", waluta = "PLN", stawkaVat = "23" }, f.Token), HttpStatusCode.Created));
        var id = await AktywnyAsync(f, Dane(f.Kontrahent, pierwsza: new { nazwa = "Abonament", jednostka = "usl", ilosc = "1", stawkaVat = "23", pozycjaKataloguId = towar, zrodloCeny = "Katalog" }));
        await BodyAsync(await AutomatAsync(f, id));
        await PrzebiegAsync();

        var backup = Id(await BodyAsync(await f.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, f.Token), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        using var plik = await f.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, f.Token);
        var (nowaFirma, token) = await f.Api.CreateFirmAsync(f.Token, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(Ct)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(f.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, token), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        var wynik = await f.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", token);
        Tekst(wynik, "status").ShouldBe("Gotowy", wynik.ToString());

        var cel = f with { Tenant = nowaFirma, Token = token };
        var odtworzony = Id((await cel.Api.GetJsonAsync(Url, token)).GetProperty("items").EnumerateArray().Single());
        var stan = await StanAsync(cel, odtworzony);
        (Tekst(stan, "status"), Tekst(stan, "tryb"), stan.GetProperty("wymagaPotwierdzenia").GetBoolean()).ShouldBe(("Wstrzymany", "Wystaw", true));
        stan.GetProperty("dane").GetProperty("pozycje")[0].GetProperty("pozycjaKataloguId").GetGuid().ShouldNotBe(towar);
        Tekst((await HistoriaAsync(cel, odtworzony)).ShouldHaveSingleItem(), "fakturaNumer").ShouldNotBeNull();
        await PrzebiegAsync(7);
        (await HistoriaAsync(cel, odtworzony)).Count.ShouldBe(1);
        await BodyAsync(await f.Api.PostAsync($"{Url}/{odtworzony}/wznow", new { zalegle = true }, token));
    }

    [Fact]
    public async Task Operator_biura_prowadzi_harmonogram_ale_zgody_na_automat_udziela_firma()
    {
        if (Fabryka.TimeProvider.GetUtcNow() < new DateTimeOffset(2026, 3, 2, 10, 0, 0, TimeSpan.Zero))
        {
            Fabryka.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 3, 2, 10, 0, 0, TimeSpan.Zero));
        }

        var biuro = await new BiuroWorld(Fabryka).CreateOfficeAsync();
        var klient = await biuro.CreateClientAsync();
        var kontrahent = await PrzygotujAsync(biuro.Api, klient.OwnerToken);
        await biuro.LinkByOfficeRequestAsync(klient, klient.AccountantRoleId);
        var op = await biuro.AddOperatorAsync("Operator");
        await biuro.SetAccessAsync(klient, ("Osoba", op.UserId, klient.AccountantRoleId));
        var (_, token) = await biuro.SwitchAsync(op, klient.TenantId);
        var jakoBiuro = new Firma(biuro.Api, klient.TenantId, token!, kontrahent);
        var id = await AktywnyAsync(jakoBiuro, Dane(kontrahent));
        (await AutomatAsync(jakoBiuro, id)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await SqlAsync("SELECT count(*) FROM audit_entries WHERE biuro_id IS NOT NULL AND resource_type = 'harmonogram-faktur'", klient.TenantId)).ShouldNotBe("0");
        await BodyAsync(await AutomatAsync(jakoBiuro with { Token = klient.OwnerToken }, id));
        await PrzebiegAsync();
        Tekst((await HistoriaAsync(jakoBiuro, id)).ShouldHaveSingleItem(), "wynik").ShouldBe("Wystawiona");
    }
}

/// <summary>Etap 24: uprawnienia, obca firma, potwierdzenie tożsamości i granice klucza API.</summary>
public sealed class FakturyCykliczneDostepTests(RejestryOnlineFactory factory) : CykliczneScenariusze(factory), IClassFixture<RejestryOnlineFactory>
{
    private static readonly string[] Klucz = ["faktury-cykliczne.odczyt", "faktury-cykliczne.edycja"];

    [Fact]
    public async Task Authz_i_obca_firma()
    {
        var f = await FirmaAsync();
        var viewer = await f.Api.AddMemberAsync(Fabryka, f.Token, f.Tenant, "Viewer");
        var (_, other) = await f.Api.CreateFirmAsync((await f.Api.RegisterAndLoginAsync()).AccessToken, "Inna");
        var id = await UtworzAsync(f, Dane(f.Kontrahent));
        var dane = Dane(f.Kontrahent);
        var termin = $"{Url}/{id}/terminy/{Iso(Dzis)}/pomin";
        (HttpMethod M, string Sciezka, object? Body, bool Odczyt, bool Obca)[] trasy =
        [
            (HttpMethod.Get, Url, null, true, false), (HttpMethod.Get, $"{Url}/metadane-listy", null, true, false), (HttpMethod.Get, $"{Url}/metadane-formularza", null, true, false),
            (HttpMethod.Get, $"{Url}/zmienne", null, true, false), (HttpMethod.Get, $"{Url}/{id}", null, true, true), (HttpMethod.Get, $"{Url}/{id}/terminy", null, true, true),
            (HttpMethod.Get, $"{Url}/{id}/historia", null, true, true), (HttpMethod.Post, $"{Url}/podglad?id={id}", dane, true, true), (HttpMethod.Get, $"{Url}/z-faktury/{id}", null, false, true),
            (HttpMethod.Post, Url, dane, false, false), (HttpMethod.Put, $"{Url}/{id}", dane, false, true), (HttpMethod.Post, $"{Url}/{id}/uruchom", null, false, true),
            (HttpMethod.Post, $"{Url}/{id}/wstrzymaj", null, false, true), (HttpMethod.Post, $"{Url}/{id}/wznow", new { zalegle = false }, false, true), (HttpMethod.Post, $"{Url}/{id}/przygotuj", null, false, true),
            (HttpMethod.Post, termin, null, false, true), (HttpMethod.Delete, termin, null, false, true),
            (HttpMethod.Post, $"{Url}/{id}/automat", new { tryb = "Wystaw", odcisk = "x" }, false, true), (HttpMethod.Delete, $"{Url}/{id}/automat", null, false, true),
            (HttpMethod.Delete, $"{Url}/{id}", null, false, true),
        ];
        foreach (var (metoda, sciezka, body, odczyt, obca) in trasy)
        {
            (await f.Api.StatusOfAsync(metoda, sciezka, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await f.Api.StatusOfAsync(metoda, sciezka, viewer.AccessToken, body)).ShouldBe(odczyt ? HttpStatusCode.OK : HttpStatusCode.Forbidden, sciezka);
            if (obca)
            {
                // Podgląd sprawdza najpierw dane formularza, a kontrahent też jest z obcej firmy.
                (await f.Api.StatusOfAsync(metoda, sciezka, other, body)).ShouldBe(HttpStatusCode.NotFound, sciezka);
            }
        }

        (await f.Api.GetJsonAsync(Url, other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await f.Api.StatusOfAsync(HttpMethod.Post, Url, other, dane)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Wlaczenie_automatu_wymaga_potwierdzenia_tozsamosci()
    {
        var f = await FirmaAsync();
        var id = await UtworzAsync(f, Dane(f.Kontrahent));
        Fabryka.TimeProvider.Advance(TimeSpan.FromMinutes(11));
        await KodAsync(await AutomatAsync(f, id), HttpStatusCode.Forbidden, "auth.step_up_wymagany");
        var token = Tekst(await BodyAsync(await f.Api.PostAsync("/api/v1/auth/step-up", new { password = AuthApi.Password }, f.Token)), "accessToken");
        await BodyAsync(await AutomatAsync(f, id, token: token));
    }

    [Fact]
    public async Task Klucz_api_przygotowuje_tylko_harmonogram_roboczy()
    {
        var f = await FirmaAsync();
        var sekret = Tekst(await BodyAsync(await f.Api.PostAsync("/api/v1/klucze-api", new { nazwa = "Agent", uprawnienia = Klucz, dniWaznosci = 30 }, f.Token), HttpStatusCode.Created), "sekret");
        async Task<HttpResponseMessage> Kluczem(HttpMethod metoda, string sciezka, object? body = null)
        {
            using var zadanie = new HttpRequestMessage(metoda, sciezka) { Content = body is null ? null : System.Net.Http.Json.JsonContent.Create(body) };
            zadanie.Headers.Authorization = new("ApiKey", sekret);
            return await f.Api.Client.SendAsync(zadanie, Ct);
        }

        var id = Id(await BodyAsync(await Kluczem(HttpMethod.Post, Url, Dane(f.Kontrahent)), HttpStatusCode.Created));
        await BodyAsync(await Kluczem(HttpMethod.Put, $"{Url}/{id}", Dane(f.Kontrahent, cena: "120")));
        await BodyAsync(await Kluczem(HttpMethod.Get, $"{Url}/{id}/terminy"));
        foreach (var (metoda, sciezka, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, "uruchom", null), (HttpMethod.Post, "wznow", new { }), (HttpMethod.Post, "wstrzymaj", null), (HttpMethod.Post, "przygotuj", null),
            (HttpMethod.Post, "automat", new { tryb = "Wystaw", odcisk = "x" }), (HttpMethod.Delete, "automat", null), (HttpMethod.Post, $"terminy/{Iso(Dzis)}/pomin", null),
        })
        {
            (await Kluczem(metoda, $"{Url}/{id}/{sciezka}", body)).StatusCode.ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }

        (await Kluczem(HttpMethod.Delete, $"{Url}/{id}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await BodyAsync(await f.Api.PostAsync($"{Url}/{id}/uruchom", null, f.Token));
        await KodAsync(await Kluczem(HttpMethod.Put, $"{Url}/{id}", Dane(f.Kontrahent, cena: "999")), HttpStatusCode.Forbidden, "cykliczne.klucz_tylko_roboczy");
    }
}
