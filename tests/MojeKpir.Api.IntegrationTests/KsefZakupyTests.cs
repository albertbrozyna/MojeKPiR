using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Ksef;
using MojeKpir.Infrastructure.Ksef;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Pobieranie włączone, wysyłka wyłączona — przełączniki są niezależne. Małe strony, żeby stronicowanie było widoczne.</summary>
public sealed class KsefZakupyFactory : ApiFactory
{
    public SerwerAtrapyKsef Serwer => Services.GetRequiredService<SerwerAtrapyKsef>();

    public SiecKsef Siec { get; private set; } = null!;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ksef:PobieranieWlaczone"] = "true", ["Ksef:Pobieranie:RozmiarStrony"] = "10", ["Ksef:Pobieranie:MaksPlikow"] = "40", ["Ksef:Pobieranie:MaksProb"] = "2",
            ["Ksef:Produkcja:Dozwolone"] = "true", ["Identity:AccessTokenLifetime"] = "30.00:00:00", ["Ksef:Test:AdresApi"] = "https://ksef-test.invalid/v2/",
            ["Ksef:Produkcja:AdresApi"] = "https://ksef.invalid/v2/",
        }));
        builder.ConfigureTestServices(s => s.AddHttpClient("ksef").SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(sp => Siec = new SiecKsef(sp.GetRequiredService<SerwerAtrapyKsef>())));
    }
}

/// <summary>Etap 06c-1 (ADR-097): przyrostowe pobieranie faktur zakupu. Wyłącznie symulator — nic nie wychodzi do sieci.</summary>
public sealed class KsefZakupyTests(KsefZakupyFactory factory) : IClassFixture<KsefZakupyFactory>
{
    private const string Zakupy = "/api/v1/ksef/zakupy";
    private const string Import = "/api/v1/ksef/zakupy/import";
    private const string Lista = "/invoices/query/metadata";
    private const string Sprzedawca = "5265877635";
    private static int _nip = 500_000;

