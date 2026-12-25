using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Ksef;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.Jobs;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Ksef;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Symulator KSeF z awariami wstrzykiwanymi przed albo po obsłużeniu żądania. Nic nie wychodzi do sieci.</summary>
public sealed class SiecKsef(SerwerAtrapyKsef serwer) : DelegatingHandler(new AtrapaKsefHandler(serwer))
{
    /// <summary>Odpowiedź zamiast serwera; <c>null</c> — żądanie idzie do serwera.</summary>
    public Func<HttpRequestMessage, HttpResponseMessage?>? Przed { get; set; }

    /// <summary>Po obsłużeniu przez serwer: może rzucić wyjątek (odpowiedź ginie).</summary>
    public Action<HttpRequestMessage>? Po { get; set; }

    public byte[]? OstatniXades { get; private set; }

    public static bool Faktura(HttpRequestMessage r) => r.Method == HttpMethod.Post && r.RequestUri!.AbsolutePath.EndsWith("/invoices", StringComparison.Ordinal);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri!.AbsolutePath.EndsWith("xades-signature", StringComparison.Ordinal))
        {
            OstatniXades = await request.Content!.ReadAsByteArrayAsync(cancellationToken);
        }

        if (Przed?.Invoke(request) is { } zamiast)
        {
            return zamiast;
        }

        var odpowiedz = await base.SendAsync(request, cancellationToken);
        Po?.Invoke(request);
        return odpowiedz;
    }
}

public class KsefFactory : ApiFactory
{
    public SerwerAtrapyKsef Serwer => Services.GetRequiredService<SerwerAtrapyKsef>();

    private SiecKsef? _siec;

    /// <summary>Handler powstaje przy pierwszym kliencie „ksef”; test uruchomiony jako pierwszy tworzy go tutaj.</summary>
    public SiecKsef Siec
    {
        get
        {
            _ = _siec is null ? Services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler("ksef") : null;
            return _siec!;
        }

        private set => _siec = value;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, c) => c.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Ksef:WysylkaWlaczona"] = "true", ["Ksef:Produkcja:Dozwolone"] = "true", ["Ksef:MaksProb"] = "4", ["Identity:AccessTokenLifetime"] = "30.00:00:00",
            ["Ksef:Test:AdresApi"] = "https://ksef-test.invalid/v2/", ["Ksef:Produkcja:AdresApi"] = "https://ksef.invalid/v2/",
        }));
        builder.ConfigureTestServices(s => s.AddHttpClient("ksef").SetHandlerLifetime(Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(sp => Siec = new SiecKsef(sp.GetRequiredService<SerwerAtrapyKsef>())));
    }
}

/// <summary>Firma z połączeniem do symulatora, faktury i przebiegi zadania — wspólne dla testów KSeF.</summary>
public abstract class KsefScenariusze(KsefFactory factory)
{
    protected KsefFactory Fabryka { get; } = factory;

    protected const string Polaczenie = "/api/v1/ksef/polaczenie";
    protected const string Wysylki = "/api/v1/ksef/wysylki";
    protected const string Faktury = "/api/v1/faktury";
    protected const string Token = "20261220-EC-TAJNYTOKENKSEF|nip-5260250274|0123456789abcdef";
    protected static readonly string[] TypyFv = ["FV"];
    protected static readonly string[] TypyKorekt = ["FVK"];
    private static int _nip;