    private sealed record Firma(AuthApi Api, string Token, string Podglad, string Obcy, Guid TenantId, string Nip);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private DateTimeOffset Teraz => factory.TimeProvider.GetUtcNow();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(Ct);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) => (await BodyAsync(r, expected)).GetProperty("code").GetString().ShouldBe(kod);

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string NowyNip()
    {
        int[] wagi = [6, 5, 7, 2, 3, 4, 5, 6, 7];
        while (true)
        {
            var baza = $"52{Interlocked.Increment(ref _nip):D7}";
            var suma = baza.Select((c, i) => (c - '0') * wagi[i]).Sum() % 11;
            if (suma < 10)
            {
                return baza + suma;
            }
        }
    }

    private async Task<Firma> FirmaAsync(string? srodowisko = "Test", string odDnia = "2026-12-01", bool automatyczny = false, string? kategoria = "uslugi_obce")
    {
        var poczatek = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        if (Teraz < poczatek)
        {
            factory.TimeProvider.SetUtcNow(poczatek);
        }

        var api = new AuthApi(factory);
        var nip = NowyNip();
        var (tenantId, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var (_, podglad, _) = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var (_, obcy) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip, nazwaPelna = "ACME", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, token));
        var s = new Firma(api, token, podglad, obcy, tenantId, nip);
        if (srodowisko is not null)
        {
            await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/ksef/polaczenie", new { srodowisko, metoda = "Token", token = $"20261220-EC-TAJNY|nip-{nip}|0123456789abcdef" }, token));
            await BodyAsync(await UstawAsync(s, odDnia, automatyczny, kategoria: kategoria));
        }

        return s;
    }

    private static Task<HttpResponseMessage> UstawAsync(Firma s, string odDnia, bool automatyczny, int interwalMinut = 60, string? kategoria = "uslugi_obce", string? token = null) =>
        s.Api.SendAsync(HttpMethod.Put, Import, new { automatyczny, odDnia, interwalMinut, domyslnaKategoria = kategoria }, token ?? s.Token);

    private static byte[] Xml(string nabywca, string numer, string sprzedawca = Sprzedawca, string? kwota = null, bool kasowa = false) => Encoding.UTF8.GetBytes($"""
        <?xml version="1.0" encoding="utf-8"?>
        <Faktura xmlns="http://crd.gov.pl/wzor/2025/06/25/13775/">
          <Naglowek>
            <KodFormularza kodSystemowy="FA (3)" wersjaSchemy="1-0E">FA</KodFormularza>
            <WariantFormularza>3</WariantFormularza>
            <DataWytworzeniaFa>2026-12-20T10:00:00Z</DataWytworzeniaFa>
          </Naglowek>
          <Podmiot1>
            <DaneIdentyfikacyjne><NIP>{sprzedawca}</NIP><Nazwa>Dostawca Sp. z o.o.</Nazwa></DaneIdentyfikacyjne>
            <Adres><KodKraju>PL</KodKraju><AdresL1>Długa 5</AdresL1><AdresL2>00-002 Warszawa</AdresL2></Adres>
          </Podmiot1>
          <Podmiot2>
            <DaneIdentyfikacyjne><NIP>{nabywca}</NIP><Nazwa>ACME</Nazwa></DaneIdentyfikacyjne>
            <Adres><KodKraju>PL</KodKraju><AdresL1>Prosta 1</AdresL1></Adres>
            <JST>2</JST><GV>2</GV>
          </Podmiot2>
          <Fa>
            <KodWaluty>PLN</KodWaluty><P_1>2026-12-10</P_1><P_2>{numer}</P_2><P_6>2026-12-09</P_6>
            <P_13_1>{kwota ?? "100.00"}</P_13_1><P_14_1>23.00</P_14_1><P_15>123.00</P_15>
            <Adnotacje><P_16>{(kasowa ? 1 : 2)}</P_16><P_17>2</P_17><P_18>2</P_18><P_18A>2</P_18A><Zwolnienie><P_19N>1</P_19N></Zwolnienie>
              <NoweSrodkiTransportu><P_22N>1</P_22N></NoweSrodkiTransportu><P_23>2</P_23><PMarzy><P_PMarzyN>1</P_PMarzyN></PMarzy></Adnotacje>
            <RodzajFaktury>VAT</RodzajFaktury>
            <FaWiersz><NrWierszaFa>1</NrWierszaFa><P_7>Hosting</P_7><P_8A>szt.</P_8A><P_8B>1</P_8B><P_9A>100</P_9A><P_11>100.00</P_11><P_12>23</P_12></FaWiersz>
          </Fa>
        </Faktura>
        """);

    private ZakupAtrapy Dodaj(Firma s, string numer, TimeSpan? temu = null, string sprzedawca = Sprzedawca, bool kasowa = false) => factory.Serwer.DodajZakup(Xml(s.Nip, numer, sprzedawca, kasowa: kasowa), Teraz - (temu ?? TimeSpan.FromHours(1)));

    private async Task<int> PrzebiegAsync(TimeSpan? po = null)
    {
        factory.TimeProvider.Advance(po ?? TimeSpan.FromSeconds(10));
        return await factory.Services.CreateScope().ServiceProvider.GetRequiredService<KsefZakupyJobRunner>().RunOnceAsync(Ct);
    }

    private async Task<JsonElement> PobierzAsync(Firma s, TimeSpan? po = null)
    {
        await BodyAsync(await s.Api.PostAsync($"{Import}/uruchom", null, s.Token));
        await PrzebiegAsync(po);
        return await StanAsync(s);
    }

    private static async Task<JsonElement> StanAsync(Firma s) => (await s.Api.GetJsonAsync(Import, s.Token)).GetProperty("data");

    private static async Task<List<JsonElement>> FakturyAsync(Firma s, string filtr = "") => [.. (await s.Api.GetJsonAsync($"{Zakupy}?limit=100{filtr}", s.Token)).GetProperty("items").EnumerateArray()];

    private static async Task<JsonElement> FakturaAsync(Firma s, Guid id) => (await s.Api.GetJsonAsync($"{Zakupy}/{id}", s.Token)).GetProperty("data");

    private static Task<HttpResponseMessage> ImportujAsync(Firma s, Guid id, object? dane = null) => s.Api.PostAsync($"{Zakupy}/{id}/importuj", dane ?? new { }, s.Token);

    private static HttpResponseMessage Stan(HttpStatusCode kod, string tresc = "") => new(kod) { Content = new StringContent(tresc, Encoding.UTF8, "application/problem+json") };

    private int Zapytania() => factory.Serwer.Zadania.Count(z => z.EndsWith("invoices/query/metadata", StringComparison.Ordinal));

    private async Task<NpgsqlConnection> BazaAsync(Firma s)
    {
        var db = new NpgsqlConnection(factory.OwnerConnectionString);
        await db.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.current_tenant', $1, false)", db) { Parameters = { new() { Value = s.TenantId.ToString() } } };
        await cmd.ExecuteNonQueryAsync(Ct);
        return db;
    }

    [Fact]
    public async Task Pelny_przeplyw_szkic_zakupu_kontrahent_powiadomienie_i_plik()
    {
        var s = await FirmaAsync();
        var zakup = Dodaj(s, "FS/7/2026", kasowa: true);
        var stan = await PobierzAsync(s);
        (stan.GetProperty("doRozpatrzenia").GetInt32(), stan.GetProperty("nastepnyO").ValueKind, stan.GetProperty("blad").ValueKind).ShouldBe((1, JsonValueKind.Null, JsonValueKind.Null));
        stan.GetProperty("kompletneDo").GetDateTimeOffset().ShouldBe(Teraz, TimeSpan.FromSeconds(1));

        var f = (await FakturyAsync(s)).ShouldHaveSingleItem();
        (Tekst(f, "numerKsef"), Tekst(f, "status"), Tekst(f, "statusPliku"), Tekst(f, "brutto"), Tekst(f, "sprzedawcaNip")).ShouldBe((zakup.NumerKsef, "Wykryta", "Pobrany", "123.00", Sprzedawca));
        using (var xml = await s.Api.SendAsync(HttpMethod.Get, $"{Zakupy}/{Id(f)}/xml", null, s.Token))
        {
            (await xml.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(zakup.Plik);
        }

        await factory.DrainOutboxAsync();
        (await s.Api.GetJsonAsync("/api/v1/powiadomienia", s.Token)).GetRawText().ShouldContain("/ksef/zakupy");
        (await s.Api.GetJsonAsync("/api/v1/powiadomienia", s.Podglad)).GetRawText().ShouldNotContain("/ksef/zakupy");

        var wynik = await BodyAsync(await ImportujAsync(s, Id(f)));
        (wynik.GetProperty("powiazana").GetBoolean(), wynik.GetProperty("nowyKontrahent").GetBoolean()).ShouldBe((false, true));
        var dokument = (await s.Api.GetJsonAsync($"/api/v1/zakupy/{wynik.GetProperty("dokumentId").GetGuid()}", s.Token)).GetProperty("data");
        (Tekst(dokument, "numerObcy"), Tekst(dokument, "status"), Tekst(dokument, "dataWplywu")).ShouldBe(("FS/7/2026", "Szkic", "2026-12-20"));
        dokument.GetProperty("sprzedawcaKasowy").GetBoolean().ShouldBeTrue("faktura ma adnotację „metoda kasowa” (P_16)");
        dokument.GetProperty("numerKsef").ValueKind.ShouldBe(JsonValueKind.Null, "numer ze środowiska testowego nie może trafić do VAT i JPK");
        dokument.GetProperty("kontrahentId").ValueKind.ShouldBe(JsonValueKind.String);
        dokument.GetRawText().ShouldContain("Długa 5");
        dokument.GetRawText().ShouldContain("uslugi_obce");

        // Karta dostawcy nie ma jeszcze adresu — szkic da się dalej edytować, a adres z faktury zostaje.
        var zmieniony = await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"/api/v1/zakupy/{Id(dokument)}", new
        {
            numerObcy = "FS/7/2026", dataWystawienia = "2026-12-10", dataWplywu = "2026-12-20", kontrahentId = dokument.GetProperty("kontrahentId").GetGuid(),
            pozycje = new[] { new { opis = "Hosting roczny", kategoria = "uslugi_obce", netto = "100.00", stawkaVat = "23" } },
        }, s.Token));
        zmieniony.GetRawText().ShouldContain("Długa 5");

        await KodAsync(await ImportujAsync(s, Id(f)), HttpStatusCode.Conflict, "ksef.zakup_zaimportowany");
        (await FakturaAsync(s, Id(f))).GetProperty("dokumentId").GetGuid().ShouldBe(Id(dokument));

        // Druga faktura tego dostawcy trafia na istniejącą kartę.
        Dodaj(s, "FS/8/2026", TimeSpan.Zero);
        await PobierzAsync(s, TimeSpan.FromMinutes(4));
        var druga = (await FakturyAsync(s, "&status=Wykryta")).ShouldHaveSingleItem();
        (await BodyAsync(await ImportujAsync(s, Id(druga)))).GetProperty("nowyKontrahent").GetBoolean().ShouldBeFalse();
        (await s.Api.GetJsonAsync("/api/v1/kontrahenci", s.Token)).GetProperty("items").GetArrayLength().ShouldBe(1);

        // Usunięcie szkicu zwalnia fakturę do ponownego importu.
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/zakupy/{Id(dokument)}", s.Token)).ShouldBe(HttpStatusCode.NoContent);
        await factory.DrainOutboxAsync();
        Tekst(await FakturaAsync(s, Id(f)), "status").ShouldBe("Wykryta");
        await BodyAsync(await ImportujAsync(s, Id(f)));
    }

    [Fact]
    public async Task Trzy_strony_z_przerwaniem_po_drugiej_wznowienie_bez_dubli_i_luk()
    {
        var s = await FirmaAsync();
        var oczekiwane = Enumerable.Range(0, 25).Select(i => Dodaj(s, $"FS/{i}", TimeSpan.FromMinutes(120 - (i / 2))).NumerKsef).Order(StringComparer.Ordinal).ToList();
        var strony = 0;
        factory.Siec.Przed = r => r.RequestUri!.AbsolutePath.EndsWith(Lista, StringComparison.Ordinal) && ++strony == 3 ? throw new InvalidOperationException("awaria programu") : null;
        try
        {
            await PobierzAsync(s);
        }
        finally
        {
            factory.Siec.Przed = null;
        }

        (await FakturyAsync(s)).Count.ShouldBe(20);
        (await PrzebiegAsync(TimeSpan.FromMinutes(1))).ShouldBe(0, "przerwany przebieg trzyma dzierżawę");
        (await PrzebiegAsync(TimeSpan.FromMinutes(10))).ShouldBe(1);
        var faktury = await FakturyAsync(s);
        faktury.Select(f => Tekst(f, "numerKsef")!).Order(StringComparer.Ordinal).ShouldBe(oczekiwane);
        faktury.ShouldAllBe(f => Tekst(f, "statusPliku") == "Pobrany");
        (await StanAsync(s)).GetProperty("kompletnyO").ValueKind.ShouldBe(JsonValueKind.String);
    }

    [Fact]
    public async Task Hwm_opoznia_nowe_faktury_i_przesuwa_punkt_bez_luk()
    {
        var s = await FirmaAsync();
        try
        {
            var hwm = Teraz.AddMinutes(-30);
            factory.Serwer.Hwm = hwm;
            Dodaj(s, "PRZED");
            Dodaj(s, "GRANICA", TimeSpan.FromMinutes(30));
            Dodaj(s, "PO", TimeSpan.FromMinutes(20));
            var stan = await PobierzAsync(s);
            stan.GetProperty("kompletneDo").GetDateTimeOffset().ShouldBe(hwm);
            (await FakturyAsync(s)).Select(f => Tekst(f, "numerFaktury")).ShouldBe(["GRANICA", "PRZED"]);

            // Faktura zapisana dokładnie na granicy okna już po jego odczytaniu nie ginie: kolejne okno zaczyna się w tym samym punkcie.
            factory.Serwer.DodajZakup(Xml(s.Nip, "GRANICA-2"), hwm);
            factory.Serwer.Hwm = null;
            await PobierzAsync(s, TimeSpan.FromMinutes(4));
            (await FakturyAsync(s)).Select(f => Tekst(f, "numerFaktury")).Order().ShouldBe(["GRANICA", "GRANICA-2", "PO", "PRZED"]);

            // Znacznik starszy niż punkt (21183): nic nowego, bez błędu i bez cofania.
            var punkt = (await StanAsync(s)).GetProperty("kompletneDo").GetDateTimeOffset();
            factory.Serwer.Hwm = hwm;
            stan = await PobierzAsync(s, TimeSpan.FromMinutes(4));
            (stan.GetProperty("blad").ValueKind, stan.GetProperty("kompletneDo").GetDateTimeOffset()).ShouldBe((JsonValueKind.Null, punkt));
        }
        finally
        {
            factory.Serwer.Hwm = null;
        }
    }

    [Fact]
    public async Task Dlugi_zakres_dzieli_na_okna_a_ucieta_lista_kontynuuje_od_ostatniej_daty()
    {
        var s = await FirmaAsync(odDnia: "2026-03-01");
        var numery = Enumerable.Range(0, 14).Select(i => Dodaj(s, $"FS/{i}", TimeSpan.FromDays(290 - (20 * i))).NumerKsef).ToList();
        await PobierzAsync(s);
        (await FakturyAsync(s)).Select(f => Tekst(f, "numerKsef")).ShouldBe(numery.AsEnumerable().Reverse());
        (await StanAsync(s)).GetProperty("kompletnyO").ValueKind.ShouldBe(JsonValueKind.String);

        var t = await FirmaAsync();
        factory.Serwer.MaksWynikow = 10;
        try
        {
            for (var i = 0; i < 22; i++)
            {
                Dodaj(t, $"U/{i}", TimeSpan.FromMinutes(100 - i));
            }

            await PobierzAsync(t);
            (await FakturyAsync(t)).Select(f => Tekst(f, "numerFaktury")).Distinct().Count().ShouldBe(22);
        }
        finally
        {
            factory.Serwer.MaksWynikow = 10_000;
        }
    }

    [Fact]
    public async Task Limit_stron_dokonczy_nastepny_przebieg_bez_automatu()
    {
        var s = await FirmaAsync();
        for (var i = 0; i < 55; i++)
        {
            Dodaj(s, $"L/{i}", TimeSpan.FromMinutes(200 - i));
        }

        var stan = await PobierzAsync(s);
        stan.GetProperty("nastepnyO").GetDateTimeOffset().ShouldBe(Teraz.AddMinutes(15));
        stan.GetProperty("kompletnyO").ValueKind.ShouldBe(JsonValueKind.Null);
        (await FakturyAsync(s)).Count.ShouldBe(50);
        await PrzebiegAsync(TimeSpan.FromMinutes(15));
        var faktury = await FakturyAsync(s);
        faktury.Count.ShouldBe(55);
        faktury.ShouldAllBe(f => Tekst(f, "statusPliku") == "Pobrany");
        (await StanAsync(s)).GetProperty("nastepnyO").ValueKind.ShouldBe(JsonValueKind.Null);
        (await PrzebiegAsync(TimeSpan.FromHours(5))).ShouldBe(0);
    }

    [Fact]
    public async Task Zly_skrot_nie_trafia_do_archiwum_a_ponowienie_naprawia()
    {
        var s = await FirmaAsync();
        var zakup = Dodaj(s, "ZLY");
        var obcy = factory.Serwer.DodajZakup(Xml(s.Nip, "OBCY-NUMER"), Teraz, "1234563218-20261220-0100001AF629-AF");
        factory.Siec.Przed = r => r.RequestUri!.AbsolutePath.EndsWith(Uri.EscapeDataString(zakup.NumerKsef), StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Xml(s.Nip, "ZLY", kwota: "999.00")) } : null;
        try
        {
            await PobierzAsync(s);
            var f = (await FakturyAsync(s, "&fraza=ZLY")).ShouldHaveSingleItem();
            (Tekst(f, "statusPliku"), Tekst(f, "problem")).ShouldBe(("Oczekuje", "Pobrany plik nie zgadza się ze skrótem podanym przez KSeF."));
            await KodAsync(await ImportujAsync(s, Id(f)), HttpStatusCode.UnprocessableEntity, "ksef.zakup_bez_pliku");
            await PrzebiegAsync(TimeSpan.FromMinutes(16));
            Tekst(await FakturaAsync(s, Id(f)), "statusPliku").ShouldBe("Blad");
            (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Zakupy}/{Id(f)}/xml", s.Token)).ShouldBe(HttpStatusCode.UnprocessableEntity);
            factory.Siec.Przed = null;
            await BodyAsync(await s.Api.PostAsync($"{Zakupy}/{Id(f)}/pobierz-plik", null, s.Token));
            await PrzebiegAsync(TimeSpan.FromMinutes(4));
            Tekst(await FakturaAsync(s, Id(f)), "statusPliku").ShouldBe("Pobrany");
        }
        finally
        {
            factory.Siec.Przed = null;
        }

        // Numer KSeF ze złą sumą albo cudzym NIP: faktura jest widoczna z problemem, plik nie jest pobierany.
        var podejrzana = (await FakturyAsync(s, "&fraza=OBCY")).ShouldHaveSingleItem();
        Tekst(podejrzana, "statusPliku").ShouldBe("Blad");
        await KodAsync(await s.Api.PostAsync($"{Zakupy}/{Id(podejrzana)}/pobierz-plik", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.plik_nie_do_ponowienia");
        factory.Serwer.Zadania.ShouldNotContain($"GET invoices/ksef/{obcy.NumerKsef}");
    }

    [Fact]
    public async Task Limit_zadan_wstrzymuje_wszystko_do_retry_after()
    {
        var s = await FirmaAsync();
        for (var i = 0; i < 15; i++)
        {
            Dodaj(s, $"R/{i}", TimeSpan.FromMinutes(100 - i));
        }

        var strony = 0;
        factory.Siec.Przed = r =>
        {
            if (!r.RequestUri!.AbsolutePath.EndsWith(Lista, StringComparison.Ordinal) || ++strony != 2)
            {
                return null;
            }

            var odp = Stan(HttpStatusCode.TooManyRequests, """{"title":"Too Many Requests","detail":"Przekroczono limit 20 żądań na godzinę."}""");
            odp.Headers.RetryAfter = new(TimeSpan.FromMinutes(30));
            return odp;
        };
        try
        {
            var stan = await PobierzAsync(s);
            stan.GetProperty("kodBledu").GetInt32().ShouldBe(429);
            stan.GetProperty("wstrzymanyDo").GetDateTimeOffset().ShouldBe(Teraz.AddMinutes(30));
            (await FakturyAsync(s)).Count.ShouldBe(10);
            var przed = factory.Serwer.Zadania.Count;
            await PobierzAsync(s, TimeSpan.FromMinutes(20));
            factory.Serwer.Zadania.Count.ShouldBe(przed);
            await PrzebiegAsync(TimeSpan.FromMinutes(11));
            (await FakturyAsync(s)).Count.ShouldBe(15);
            (await StanAsync(s)).GetProperty("kodBledu").ValueKind.ShouldBe(JsonValueKind.Null);
        }
        finally
        {
            factory.Siec.Przed = null;
        }
    }

    [Fact]
    public async Task Bledy_ksef_widac_w_stanie_a_punkt_zostaje()
    {
        var s = await FirmaAsync();
        Dodaj(s, "B/1");
        factory.Siec.Przed = r => r.RequestUri!.AbsolutePath.EndsWith(Lista, StringComparison.Ordinal)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"hasMore":false,"isTruncated":false,"permanentStorageHwmDate":"2026-12-20T09:00:00Z","invoices":[{"ksefNumber":"x"}]}""", Encoding.UTF8, "application/json") }
            : null;
        try
        {
            var stan = await PobierzAsync(s);
            Tekst(stan, "blad").ShouldBe("KSeF zwrócił nieczytelną odpowiedź.");
            stan.GetProperty("kompletneDo").ValueKind.ShouldBe(JsonValueKind.Null);
            factory.Siec.Przed = null;
            await PobierzAsync(s, TimeSpan.FromMinutes(4));
            (await FakturyAsync(s)).Count.ShouldBe(1);
        }
        finally
        {
            factory.Siec.Przed = null;
        }
    }

    [Fact]
    public async Task Automat_dziala_dopiero_po_wlaczeniu_i_trzyma_odstep()
    {
        var s = await FirmaAsync();
        Dodaj(s, "A/1");
        (await PrzebiegAsync(TimeSpan.FromHours(2))).ShouldBe(0);
        await BodyAsync(await UstawAsync(s, "2026-12-01", true, 30));
        (await PrzebiegAsync()).ShouldBe(1);
        var przed = Zapytania();
        (await PrzebiegAsync(TimeSpan.FromMinutes(29))).ShouldBe(0);
        (await PrzebiegAsync(TimeSpan.FromMinutes(1))).ShouldBe(1);
        Zapytania().ShouldBe(przed + 1);
        await BodyAsync(await UstawAsync(s, "2026-12-01", false));
        (await PrzebiegAsync(TimeSpan.FromHours(2))).ShouldBe(0);
        factory.Serwer.Zadania.ShouldNotContain(z => z.Contains("sessions", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Faktura_wprowadzona_recznie_jest_wiazana_zamiast_dublowana()
    {
        var s = await FirmaAsync();
        var reczny = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = "fs 9 / 2026", dataWystawienia = "2026-12-10",
            dostawca = new { nazwa = "Dostawca", nip = Sprzedawca, kodKraju = "PL", adresL1 = "Długa 5" },
            pozycje = new[] { new { opis = "Hosting", kategoria = "uslugi_obce", netto = "90.00", stawkaVat = "23" } },
        }, s.Token), HttpStatusCode.Created));
        Dodaj(s, "FS 9 / 2026");
        await PobierzAsync(s);
        var f = Id((await FakturyAsync(s)).ShouldHaveSingleItem());
        (await FakturaAsync(s, f)).GetProperty("wprowadzonyDokumentId").GetGuid().ShouldBe(reczny);
        var wynik = await BodyAsync(await ImportujAsync(s, f));
        (wynik.GetProperty("dokumentId").GetGuid(), wynik.GetProperty("powiazana").GetBoolean()).ShouldBe((reczny, true));
        wynik.GetProperty("uwagi").EnumerateArray().Select(u => Tekst(u, "kod")).ShouldBe(["powiazano", "inna_kwota"]);
        (await s.Api.GetJsonAsync("/api/v1/zakupy", s.Token)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Produkcja_przenosi_numer_ksef_na_dokument()
    {
        var s = await FirmaAsync("Produkcja");
        var zakup = Dodaj(s, "PROD/1");
        await PobierzAsync(s);
        var wynik = await BodyAsync(await ImportujAsync(s, Id((await FakturyAsync(s)).ShouldHaveSingleItem())));
        Tekst((await s.Api.GetJsonAsync($"/api/v1/zakupy/{wynik.GetProperty("dokumentId").GetGuid()}", s.Token)).GetProperty("data"), "numerKsef").ShouldBe(zakup.NumerKsef);
    }

    [Fact]
    public async Task Rownoczesny_import_tworzy_jeden_dokument()
    {
        var s = await FirmaAsync();
        Dodaj(s, "RR/1");
        await PobierzAsync(s);
        var f = Id((await FakturyAsync(s)).ShouldHaveSingleItem());
        var wyniki = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ImportujAsync(s, f)));
        wyniki.Count(r => r.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        wyniki.Where(r => r.StatusCode != HttpStatusCode.OK).ShouldAllBe(r => r.StatusCode == HttpStatusCode.Conflict);
        (await s.Api.GetJsonAsync("/api/v1/zakupy", s.Token)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Pominiecie_przywrocenie_filtry_i_brak_kategorii()
    {
        var s = await FirmaAsync(kategoria: null);
        Dodaj(s, "P/1");
        Dodaj(s, "P/2", TimeSpan.FromDays(3));
        await PobierzAsync(s);
        var f = Id((await FakturyAsync(s, "&fraza=P%2F1")).ShouldHaveSingleItem());
        (await FakturyAsync(s, "&fraza=%25")).ShouldBeEmpty();
        await KodAsync(await ImportujAsync(s, f), HttpStatusCode.BadRequest, "ksef.zakup_kategoria");
        (await BodyAsync(await ImportujAsync(s, f, new { kategoria = "nie_ma" }), HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("kategoria", out _).ShouldBeTrue();
        await KodAsync(await s.Api.PostAsync($"{Zakupy}/{f}/pomin", new { powod = " " }, s.Token), HttpStatusCode.BadRequest, "ksef.zakup_powod");
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Zakupy}/{f}/pomin", new { powod = "Wydatek prywatny" }, s.Token)), "status").ShouldBe("Pominieta");
        (await FakturyAsync(s, "&status=Pominieta")).Count.ShouldBe(1);
        await KodAsync(await ImportujAsync(s, f, new { kategoria = "uslugi_obce" }), HttpStatusCode.UnprocessableEntity, "ksef.zakup_pominiety");
        await BodyAsync(await s.Api.PostAsync($"{Zakupy}/{f}/przywroc", null, s.Token));
        await BodyAsync(await ImportujAsync(s, f, new { kategoria = "uslugi_obce" }));

        var dzien = Teraz.AddDays(-3).AddHours(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        (await FakturyAsync(s, $"&od={dzien}&do={dzien}")).Select(x => Tekst(x, "numerFaktury")).ShouldBe(["P/2"]);
        var strona = await s.Api.GetJsonAsync($"{Zakupy}?limit=1", s.Token);
        (await s.Api.GetJsonAsync($"{Zakupy}?limit=1&cursor={Uri.EscapeDataString(Tekst(strona, "nextCursor")!)}", s.Token)).GetProperty("items").EnumerateArray().Select(x => Tekst(x, "numerFaktury")).ShouldBe(["P/2"]);
    }

    [Fact]
    public async Task Authz_obca_firma_i_walidacja()
    {
        var s = await FirmaAsync();
        Dodaj(s, "Z/1");
        await PobierzAsync(s);
        var f = Id((await FakturyAsync(s)).ShouldHaveSingleItem());
        (HttpMethod Metoda, string Url, object? Tresc)[] odczyty =
            [(HttpMethod.Get, Zakupy, null), (HttpMethod.Get, Import, null), (HttpMethod.Get, $"{Zakupy}/metadane?id={f}", null), (HttpMethod.Get, $"{Zakupy}/metadane-listy", null), (HttpMethod.Get, $"{Zakupy}/{f}", null), (HttpMethod.Get, $"{Zakupy}/{f}/xml", null)];
        (HttpMethod Metoda, string Url, object? Tresc)[] zapisy =
        [
            (HttpMethod.Put, Import, new { automatyczny = false, odDnia = "2026-12-01", interwalMinut = 60 }), (HttpMethod.Post, $"{Import}/uruchom", null), (HttpMethod.Post, $"{Zakupy}/{f}/importuj", new { }),
            (HttpMethod.Post, $"{Zakupy}/{f}/pomin", new { powod = "x" }), (HttpMethod.Post, $"{Zakupy}/{f}/przywroc", null), (HttpMethod.Post, $"{Zakupy}/{f}/pobierz-plik", null),
        ];
        foreach (var (metoda, url, tresc) in odczyty.Concat(zapisy))
        {
            using var bez = await s.Api.SendAsync(metoda, url, tresc);
            bez.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, url);
            using var podglad = await s.Api.SendAsync(metoda, url, tresc, s.Podglad);
            podglad.StatusCode.ShouldBe(metoda == HttpMethod.Get ? HttpStatusCode.OK : HttpStatusCode.Forbidden, url);
            if (url.Contains(f.ToString(), StringComparison.Ordinal))
            {
                using var obcy = await s.Api.SendAsync(metoda, url, tresc, s.Obcy);
                obcy.StatusCode.ShouldBe(HttpStatusCode.NotFound, url);
            }
        }

        (await s.Api.GetJsonAsync(Zakupy, s.Obcy)).GetProperty("items").GetArrayLength().ShouldBe(0);
        await KodAsync(await s.Api.PostAsync($"{Import}/uruchom", null, s.Obcy), HttpStatusCode.UnprocessableEntity, "ksef.brak_polaczenia");
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Zakupy}?status=xyz", s.Token)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Zakupy}?cursor=xyz", s.Token)).ShouldBe(HttpStatusCode.BadRequest);
        await KodAsync(await UstawAsync(s, "2030-01-01", false), HttpStatusCode.BadRequest, "ksef.import_od_dnia");
        await KodAsync(await UstawAsync(s, "2020-01-01", false), HttpStatusCode.BadRequest, "ksef.import_od_dnia");
        await KodAsync(await UstawAsync(s, "2026-12-01", true, 5), HttpStatusCode.BadRequest, "ksef.import_interwal");
        await KodAsync(await UstawAsync(s, "2026-12-01", true, kategoria: "nie_ma"), HttpStatusCode.BadRequest, "ksef.import_kategoria");

        // Import faktury to zapis w module zakupów: samo uprawnienie do KSeF nie wystarczy.
        var metadane = await s.Api.GetJsonAsync($"{Zakupy}/metadane?id={f}", s.Token);
        metadane.GetProperty("import").EnumerateArray().Select(p => Tekst(p, "name")).ShouldBe(["kategoria"]);
        Tekst(metadane, "domyslnaKategoria").ShouldBe("uslugi_obce");
    }

    [Fact]
    public async Task Import_sprawdza_tez_uprawnienia_do_zakupow_i_kontrahentow()
    {
        var s = await FirmaAsync();
        Dodaj(s, "UPR/1");
        await PobierzAsync(s);
        var f = Id((await FakturyAsync(s)).ShouldHaveSingleItem());
        var tylkoKsef = await CzlonekAsync(s, "ksef.odczyt", "ksef.import");
        await KodAsync(await s.Api.PostAsync($"{Zakupy}/{f}/importuj", new { }, tylkoKsef), HttpStatusCode.Forbidden, "ksef.import_bez_zakupow");
        var zakupowiec = await CzlonekAsync(s, "ksef.odczyt", "ksef.import", "zakupy.odczyt", "zakupy.edycja");
        var wynik = await BodyAsync(await s.Api.PostAsync($"{Zakupy}/{f}/importuj", new { }, zakupowiec));
        wynik.GetProperty("nowyKontrahent").GetBoolean().ShouldBeFalse();
        wynik.GetProperty("uwagi").EnumerateArray().Select(u => Tekst(u, "kod")).ShouldContain("bez_kontrahenta");
        (await s.Api.GetJsonAsync("/api/v1/kontrahenci", s.Token)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    private async Task<string> CzlonekAsync(Firma s, params string[] uprawnienia)
    {
        var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Token, s.TenantId);
        var rola = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "KSeF " + Guid.CreateVersion7(), uprawnienia }, s.Token), HttpStatusCode.Created));
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", s.Token)).ShouldBe(HttpStatusCode.NoContent);
        return czlonek.AccessToken;
    }

    [Fact]
    public async Task Korekta_wymaga_przyczyny_i_tworzy_dokument_korygujacy()
    {
        var s = await FirmaAsync();
        var xml = Encoding.UTF8.GetString(Xml(s.Nip, "KOR/1", kwota: "-100.00")).Replace(">23.00<", ">-23.00<", StringComparison.Ordinal).Replace(">123.00<", ">-123.00<", StringComparison.Ordinal)
            .Replace("<RodzajFaktury>VAT</RodzajFaktury>", """
                <RodzajFaktury>KOR</RodzajFaktury><PrzyczynaKorekty>Rabat</PrzyczynaKorekty><TypKorekty>2</TypKorekty>
                <DaneFaKorygowanej><DataWystFaKorygowanej>2026-12-05</DataWystFaKorygowanej><NrFaKorygowanej>FS/1</NrFaKorygowanej><NrKSeFN>1</NrKSeFN></DaneFaKorygowanej>
                """, StringComparison.Ordinal);
        factory.Serwer.DodajZakup(Encoding.UTF8.GetBytes(xml), Teraz);
        await PobierzAsync(s);
        var f = (await FakturyAsync(s)).ShouldHaveSingleItem();
        (f.GetProperty("korekta").GetBoolean(), Tekst(f, "brutto")).ShouldBe((true, "-123.00"));
        var pola = (await s.Api.GetJsonAsync($"{Zakupy}/metadane?id={Id(f)}", s.Token)).GetProperty("import").EnumerateArray().ToList();
        var przyczyna = pola.Single(p => Tekst(p, "name") == "przyczynaKorekty");
        przyczyna.GetProperty("required").GetBoolean().ShouldBeTrue();
        (await BodyAsync(await ImportujAsync(s, Id(f)), HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("przyczynaKorekty", out _).ShouldBeTrue();
        var wynik = await BodyAsync(await ImportujAsync(s, Id(f), new { przyczynaKorekty = Tekst(przyczyna.GetProperty("options")[0], "value") }));
        var d = (await s.Api.GetJsonAsync($"/api/v1/zakupy/{wynik.GetProperty("dokumentId").GetGuid()}", s.Token)).GetProperty("data");
        (Tekst(d, "typDokumentu"), Tekst(d, "bruttoRazem")).ShouldBe(("FZK", "-123.00"));
    }

    [Fact]
    public async Task Izolacja_firm_ten_sam_dostawca_i_osobne_punkty()
    {
        var a = await FirmaAsync();
        var b = await FirmaAsync();
        Dodaj(a, "WSPOLNY");
        Dodaj(b, "WSPOLNY");
        await PobierzAsync(a);
        (await FakturyAsync(a)).Count.ShouldBe(1);
        (await FakturyAsync(b)).ShouldBeEmpty();
        await PobierzAsync(b);
        Tekst((await FakturyAsync(b)).ShouldHaveSingleItem(), "numerKsef").ShouldNotBe(Tekst((await FakturyAsync(a)).ShouldHaveSingleItem(), "numerKsef"));
    }

    [Fact]
    public async Task Idempotency_key_nie_zleca_drugi_raz()
    {
        var s = await FirmaAsync();
        Dodaj(s, "I/1");
        await PobierzAsync(s);
        var f = Id((await FakturyAsync(s)).ShouldHaveSingleItem());
        async Task<JsonElement> ZKluczemAsync()
        {
            using var klient = factory.CreateClient();
            using var z = new HttpRequestMessage(HttpMethod.Post, $"{Zakupy}/{f}/importuj") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
            z.Headers.Authorization = new("Bearer", s.Token);
            z.Headers.Add("Idempotency-Key", $"klucz-{f}");
            return await BodyAsync(await klient.SendAsync(z, Ct));
        }

        (await ZKluczemAsync()).GetProperty("dokumentId").GetGuid().ShouldBe((await ZKluczemAsync()).GetProperty("dokumentId").GetGuid());
    }

    [Fact]
    public async Task Archiwum_jest_niezmienne_w_bazie()
    {
        var s = await FirmaAsync();
        Dodaj(s, "N/1");
        await PobierzAsync(s);
        await using var db = await BazaAsync(s);
        foreach (var sql in new[]
        {
            "UPDATE ksef_zakupy_pliki SET pobrano_o = now() WHERE tenant_id = $1", "DELETE FROM ksef_zakupy_pliki WHERE tenant_id = $1", "DELETE FROM ksef_zakupy WHERE tenant_id = $1",
            "UPDATE ksef_zakupy SET skrot = repeat('x', 44) WHERE tenant_id = $1", "UPDATE ksef_zakupy SET brutto = 1 WHERE tenant_id = $1",
        })
        {
            await using var cmd = new NpgsqlCommand(sql, db) { Parameters = { new() { Value = s.TenantId } } };
            (await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(Ct))).SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
        }
    }

    [Fact]
    public async Task Kopia_zapasowa_przenosi_faktury_i_powiazania()
    {
        var s = await FirmaAsync();
        var zakup = Dodaj(s, "K/1");
        Dodaj(s, "K/2");
        await PobierzAsync(s);
        await BodyAsync(await ImportujAsync(s, Id((await FakturyAsync(s, "&fraza=K%2F1")).ShouldHaveSingleItem())));
        const string haslo = "bardzo-dlugie-haslo-testowe-1";
        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo }, s.Token), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Token);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Token, "Docelowa");
        using var form = new MultipartFormDataContent { { new StringContent(haslo), "haslo" }, { new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(Ct)), "plik", "kopia.mkbk" } };
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());
        var odtworzone = (await s.Api.GetJsonAsync(Zakupy, docelowy)).GetProperty("items").EnumerateArray().ToList();
        odtworzone.Count.ShouldBe(2);
        var f = odtworzone.Single(x => Tekst(x, "status") == "Zaimportowana");
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"/api/v1/zakupy/{f.GetProperty("dokumentId").GetGuid()}", docelowy)).ShouldBe(HttpStatusCode.OK);
        using var xml = await s.Api.SendAsync(HttpMethod.Get, $"{Zakupy}/{Id(f)}/xml", null, docelowy);
        (await xml.Content.ReadAsByteArrayAsync(Ct)).ShouldBe(zakup.Plik);
    }
}

/// <summary>Zapora: osobne wyłączniki wysyłki i pobierania, wspólna lista środowisk.</summary>
public sealed class KsefZaporaTests
{
    [Theory]
    [InlineData(false, false, "auth/challenge", false)]
    [InlineData(false, false, "invoices/query/metadata?pageSize=10", false)]
    [InlineData(false, true, "invoices/ksef/x", true)]
    [InlineData(false, true, "auth/challenge", true)]
    [InlineData(false, true, "sessions/online", false)]
    [InlineData(true, false, "sessions/online", true)]
    [InlineData(true, false, "invoices/query/metadata", false)]
    [InlineData(true, true, "tokens", false)]
    public void Sciezka_wymaga_swojego_wylacznika(bool wysylka, bool pobieranie, string sciezka, bool oczekiwane) =>
        ZaporaKsef.Dozwolone(new KsefOptions { WysylkaWlaczona = wysylka, PobieranieWlaczone = pobieranie }, sciezka).ShouldBe(oczekiwane);

    [Theory]
    [InlineData("Ksef:Pobieranie:RozmiarStrony", "500")]
    [InlineData("Ksef:Pobieranie:OknoDni", "101")]
    [InlineData("Ksef:Pobieranie:OdstepReczny", "00:00:10")]
    public void Limity_spoza_dokumentacji_nie_przechodza(string klucz, string wartosc)
    {
        var services = new ServiceCollection();
        new KsefModule().AddServices(services, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [klucz] = wartosc }).Build());
        using var sp = services.BuildServiceProvider();
        Should.Throw<Microsoft.Extensions.Options.OptionsValidationException>(() => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<KsefOptions>>().Value);
    }
}

/// <summary>Domyślna konfiguracja i przestawienie na środowisko, którego operator nie dopuścił.</summary>
public sealed class KsefPobieranieWylaczoneTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Domyslnie_nic_nie_wychodzi()
    {
        var api = new AuthApi(factory);
        var (_, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        (await api.GetJsonAsync("/api/v1/ksef/zakupy/import", token)).GetProperty("data").GetProperty("wlaczone").GetBoolean().ShouldBeFalse();
        using var r = await api.PostAsync("/api/v1/ksef/zakupy/import/uruchom", null, token);
        r.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("ksef.pobieranie_wylaczone");
        (await factory.Services.CreateScope().ServiceProvider.GetRequiredService<KsefZakupyJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        factory.Services.GetRequiredService<SerwerAtrapyKsef>().Zadania.ShouldBeEmpty();
    }
}