    protected sealed record Firma(AuthApi Api, string Token, string Podglad, string Obcy, Guid TenantId, Guid Kontrahent, string Nip);

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(Ct);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    protected static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) => (await BodyAsync(r, expected)).GetProperty("code").GetString().ShouldBe(kod);

    protected static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    protected static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    /// <summary>Każda firma ma inny NIP — symulator, jak KSeF, rozpoznaje duplikaty po NIP i numerze.</summary>
    protected static string NowyNip()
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

    protected async Task<Firma> FirmaAsync(string? srodowisko = "Test")
    {
        var poczatek = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
        if (Fabryka.TimeProvider.GetUtcNow() < poczatek)
        {
            Fabryka.TimeProvider.SetUtcNow(poczatek);
        }

        var api = new AuthApi(Fabryka);
        var nip = NowyNip();
        var (tenantId, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var (_, podglad, _) = await api.AddMemberAsync(Fabryka, token, tenantId, "Viewer");
        var (_, obcy) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip, nazwaPelna = "ACME", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, token));
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, token), HttpStatusCode.Created));
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, token), HttpStatusCode.Created);
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "KOR", nazwa = "Korekty", typyDokumentow = TypyKorekt, wzorzec = "KOR/{NR}/{RRRR}", reset = "roczny" }, token), HttpStatusCode.Created);
        var s = new Firma(api, token, podglad, obcy, tenantId, kontrahent, nip);
        if (srodowisko is not null)
        {
            await BodyAsync(await PolaczAsync(s, new { srodowisko, metoda = "Token", token = Token }));
        }

        return s;
    }

    protected static Task<HttpResponseMessage> PolaczAsync(Firma s, object dane) => s.Api.SendAsync(HttpMethod.Put, Polaczenie, dane, s.Token);

    protected async Task<Guid> FakturaAsync(Firma s, string? data = null)
    {
        var dzis = data ?? DateOnly.FromDateTime(Fabryka.TimeProvider.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var id = Id(await BodyAsync(await s.Api.PostAsync(Faktury, new
        {
            dataWystawienia = dzis, dataSprzedazy = dzis, kontrahentId = s.Kontrahent,
            pozycje = new object[] { new { nazwa = "Usługa", jednostka = "szt", ilosc = "2", cenaJednostkowa = "100", stawkaVat = "23" } },
        }, s.Token), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wystaw", null, s.Token));
        return id;
    }

    protected static async Task<Guid> ZlecAsync(Firma s, Guid faktura) => Id(await BodyAsync(await s.Api.PostAsync($"{Faktury}/{faktura}/ksef/wyslij", null, s.Token)));

    protected static async Task<JsonElement> StanAsync(Firma s, Guid wysylka) => (await s.Api.GetJsonAsync($"{Wysylki}/{wysylka}", s.Token)).GetProperty("data");

    protected async Task PrzebiegAsync(TimeSpan? po = null)
    {
        Fabryka.TimeProvider.Advance(po ?? TimeSpan.FromSeconds(10));
        await Fabryka.Services.CreateScope().ServiceProvider.GetRequiredService<KsefJobRunner>().RunOnceAsync(Ct);
    }

    /// <summary>Połączenie właściciela bazy w kontekście firmy — RLS obowiązuje także właściciela.</summary>
    protected async Task<NpgsqlConnection> BazaAsync(Firma s)
    {
        var db = new NpgsqlConnection(Fabryka.OwnerConnectionString);
        await db.OpenAsync(Ct);
        await using var cmd = new NpgsqlCommand("SELECT set_config('app.current_tenant', $1, false)", db) { Parameters = { new() { Value = s.TenantId.ToString() } } };
        await cmd.ExecuteNonQueryAsync(Ct);
        return db;
    }

    /// <summary>Przesłanie faktury tej firmy — w bazie testów czekają też wysyłki innych firm, a kolejność testów nie jest stała.</summary>
    protected bool FakturaFirmy(HttpRequestMessage r, Firma s) => SiecKsef.Faktura(r) && Fabryka.Serwer.Sesje.TryGetValue(r.RequestUri!.Segments[^2].Trim('/'), out var sesja) && sesja.Nip == s.Nip;

    protected static HttpResponseMessage Stan(HttpStatusCode kod, string tresc = "") => new(kod) { Content = new StringContent(tresc, Encoding.UTF8, "application/problem+json") };
}

/// <summary>Etap 06b (ADR-094): połączenie, wysyłka, stany, awarie bez podwójnej wysyłki, UPO, wizualizacja, VAT, kopia zapasowa.</summary>
public sealed class KsefWysylkaTests(KsefFactory factory) : KsefScenariusze(factory), IClassFixture<KsefFactory>
{
    [Fact]
    public async Task Pelny_przeplyw_numer_upo_pdf_i_archiwum()
    {
        var s = await FirmaAsync(srodowisko: null);
        var dzien = Fabryka.TimeProvider.GetUtcNow().ToString("dd-MM-yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var id = await FakturaAsync(s);
        await KodAsync(await s.Api.PostAsync($"{Faktury}/{id}/ksef/wyslij", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.brak_polaczenia");

        var polaczenie = await BodyAsync(await PolaczAsync(s, new { srodowisko = "Test", metoda = "Token", token = Token }));
        (Tekst(polaczenie, "status"), Tekst(polaczenie, "nip")).ShouldBe(("Nowe", s.Nip));
        polaczenie.ToString().ShouldNotContain("TAJNYTOKEN");
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token)), "status").ShouldBe("Dziala");

        var wysylka = await ZlecAsync(s, id);
        await KodAsync(await s.Api.PostAsync($"{Faktury}/{id}/ksef/wyslij", null, s.Token), HttpStatusCode.Conflict, "ksef.juz_zlecona");
        await PrzebiegAsync();
        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przetwarzana");
        await PrzebiegAsync();
        var stan = await StanAsync(s, wysylka);
        (Tekst(stan, "status"), stan.GetProperty("maUpo").GetBoolean()).ShouldBe(("Przyjeta", true));
        var numer = Tekst(stan, "numerKsef")!;
        numer.ShouldStartWith(s.Nip);
        await KodAsync(await s.Api.PostAsync($"{Faktury}/{id}/ksef/wyslij", null, s.Token), HttpStatusCode.Conflict, "ksef.juz_przyjeta");
        var lista = await s.Api.GetJsonAsync($"{Wysylki}?status=Przyjeta&fakturaId={id}", s.Podglad);
        lista.GetProperty("items").EnumerateArray().Select(Id).ShouldBe([wysylka]);

        async Task<byte[]> PlikAsync(string url)
        {
            using var r = await s.Api.SendAsync(HttpMethod.Get, url, null, s.Podglad);
            r.StatusCode.ShouldBe(HttpStatusCode.OK, await r.Content.ReadAsStringAsync(Ct));
            return await r.Content.ReadAsByteArrayAsync(Ct);
        }

        // Archiwum to dokładnie wysłane bajty — także po zmianie danych firmy.
        var xml = await PlikAsync($"{Wysylki}/{wysylka}/xml");
        (await s.Api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874", nazwaBanku = "Bank", waluta = "PLN", domyslny = true, rachunekVat = false }, s.Token)).Dispose();
        (await PlikAsync($"{Faktury}/{id}/ksef/xml")).ShouldBe(xml);
        var skrot = SHA256.HashData(xml);
        Fabryka.Serwer.Sesje.Values.SelectMany(x => x.Faktury).Single(f => f.NumerKsef == numer).Skrot.ShouldBe(Convert.ToBase64String(skrot));
        Tekst(stan, "adresWeryfikacji").ShouldBe($"https://qr-test.ksef.mf.gov.pl/invoice/{s.Nip}/{dzien}/{System.Buffers.Text.Base64Url.EncodeToString(skrot)}");
        Encoding.UTF8.GetString(await PlikAsync($"{Wysylki}/{wysylka}/upo")).ShouldContain(numer);
        Encoding.ASCII.GetString(await PlikAsync($"{Faktury}/{id}/wizualizacja-ksef"), 0, 5).ShouldBe("%PDF-");

        await PrzebiegAsync(TimeSpan.FromMinutes(2));
        (await s.Api.GetJsonAsync("/api/v1/ksef/sesje", s.Podglad)).EnumerateArray().Select(x => Tekst(x, "status")).ShouldBe(["Przetworzona"]);

        // Poświadczenie: zaszyfrowane w bazie, nieobecne w logach i odpowiedziach.
        await using var db = await BazaAsync(s);
        await using var cmd = new NpgsqlCommand("SELECT poswiadczenie_zaszyfrowane || coalesce((SELECT string_agg(a::text, ' ') FROM audit_entries a), '') FROM ksef_polaczenia WHERE tenant_id = $1", db)
        {
            Parameters = { new() { Value = s.TenantId } },
        };
        var zapisane = (string)(await cmd.ExecuteScalarAsync(Ct))!;
        zapisane.Length.ShouldBeGreaterThan(100);
        zapisane.ShouldNotContain("TAJNYTOKEN");
        Fabryka.LogSink.Texts.ShouldAllBe(t => !t.Contains("TAJNYTOKEN") && !t.Contains("dostep-"));
    }

    [Fact]
    public async Task Authz_obca_firma_i_walidacja()
    {
        var s = await FirmaAsync();
        var id = await FakturaAsync(s);
        var wysylka = await ZlecAsync(s, id);
        (HttpMethod, string, object?)[] zapisy =
        [
            (HttpMethod.Put, Polaczenie, new { srodowisko = "Test", metoda = "Token", token = Token }), (HttpMethod.Delete, Polaczenie, null), (HttpMethod.Post, $"{Polaczenie}/test", null),
            (HttpMethod.Post, $"{Faktury}/{id}/ksef/wyslij", null), (HttpMethod.Post, "/api/v1/ksef/wyslij-oczekujace", new { od = "2026-12-01", @do = "2026-12-31" }),
            (HttpMethod.Post, $"{Wysylki}/{wysylka}/ponow", null),
        ];
        foreach (var (metoda, url, body) in zapisy)
        {
            (await s.Api.StatusOfAsync(metoda, url, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(metoda, url, s.Podglad, body)).ShouldBe(HttpStatusCode.Forbidden, url);
        }

        foreach (var url in new[] { $"{Wysylki}/{wysylka}", $"{Wysylki}/{wysylka}/xml", $"{Wysylki}/{wysylka}/upo", $"{Faktury}/{id}/wizualizacja-ksef" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Obcy)).ShouldBe(HttpStatusCode.NotFound, url);
        }

        foreach (var url in new[] { Polaczenie, Wysylki, "/api/v1/ksef/sesje", "/api/v1/ksef/metadane" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.GetJsonAsync(url, s.Obcy)).ToString().ShouldNotContain(wysylka.ToString());
        }

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Faktury}/{id}/ksef/wyslij", s.Obcy)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Wysylki}/{wysylka}/ponow", s.Obcy)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Wysylki}?status=xyz", s.Token)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, "/api/v1/ksef/wyslij-oczekujace", s.Token, new { od = "2026-12-31", @do = "2026-12-01" })).ShouldBe(HttpStatusCode.BadRequest);
        foreach (var zle in new object[]
        {
            new { srodowisko = "Inne", metoda = "Token", token = Token }, new { srodowisko = "Test", metoda = "Certyfikat" }, new { srodowisko = "Test", metoda = "Token", token = "ą b" },
            new { srodowisko = "Test", metoda = "Certyfikat", certyfikat = "AAAA", haslo = "x" }, new { srodowisko = "Test", metoda = "Certyfikat", certyfikat = "%%%" },
        })
        {
            using var r = await PolaczAsync(s, zle);
            r.StatusCode.ShouldBe(HttpStatusCode.BadRequest, zle.ToString());
        }

        // Zmiana środowiska i usunięcie połączenia czekają na koniec wysyłek; akcja na karcie wg stanu.
        await KodAsync(await PolaczAsync(s, new { srodowisko = "Produkcja", metoda = "Token", token = Token }), HttpStatusCode.Conflict, "ksef.wysylki_w_toku");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, Polaczenie, null, s.Token), HttpStatusCode.Conflict, "ksef.wysylki_w_toku");
        await KodAsync(await s.Api.PostAsync($"{Wysylki}/{wysylka}/ponow", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.ponowienie_niedozwolone");
        await PrzebiegAsync();
        await PrzebiegAsync();
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Delete, Polaczenie, null, s.Token), HttpStatusCode.NoContent);
        (await s.Api.GetJsonAsync(Polaczenie, s.Podglad)).GetProperty("data").GetProperty("skonfigurowane").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Rownoczesne_zlecenia_daja_jedna_wysylke()
    {
        var s = await FirmaAsync();
        var id = await FakturaAsync(s);
        var wyniki = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.Api.StatusOfAsync(HttpMethod.Post, $"{Faktury}/{id}/ksef/wyslij", s.Token)));
        wyniki.Count(w => w == HttpStatusCode.OK).ShouldBe(1);
        wyniki.Count(w => w == HttpStatusCode.Conflict).ShouldBe(4);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Brak_odpowiedzi_najpierw_sprawdza_sesje_i_nie_dubluje(bool dotarla)
    {
        var s = await FirmaAsync();
        var wysylka = await ZlecAsync(s, await FakturaAsync(s));
        await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token));
        var raz = true;
        void Awaria(HttpRequestMessage r)
        {
            if (raz && FakturaFirmy(r, s))
            {
                raz = false;
                throw new HttpRequestException("zerwane połączenie");
            }
        }

        if (dotarla)
        {
            Fabryka.Siec.Po = Awaria;
        }
        else
        {
            Fabryka.Siec.Przed = r =>
            {
                Awaria(r);
                return null;
            };
        }

        try
        {
            await PrzebiegAsync();
            Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przesylana");
            for (var i = 0; i < 4; i++)
            {
                await PrzebiegAsync(TimeSpan.FromMinutes(3));
            }
        }
        finally
        {
            (Fabryka.Siec.Po, Fabryka.Siec.Przed) = (null, null);
        }

        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przyjeta");
        Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).Sum(x => x.Faktury.Count).ShouldBe(1);
    }

    [Fact]
    public async Task Przerwanie_programu_w_trakcie_wysylki_nie_dubluje()
    {
        var s = await FirmaAsync();
        var wysylka = await ZlecAsync(s, await FakturaAsync(s));
        await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token));
        Fabryka.Siec.Po = r =>
        {
            if (SiecKsef.Faktura(r))
            {
                // Nie jest błędem sieci — zatrzymuje przebieg jak zabicie procesu, zanim zapisze wynik.
                throw new InvalidOperationException("koniec procesu");
            }
        };
        await PrzebiegAsync();
        Fabryka.Siec.Po = null;
        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przesylana");
        await PrzebiegAsync(TimeSpan.FromMinutes(3));
        await PrzebiegAsync();
        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przyjeta");
        Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).Sum(x => x.Faktury.Count).ShouldBe(1);
    }

    [Fact]
    public async Task Odrzucenie_konczy_wysylke_powiadamia_i_pozwala_wyslac_od_nowa()
    {
        var s = await FirmaAsync();
        var id = await FakturaAsync(s);
        var wysylka = await ZlecAsync(s, id);
        Fabryka.Serwer.KodFaktury = _ => 450;
        await PrzebiegAsync();
        await PrzebiegAsync();
        Fabryka.Serwer.KodFaktury = null;
        var stan = await StanAsync(s, wysylka);
        (Tekst(stan, "status"), stan.GetProperty("kodBledu").GetInt32(), stan.GetProperty("nastepnaProbaO").ValueKind).ShouldBe(("Odrzucona", 450, JsonValueKind.Null));
        int Przeslane() => Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).Sum(x => x.Faktury.Count);
        Przeslane().ShouldBe(1);
        await PrzebiegAsync(TimeSpan.FromDays(1));
        Przeslane().ShouldBe(1);
        await Fabryka.DrainOutboxAsync();
        (await s.Api.GetJsonAsync("/api/v1/powiadomienia", s.Token)).ToString().ShouldContain("KSeF odrzuci");
        var druga = await ZlecAsync(s, id);
        druga.ShouldNotBe(wysylka);
        await PrzebiegAsync();
        await PrzebiegAsync();
        Tekst(await StanAsync(s, druga), "status").ShouldBe("Przyjeta");
    }

    [Fact]
    public async Task Limit_zadan_odklada_a_ciagle_bledy_wstrzymuja_do_decyzji_czlowieka()
    {
        var s = await FirmaAsync();
        var wysylka = await ZlecAsync(s, await FakturaAsync(s));
        await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token));
        try
        {
            Fabryka.Siec.Przed = r =>
            {
                if (!SiecKsef.Faktura(r))
                {
                    return null;
                }

                var odp = Stan(HttpStatusCode.TooManyRequests);
                odp.Headers.RetryAfter = new(TimeSpan.FromMinutes(7));
                return odp;
            };
            await PrzebiegAsync();
            var stan = await StanAsync(s, wysylka);
            (Tekst(stan, "status"), stan.GetProperty("proby").GetInt32()).ShouldBe(("Oczekuje", 0));
            (stan.GetProperty("nastepnaProbaO").GetDateTimeOffset() - Fabryka.TimeProvider.GetUtcNow()).ShouldBe(TimeSpan.FromMinutes(7), TimeSpan.FromSeconds(1));

            Fabryka.Siec.Przed = r => r.RequestUri!.AbsolutePath.EndsWith("sessions/online", StringComparison.Ordinal) ? Stan(HttpStatusCode.InternalServerError) : null;
            for (var i = 0; i < 4; i++)
            {
                await PrzebiegAsync(TimeSpan.FromHours(2));
            }
        }
        finally
        {
            Fabryka.Siec.Przed = null;
        }

        var wstrzymana = await StanAsync(s, wysylka);
        (Tekst(wstrzymana, "status"), wstrzymana.GetProperty("moznaPonowic").GetBoolean()).ShouldBe(("Wstrzymana", true));
        await PrzebiegAsync(TimeSpan.FromDays(1));
        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Wstrzymana");
        await BodyAsync(await s.Api.PostAsync($"{Wysylki}/{wysylka}/ponow", null, s.Token));
        await PrzebiegAsync();
        await PrzebiegAsync();
        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przyjeta");
    }

    [Fact]
    public async Task Duplikat_wlasnego_pliku_przejmuje_numer_a_obcy_plik_odrzuca()
    {
        var s = await FirmaAsync();
        var wysylka = await ZlecAsync(s, await FakturaAsync(s));
        await PrzebiegAsync();

        // KSeF przyjął fakturę, ale chwilowo podał błąd przetwarzania: ponowne przesłanie kończy się kodem 440.
        var pierwsza = Fabryka.Serwer.Sesje.Values.Single(x => x.Nip == s.Nip).Faktury.Single();
        pierwsza.Kod = 500;
        await PrzebiegAsync();
        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Oczekuje");
        pierwsza.Kod = 200;
        await PrzebiegAsync(TimeSpan.FromMinutes(3));
        await PrzebiegAsync();
        await PrzebiegAsync();
        var stan = await StanAsync(s, wysylka);
        (Tekst(stan, "status"), Tekst(stan, "numerKsef"), stan.GetProperty("maUpo").GetBoolean()).ShouldBe(("Przyjeta", pierwsza.NumerKsef, true));

        // Ten sam numer z inną treścią (np. po odtworzeniu programu) — decyzja człowieka.
        var druga = await FakturaAsync(s);
        var sesja = Fabryka.Serwer.Sesje.First(x => x.Value.Nip == s.Nip).Value;
        sesja.Faktury.Add(new FakturaAtrapy("OBCA", "inny-skrot", s.Nip, "FV/2/2026", $"{s.Nip}|VAT|FV/2/2026") { NumerKsef = pierwsza.NumerKsef });
        var w2 = await ZlecAsync(s, druga);
        await PrzebiegAsync();
        await PrzebiegAsync();
        var odrzucona = await StanAsync(s, w2);
        (Tekst(odrzucona, "status"), odrzucona.GetProperty("kodBledu").GetInt32()).ShouldBe(("Odrzucona", 440));
    }

    [Fact]
    public async Task Bledne_poswiadczenie_nie_zuzywa_prob_i_oznacza_polaczenie()
    {
        var s = await FirmaAsync();
        var wysylka = await ZlecAsync(s, await FakturaAsync(s));
        Fabryka.Serwer.OczekiwanyToken = "inny";
        await PrzebiegAsync();
        Fabryka.Serwer.OczekiwanyToken = null;
        var stan = await StanAsync(s, wysylka);
        (Tekst(stan, "status"), stan.GetProperty("proby").GetInt32()).ShouldBe(("Oczekuje", 0));
        var p = (await s.Api.GetJsonAsync(Polaczenie, s.Token)).GetProperty("data");
        (Tekst(p, "status"), Tekst(p, "opisBledu")).ShouldBe(("Blad", "Nieprawidłowy token."));
    }

    [Theory]
    [InlineData("rsa-p12")]
    [InlineData("ec-para")]
    public async Task Certyfikat_podpis_xades(string rodzaj)
    {
        var s = await FirmaAsync(srodowisko: null);
        var teraz = Fabryka.TimeProvider.GetUtcNow();
        using var rsa = RSA.Create(2048);
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var zadanie = rodzaj == "rsa-p12"
            ? new CertificateRequest("CN=Jan Kowalski, C=PL", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1) : new CertificateRequest("CN=Jan Kowalski, C=PL", ec, HashAlgorithmName.SHA256);
        using var cert = zadanie.CreateSelfSigned(teraz.AddDays(-1), teraz.AddYears(1));
        const string haslo = "haslo-do-klucza-1";
        object dane = rodzaj == "rsa-p12"
            ? new { srodowisko = "Test", metoda = "Certyfikat", certyfikat = Convert.ToBase64String(cert.Export(X509ContentType.Pkcs12, haslo)), haslo }
            : new
            {
                srodowisko = "Test", metoda = "Certyfikat", certyfikat = Convert.ToBase64String(Encoding.ASCII.GetBytes(cert.ExportCertificatePem())), haslo,
                klucz = Convert.ToBase64String(Encoding.ASCII.GetBytes(ec.ExportEncryptedPkcs8PrivateKeyPem(haslo, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000)))),
            };
        Tekst(await BodyAsync(await PolaczAsync(s, dane)), "podmiot")!.ShouldContain("Jan Kowalski");
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token)), "status").ShouldBe("Dziala");

        // Niezależna weryfikacja klasą .NET: skróty obu referencji, a dla RSA także podpis.
        var doc = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        doc.Load(new MemoryStream(Fabryka.Siec.OstatniXades!));
        var podpis = new SprawdzanyXml(doc);
        podpis.LoadXml((XmlElement)doc.GetElementsByTagName("Signature", SignedXml.XmlDsigNamespaceUrl)[0]!);
        podpis.SignedInfo!.References.Count.ShouldBe(2);
        if (rodzaj == "rsa-p12")
        {
            podpis.CheckSignature(cert, verifySignatureOnly: true).ShouldBeTrue();
        }
        else
        {
            podpis.SignedInfo.SignatureMethod.ShouldBe("http://www.w3.org/2001/04/xmldsig-more#ecdsa-sha256");
        }
    }

    /// <summary>Id właściwości XAdES leży wewnątrz podpisu — domyślne wyszukiwanie go nie widzi, dopóki podpis nie jest w dokumencie.</summary>
    private sealed class SprawdzanyXml(XmlDocument doc) : SignedXml(doc)
    {
        public override XmlElement? GetIdElement(XmlDocument? document, string idValue) => (XmlElement?)document?.SelectSingleNode($"//*[@Id='{idValue}']");
    }

    [Fact]
    public async Task Produkcja_nadaje_numer_w_vat_i_odblokowuje_korekte_zmniejszajaca()
    {
        var s = await FirmaAsync("Produkcja");
        (await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, s.Token)).IsSuccessStatusCode.ShouldBeTrue();
        (await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/okres-vat", new { odDnia = "2026-01-01", wartosc = "Miesieczny" }, s.Token)).IsSuccessStatusCode.ShouldBeTrue();
        var id = await FakturaAsync(s);
        await Fabryka.DrainOutboxAsync();
        var korekta = Id(await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/korekty", null, s.Token), HttpStatusCode.Created));
        var dzis = DateOnly.FromDateTime(Fabryka.TimeProvider.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Faktury}/{korekta}", new
        {
            dataWystawienia = dzis, dataSprzedazy = dzis, kontrahentId = s.Kontrahent, przyczynaKorektyKod = "zwrot_towaru",
            pozycje = new object[] { new { nazwa = "Usługa", jednostka = "szt", ilosc = "1", cenaJednostkowa = "100", stawkaVat = "23" } },
        }, s.Token));
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{korekta}/wystaw", null, s.Token));

        var pierwotna = await ZlecAsync(s, id);
        await KodAsync(await s.Api.PostAsync($"{Faktury}/{korekta}/ksef/wyslij", null, s.Token), HttpStatusCode.UnprocessableEntity, "ksef.odwolanie_bez_numeru");
        await PrzebiegAsync();
        await PrzebiegAsync();
        var numer = Tekst(await StanAsync(s, pierwotna), "numerKsef")!;
        await Fabryka.DrainOutboxAsync();

        async Task<Dictionary<string, JsonElement>> ZapisyAsync() => (await s.Api.GetJsonAsync("/api/v1/vat/zapisy?limit=50", s.Token)).GetProperty("items").EnumerateArray()
            .ToDictionary(z => Tekst(z, "numer")!, z => z);

        var zapisy = await ZapisyAsync();
        Tekst(zapisy["FV/1/2026"], "numerKsef").ShouldBe(numer);
        Tekst(zapisy["KOR/1/2026"], "status").ShouldBe("Oczekujacy");

        var wk = await ZlecAsync(s, korekta);
        using (var xml = await s.Api.SendAsync(HttpMethod.Get, $"{Wysylki}/{wk}/xml", null, s.Token))
        {
            (await xml.Content.ReadAsStringAsync(Ct)).ShouldContain($"<NrKSeFFaKorygowanej>{numer}</NrKSeFFaKorygowanej>");
        }

        await PrzebiegAsync();
        await PrzebiegAsync();
        await Fabryka.DrainOutboxAsync();
        zapisy = await ZapisyAsync();
        Tekst(zapisy["KOR/1/2026"], "status").ShouldNotBe("Oczekujacy");
        Tekst(zapisy["KOR/1/2026"], "numerKsef").ShouldStartWith(s.Nip);
    }

    [Fact]
    public async Task Zbiorcza_wysylka_i_kopia_zapasowa()
    {
        var s = await FirmaAsync();
        var pierwsza = await FakturaAsync(s);
        await FakturaAsync(s);
        await ZlecAsync(s, pierwsza);
        var dzis = DateOnly.FromDateTime(Fabryka.TimeProvider.GetUtcNow().UtcDateTime);
        var wynik = await BodyAsync(await s.Api.PostAsync("/api/v1/ksef/wyslij-oczekujace", new { od = dzis.AddDays(-5), @do = dzis }, s.Token));
        (wynik.GetProperty("zlecone").GetInt32(), wynik.GetProperty("pominiete").GetArrayLength(), wynik.GetProperty("wiecej").GetBoolean()).ShouldBe((1, 0, false));
        await PrzebiegAsync();
        await PrzebiegAsync();
        Fabryka.Serwer.Sesje.Values.Where(x => x.Nip == s.Nip).Select(x => x.Faktury.Count).ShouldBe([2]);

        const string haslo = "bardzo-dlugie-haslo-testowe-1";
        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo }, s.Token), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Token);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Token, "Docelowa");
        using var form = new MultipartFormDataContent { { new StringContent(haslo), "haslo" }, { new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(Ct)), "plik", "kopia.mkbk" } };
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await Fabryka.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(Ct);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());
        var odtworzone = (await s.Api.GetJsonAsync(Wysylki, docelowy)).GetProperty("items").EnumerateArray().ToList();
        odtworzone.Select(w => (Tekst(w, "status"), w.GetProperty("maUpo").GetBoolean())).ShouldBe([("Przyjeta", true), ("Przyjeta", true)]);
        using var upo = await s.Api.SendAsync(HttpMethod.Get, $"{Wysylki}/{Id(odtworzone[0])}/upo", null, docelowy);
        (await upo.Content.ReadAsStringAsync(Ct)).ShouldContain(Tekst(odtworzone[0], "numerKsef")!);
        (await s.Api.GetJsonAsync(Polaczenie, docelowy)).GetProperty("data").GetProperty("skonfigurowane").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Bledy_ksef_w_obu_formatach_i_rotacja_klucza_publicznego()
    {
        var s = await FirmaAsync();
        var odrzucona = await ZlecAsync(s, await FakturaAsync(s));
        await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token));
        try
        {
            // problem+json (KSeF 2.0): błąd treści faktury.
            Fabryka.Siec.Przed = r => SiecKsef.Faktura(r)
                ? Stan(HttpStatusCode.BadRequest, """{"title":"Bad Request","status":400,"detail":"x","errors":[{"code":21405,"description":"Błąd walidacji dokumentu wejściowego.","details":["Pole P_1"]}]}""")
                : null;
            await PrzebiegAsync();
            var stan = await StanAsync(s, odrzucona);
            (Tekst(stan, "status"), stan.GetProperty("kodBledu").GetInt32(), Tekst(stan, "blad")).ShouldBe(("Odrzucona", 21405, "Błąd walidacji dokumentu wejściowego. Pole P_1"));

            // Starszy format: sesja już zamknięta — ta sama faktura idzie w nowej sesji. Pierwsze otwarcie trafia na wymieniony klucz publiczny.
            var druga = await ZlecAsync(s, await FakturaAsync(s));
            var (sesja, klucz) = (true, true);
            Fabryka.Siec.Przed = r =>
            {
                if (sesja && SiecKsef.Faktura(r))
                {
                    sesja = false;
                    return Stan(HttpStatusCode.BadRequest, """{"exception":{"exceptionDetailList":[{"exceptionCode":21180,"exceptionDescription":"Status sesji uniemożliwia wykonanie operacji."}]}}""");
                }

                if (!sesja && klucz && r.RequestUri!.AbsolutePath.EndsWith("sessions/online", StringComparison.Ordinal))
                {
                    klucz = false;
                    return Stan(HttpStatusCode.BadRequest, """{"errors":[{"code":21470,"description":"Nieznany identyfikator klucza publicznego."}]}""");
                }

                return null;
            };
            await PrzebiegAsync();
            Tekst(await StanAsync(s, druga), "status").ShouldBe("Oczekuje");
            await PrzebiegAsync(TimeSpan.FromMinutes(5));
            await PrzebiegAsync();
            Tekst(await StanAsync(s, druga), "status").ShouldBe("Przyjeta");
            klucz.ShouldBeFalse();
        }
        finally
        {
            Fabryka.Siec.Przed = null;
        }
    }

    [Fact]
    public async Task Rotacja_klucza_firmy_i_odswiezenie_tokena_dostepu()
    {
        var s = await FirmaAsync();
        await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token));
        int Odswiezenia() => Fabryka.Serwer.Zadania.Count(z => z.EndsWith("auth/token/refresh", StringComparison.Ordinal));
        var przed = Odswiezenia();
        Fabryka.TimeProvider.Advance(TimeSpan.FromMinutes(20));
        var wysylka = await ZlecAsync(s, await FakturaAsync(s));
        await PrzebiegAsync();
        await PrzebiegAsync();
        Tekst(await StanAsync(s, wysylka), "status").ShouldBe("Przyjeta");
        Odswiezenia().ShouldBeGreaterThan(przed);

        async Task<string> SzyfrogramAsync()
        {
            await using var db = await BazaAsync(s);
            await using var cmd = new NpgsqlCommand("SELECT poswiadczenie_zaszyfrowane FROM ksef_polaczenia", db);
            return (string)(await cmd.ExecuteScalarAsync(Ct))!;
        }

        var stary = await SzyfrogramAsync();
        var tenant = new TenantId(s.TenantId);
        using (var scope = Fabryka.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IDekRotation>().RotateAsync(tenant, Ct);
            await scope.ServiceProvider.GetRequiredService<ReencryptionRunner>().RunAsync(tenant, 50, Ct);
        }

        (await SzyfrogramAsync()).ShouldNotBe(stary);
        Fabryka.Serwer.OczekiwanyToken = Token;
        try
        {
            Tekst(await BodyAsync(await s.Api.PostAsync($"{Polaczenie}/test", null, s.Token)), "status").ShouldBe("Dziala");
        }
        finally
        {
            Fabryka.Serwer.OczekiwanyToken = null;
        }
    }

    [Fact]
    public async Task Archiwum_i_przyjeta_wysylka_sa_niezmienne_w_bazie()
    {
        var s = await FirmaAsync();
        await ZlecAsync(s, await FakturaAsync(s));
        await PrzebiegAsync();
        await PrzebiegAsync();
        await using var db = await BazaAsync(s);
        foreach (var sql in new[]
        {
            "UPDATE ksef_pliki SET utworzono_o = now() WHERE tenant_id = $1", "DELETE FROM ksef_pliki WHERE tenant_id = $1", "DELETE FROM ksef_wysylki WHERE tenant_id = $1",
            "UPDATE ksef_wysylki SET numer_ksef = 'x' WHERE tenant_id = $1", "UPDATE ksef_wysylki SET skrot = 'x' WHERE tenant_id = $1",
        })
        {
            await using var cmd = new NpgsqlCommand(sql, db) { Parameters = { new() { Value = s.TenantId } } };
            (await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(Ct))).SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege, sql);
        }
    }
}

/// <summary>Symulator nie może działać z produkcją KSeF, a adresy muszą być szyfrowane.</summary>
public sealed class KsefOpcjeTests
{
    [Theory]
    [InlineData("Ksef:Atrapa", "true", "Ksef:Produkcja:Dozwolone", "true")]
    [InlineData("Ksef:Test:AdresApi", "http://api-test.example/v2/", "Ksef:MaksProb", "5")]
    [InlineData("Ksef:MaksProb", "0", "Ksef:MaksNaPrzebieg", "5")]
    public void Niebezpieczna_konfiguracja_nie_uruchamia_ksef(string k1, string w1, string k2, string w2)
    {
        var konfiguracja = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [k1] = w1, [k2] = w2 }).Build();
        var services = new ServiceCollection();
        new KsefModule().AddServices(services, konfiguracja);
        using var sp = services.BuildServiceProvider();
        Should.Throw<Microsoft.Extensions.Options.OptionsValidationException>(() => sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<KsefOptions>>().Value);
    }
}

/// <summary>Domyślna konfiguracja: wysyłka wyłączona.</summary>
public sealed class KsefWylaczonyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Domyslnie_nic_nie_wychodzi()
    {
        var api = new AuthApi(factory);
        var (_, token) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var stan = (await api.GetJsonAsync("/api/v1/ksef/polaczenie", token)).GetProperty("data");
        stan.GetProperty("wlaczona").GetBoolean().ShouldBeFalse();
        stan.GetProperty("dozwoloneSrodowiska").EnumerateArray().Select(x => x.GetString()).ShouldBe(["Test", "Demo"]);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/ksef/polaczenie/test", token)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await factory.Services.CreateScope().ServiceProvider.GetRequiredService<KsefJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
    }
}
