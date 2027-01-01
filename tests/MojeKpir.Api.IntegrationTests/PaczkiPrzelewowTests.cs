using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.Jobs;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 11c (ADR-098): paczki przelewów od przygotowania do rozliczenia, sprawdzenie przed płatnością, step-up, duplikaty, równoległość, kopia.</summary>
public sealed class PaczkiPrzelewowTests(RejestryOnlineFactory factory) : IClassFixture<RejestryOnlineFactory>
{
    private const string Url = "/api/v1/paczki-przelewow";
    private const string RachunekFirmy = "PL61109010140000071219812874";
    private const string RachunekDostawcy = "PL27114020040000300201355387";
    private const string RachunekZus = "PL20600000020260005260250274";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";
    private static readonly DateTimeOffset Start = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private static readonly string[] Przygotowanie = ["przelewy.odczyt", "przelewy.przygotuj"];
    private static int _nip = 5000;

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Kontrahent, Guid Rachunek, string Nip);

    private static string NowyNip()
    {
        int[] wagi = [6, 5, 7, 2, 3, 4, 5, 6, 7];
        while (true)
        {
            var baza = $"5260{Interlocked.Increment(ref _nip):00000}";
            var suma = baza.Select((c, i) => (c - '0') * wagi[i]).Sum() % 11;
            if (suma < 10)
            {
                return baza + suma;
            }
        }
    }

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode kod = HttpStatusCode.OK)
    {
        using (r)
        {
            var tresc = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(kod, tresc);
            return tresc.Length == 0 ? default : JsonDocument.Parse(tresc).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode kod, string blad) => Tekst(await BodyAsync(r, kod), "code").ShouldBe(blad);

    private static string? Tekst(JsonElement e, string pole) => e.TryGetProperty(pole, out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() : null;

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static List<string?> Kody(JsonElement paczka, int pozycja = 0) => [.. paczka.GetProperty("pozycje")[pozycja].GetProperty("wyniki").EnumerateArray().Select(w => Tekst(w, "kod"))];

    private static string? Poziom(JsonElement paczka, string kod) =>
        paczka.GetProperty("pozycje").EnumerateArray().SelectMany(p => p.GetProperty("wyniki").EnumerateArray()).Where(w => Tekst(w, "kod") == kod).Select(w => Tekst(w, "poziom")).FirstOrDefault();

    /// <summary>Firma z dostawcą, którego rachunek dodano <paramref name="dniTemu"/> dni temu (40: nie jest już „nowy”).</summary>
    private async Task<Stan> SetupAsync(int dniTemu = 40)
    {
        if (factory.TimeProvider.GetUtcNow() < Start)
        {
            factory.TimeProvider.SetUtcNow(Start); // zegar atrapy nie cofa się, więc wszystkie testy dzieją się tego samego dnia
        }

        (factory.Rejestry.Blad, factory.Rejestry.Status, factory.Rejestry.Przypisany) = (null, StatusWykazu.Czynny, true);
        var api = new AuthApi(factory);
        var konto = await api.RegisterAndLoginAsync();
        var (tenant, owner) = await api.CreateFirmAsync(konto.AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner));
        await BodyAsync(await api.PostAsync("/api/v1/firma/rachunki", new { iban = RachunekFirmy, domyslny = true }, owner), HttpStatusCode.Created);
        var nip = NowyNip();
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = nip, nazwa = "Dostawca | \"SA\"", kraj = "PL", dostawca = true, odbiorca = false,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        var rachunek = Id(await BodyAsync(await api.PostAsync($"/api/v1/kontrahenci/{kontrahent}/rachunki", new { numer = RachunekDostawcy }, owner), HttpStatusCode.Created));
        var s = new Stan(api, tenant, owner, viewer.AccessToken, other, kontrahent, rachunek, nip);
        await SqlAsync($"UPDATE kontrahent_rachunki SET dodano_o = dodano_o - interval '{dniTemu} days'", s);
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(11)); // logowanie przestaje być świeżym potwierdzeniem tożsamości
        return s;
    }

    private static async Task<Guid> ZobowiazanieAsync(Stan s, string numer, string kwota, string rodzaj = "Zobowiazanie") => Id(await BodyAsync(
        await s.Api.PostAsync("/api/v1/rozrachunki", new { rodzaj, numer, kontrahentId = s.Kontrahent, dataDokumentu = "2026-12-01", termin = "2026-12-28", kwota }, s.Owner), HttpStatusCode.Created));

    private static async Task<decimal> SaldoAsync(Stan s, Guid rozrachunek) => Dec((await s.Api.GetJsonAsync($"/api/v1/rozrachunki/{rozrachunek}", s.Owner)).GetProperty("data"), "saldo");

    private static async Task<Guid> PaczkaAsync(Stan s, params object[] pozycje) => Id(await BodyAsync(await s.Api.PostAsync(Url, new { nazwa = "Paczka", pozycje }, s.Owner), HttpStatusCode.Created));

    private static async Task<JsonElement> DaneAsync(Stan s, Guid id) => (await s.Api.GetJsonAsync($"{Url}/{id}", s.Owner)).GetProperty("data");

    private static async Task<JsonElement> WeryfikujAsync(Stan s, Guid id) => await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/weryfikuj", null, s.Owner));

    private static Task<HttpResponseMessage> GenerujAsync(Stan s, Guid id, string? token = null) => s.Api.PostAsync($"{Url}/{id}/generuj", null, token ?? s.Owner);

    private static async Task<Guid> ZPlikiemAsync(Stan s, params object[] pozycje)
    {
        var id = await PaczkaAsync(s, pozycje);
        Tekst(await WeryfikujAsync(s, id), "stan").ShouldBe("Zweryfikowana");
        Tekst(await BodyAsync(await GenerujAsync(s, id)), "stan").ShouldBe("Wygenerowana");
        return id;
    }

    private static async Task<(byte[] Tresc, string Skrot, string Tekst)> PlikAsync(Stan s, Guid id)
    {
        using var r = await s.Api.SendAsync(HttpMethod.Get, $"{Url}/{id}/plik", null, s.Owner);
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tresc = await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        return (tresc, r.Headers.GetValues("X-Content-SHA256").Single(), CodePagesEncodingProvider.Instance.GetEncoding(852)!.GetString(tresc));
    }

    private static async Task<List<JsonElement>> PlatnosciAsync(Stan s) => [.. (await s.Api.GetJsonAsync("/api/v1/platnosci", s.Owner)).GetProperty("items").EnumerateArray()];

    /// <summary>Wczytuje wyciąg z jednym obciążeniem i zwraca jego transakcję.</summary>
    private static async Task<Guid> WyciagAsync(Stan s, decimal kwota, string tytul)
    {
        var rachunek = Id((await s.Api.GetJsonAsync("/api/v1/firma/rachunki", s.Owner)).EnumerateArray().First());
        var znacznik = Guid.CreateVersion7().ToString("N")[^8..];
        var k = kwota.ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',');
        var tekst = $":20:X\n:25:PL61109010140000071219812874\n:60F:C261201PLN10000,00\n:61:261221D{k}NTRF{znacznik}\n:86:020?20{tytul}?32Dostawca?38{RachunekDostawcy}\n"
            + $":62F:C261221PLN{(10000m - kwota).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',')}\n-";
        using var form = new MultipartFormDataContent("granica-" + znacznik);
        form.Add(new StringContent(rachunek.ToString()), "rachunekId");
        form.Add(new StringContent("true"), "potwierdzOstrzezenia");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(tekst)), "plik", "wyciag.sta");
        var import = Id((await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/wyciagi", form, s.Owner), HttpStatusCode.Created)).GetProperty("import"));
        return Id((await s.Api.GetJsonAsync($"/api/v1/wyciagi/{import}/transakcje", s.Owner)).GetProperty("items").EnumerateArray().Single());
    }

    private static async Task<List<JsonElement>> PropozycjeAsync(Stan s, Guid t) => [.. (await s.Api.GetJsonAsync($"/api/v1/wyciagi/transakcje/{t}/propozycje", s.Owner)).EnumerateArray()];

    private async Task<string?> SqlAsync(string sql, Stan s, string? connection = null)
    {
        await using var conn = new NpgsqlConnection(connection ?? factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using var cmd = new NpgsqlCommand($"SELECT set_config('app.current_tenant', '{s.Tenant}', false); {sql}", conn);
        await using var czytnik = await cmd.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        await czytnik.NextResultAsync(TestContext.Current.CancellationToken);
        return await czytnik.ReadAsync(TestContext.Current.CancellationToken) ? czytnik.GetValue(0).ToString() : null;
    }

    [Fact]
    public async Task Authz_i_obca_firma()
    {
        var s = await SetupAsync();
        var rozrachunek = await ZobowiazanieAsync(s, "FV/1", "100");
        var id = await PaczkaAsync(s, new { rozrachunekId = rozrachunek });
        var pozycja = Id((await DaneAsync(s, id)).GetProperty("pozycje")[0]);
        object dane = new { pozycje = new[] { new { rozrachunekId = rozrachunek } } };
        (HttpMethod M, string Sciezka, object? Body, bool Odczyt, bool Obca)[] trasy =
        [
            (HttpMethod.Get, Url, null, true, false), (HttpMethod.Get, $"{Url}/{id}", null, true, true), (HttpMethod.Get, $"{Url}/metadane-listy", null, true, false),
            (HttpMethod.Get, $"{Url}/metadane-formularza", null, true, false), (HttpMethod.Get, $"{Url}/metadane-pozycji", null, true, false), (HttpMethod.Get, $"{Url}/ustawienia", null, true, false),
            (HttpMethod.Get, $"{Url}/ustawienia/metadane-formularza", null, true, false), (HttpMethod.Get, "/api/v1/formaty-paczek", null, true, false),
            (HttpMethod.Post, Url, dane, false, false), (HttpMethod.Put, $"{Url}/{id}", dane, false, true), (HttpMethod.Post, $"{Url}/{id}/weryfikuj", null, false, true),
            (HttpMethod.Post, $"{Url}/{id}/pozycje/{pozycja}/akceptuj-ryzyko", new { uzasadnienie = "sprawdzone telefonicznie" }, false, true), (HttpMethod.Post, $"{Url}/{id}/generuj", null, false, true),
            (HttpMethod.Get, $"{Url}/{id}/plik", null, false, true), (HttpMethod.Post, $"{Url}/{id}/zrealizowana", new { }, false, true), (HttpMethod.Post, $"{Url}/{id}/anuluj", new { powod = "x" }, false, true),
            (HttpMethod.Put, $"{Url}/ustawienia", new { }, false, false),
        ];
        foreach (var (metoda, sciezka, body, odczyt, obca) in trasy)
        {
            (await s.Api.StatusOfAsync(metoda, sciezka, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await s.Api.StatusOfAsync(metoda, sciezka, s.Viewer, body)).ShouldBe(odczyt ? HttpStatusCode.OK : HttpStatusCode.Forbidden, sciezka);
            if (obca)
            {
                (await s.Api.StatusOfAsync(metoda, sciezka, s.Other, body)).ShouldBe(HttpStatusCode.NotFound, sciezka);
            }
        }

        // Cudzy rozrachunek nie trafi do paczki, a lista innej firmy jest pusta.
        (await s.Api.StatusOfAsync(HttpMethod.Post, Url, s.Other, dane)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.GetJsonAsync(Url, s.Other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await SqlAsync("SELECT count(*) FROM paczki_pozycje", s with { Tenant = Guid.CreateVersion7() }, factory.AppConnectionString)).ShouldBe("0");
    }

    [Fact]
    public async Task Przygotowanie_generowanie_i_akceptacja_ryzyka_to_osobne_uprawnienia()
    {
        var s = await SetupAsync();
        var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant);
        using var rola = await s.Api.PostAsync("/api/v1/role", new { nazwa = "Przygotowuje", uprawnienia = Przygotowanie }, s.Owner);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{Id(await BodyAsync(rola, HttpStatusCode.Created))}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        var rozrachunek = await ZobowiazanieAsync(s, "FV/2", "100");
        var id = Id(await BodyAsync(await s.Api.PostAsync(Url, new { pozycje = new[] { new { rozrachunekId = rozrachunek } } }, czlonek.AccessToken), HttpStatusCode.Created));
        var paczka = await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/weryfikuj", null, czlonek.AccessToken));
        var pozycja = Id(paczka.GetProperty("pozycje")[0]);

        (await GenerujAsync(s, id, czlonek.AccessToken)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje/{pozycja}/akceptuj-ryzyko", czlonek.AccessToken, new { uzasadnienie = "sprawdzone telefonicznie" })).ShouldBe(HttpStatusCode.Forbidden);
        var akcje = (await s.Api.GetJsonAsync($"{Url}/{id}", czlonek.AccessToken)).GetProperty("_actions").EnumerateArray().Where(a => a.GetProperty("enabled").GetBoolean()).Select(a => Tekst(a, "id")).ToList();
        akcje.ShouldBe(["edytuj", "weryfikuj", "anuluj"], ignoreOrder: true);

        await BodyAsync(await GenerujAsync(s, id));
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/plik", czlonek.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Zapis płatności wymaga prawa do płatności, nie tylko do paczek.
        await KodAsync(await s.Api.PostAsync($"{Url}/{id}/zrealizowana", new { }, czlonek.AccessToken), HttpStatusCode.Forbidden, "przelewy.brak_uprawnienia_zapisu");
        Tekst(await DaneAsync(s, id), "stan").ShouldBe("Wygenerowana");
    }

    [Fact]
    public async Task Klucz_API_przygotuje_paczke_ale_nie_utworzy_ani_nie_pobierze_pliku()
    {
        var s = await SetupAsync();
        using var klucz = await s.Api.PostAsync("/api/v1/klucze-api", new { nazwa = "Agent", uprawnienia = Przygotowanie, dniWaznosci = 30 }, await StepUpAsync(s));
        var token = Tekst(await BodyAsync(klucz, HttpStatusCode.Created), "sekret") ?? throw new InvalidOperationException("Brak klucza w odpowiedzi.");
        async Task<HttpResponseMessage> Kluczem(HttpMethod metoda, string sciezka, object? body)
        {
            using var zadanie = new HttpRequestMessage(metoda, sciezka) { Content = body is null ? null : System.Net.Http.Json.JsonContent.Create(body) };
            zadanie.Headers.Authorization = new("ApiKey", token);
            return await s.Api.Client.SendAsync(zadanie, TestContext.Current.CancellationToken);
        }

        var rozrachunek = await ZobowiazanieAsync(s, "FV/3", "100");
        var id = Id(await BodyAsync(await Kluczem(HttpMethod.Post, Url, new { pozycje = new[] { new { rozrachunekId = rozrachunek } } }), HttpStatusCode.Created));
        await BodyAsync(await Kluczem(HttpMethod.Get, $"{Url}/{id}", null));
        foreach (var (metoda, sciezka, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, $"{Url}/{id}/weryfikuj", null), (HttpMethod.Post, $"{Url}/{id}/generuj", null), (HttpMethod.Get, $"{Url}/{id}/plik", null), (HttpMethod.Post, $"{Url}/{id}/zrealizowana", new { }),
            (HttpMethod.Post, $"{Url}/{id}/anuluj", new { powod = "x" }), (HttpMethod.Put, $"{Url}/ustawienia", new { }),
            (HttpMethod.Post, $"{Url}/{id}/pozycje/{Guid.CreateVersion7()}/akceptuj-ryzyko", new { uzasadnienie = "sprawdzone telefonicznie" }),
        })
        {
            using var odmowa = await Kluczem(metoda, sciezka, body);
            odmowa.StatusCode.ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }
    }

    [Fact]
    public async Task Od_zobowiazania_do_zaplaty_z_niezmiennym_plikiem()
    {
        var s = await SetupAsync();
        var caly = await ZobowiazanieAsync(s, "FV/10/2026", "1230.50");
        var czesc = await ZobowiazanieAsync(s, "FV/11/2026", "500");
        var id = await PaczkaAsync(s, new { rozrachunekId = caly }, new { rozrachunekId = czesc, kwota = "200", tytul = "Rata 1 | \"FV/11\"" });
        var paczka = await WeryfikujAsync(s, id);
        Tekst(paczka, "stan").ShouldBe("Zweryfikowana");
        Dec(paczka, "suma").ShouldBe(1430.50m);
        Kody(paczka).ShouldBe(["wykaz_potwierdzony"]);
        paczka.GetProperty("pozycje")[0].GetProperty("rachunekMaskowany").GetString()!.ShouldNotContain("0300201355387");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Url}/{id}/plik", null, s.Owner), HttpStatusCode.UnprocessableEntity, "przelewy.bez_pliku");

        var gotowa = await BodyAsync(await GenerujAsync(s, id));
        var (tresc, skrot, tekst) = await PlikAsync(s, id);
        skrot.ShouldBe(Tekst(gotowa, "skrotPliku"));
        Convert.ToHexStringLower(SHA256.HashData(tresc)).ShouldBe(skrot);
        tekst.ShouldBe(
            "110,20261221,123050,10901014,0,\"61109010140000071219812874\",\"27114020040000300201355387\",\"ACME sp. z o.o.|Prosta 1|00-001 Warszawa\","
            + "\"Dostawca SA||Krzywa 2|30-001 Kraków\",0,11402004,\"FV/10/2026\",\"\",\"\",\"51\",\"\"\r\n"
            + "110,20261221,20000,10901014,0,\"61109010140000071219812874\",\"27114020040000300201355387\",\"ACME sp. z o.o.|Prosta 1|00-001 Warszawa\","
            + "\"Dostawca SA||Krzywa 2|30-001 Kraków\",0,11402004,\"Rata 1 FV/11\",\"\",\"\",\"51\",\"\"\r\n");
        (await PlikAsync(s, id)).Tresc.ShouldBe(tresc);

        // Plik i treść przelewów są niezmienne także w bazie, a numer rachunku nie leży w niej jawnie.
        await KodAsync(await GenerujAsync(s, id), HttpStatusCode.UnprocessableEntity, "przelewy.niezmienna");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/{id}", new { pozycje = new[] { new { rozrachunekId = caly } } }, s.Owner), HttpStatusCode.UnprocessableEntity, "przelewy.niezmienna");
        foreach (var sql in new[]
        {
            $"UPDATE paczki_przelewow SET suma = 1 WHERE id = '{id}'", $"UPDATE paczki_pozycje SET kwota = 1 WHERE paczka_id = '{id}'", $"DELETE FROM paczki_pliki WHERE paczka_id = '{id}'",
            $"UPDATE paczki_pliki SET paczka_id = '{Guid.CreateVersion7()}' WHERE paczka_id = '{id}'", $"DELETE FROM paczki_pozycje WHERE paczka_id = '{id}'",
        })
        {
            (await Should.ThrowAsync<PostgresException>(() => SqlAsync(sql, s, factory.AppConnectionString))).SqlState.ShouldBe("42501", sql);
        }

        (await SqlAsync($"SELECT count(*) FROM paczki_pozycje WHERE rachunek_zaszyfrowany LIKE '%{RachunekDostawcy[2..]}%'", s)).ShouldBe("0");
        (await PlatnosciAsync(s)).ShouldBeEmpty();

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/zrealizowana", s.Owner, new { dataZaplaty = "2026-12-22" })).ShouldBe(HttpStatusCode.BadRequest);
        var zrealizowana = await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/zrealizowana", new { dataZaplaty = "2026-12-21" }, s.Owner));
        Tekst(zrealizowana, "stan").ShouldBe("Zrealizowana");
        zrealizowana.GetProperty("pozycje").EnumerateArray().ShouldAllBe(p => p.GetProperty("zapisUtworzony").GetBoolean());
        ((await SaldoAsync(s, caly)), (await SaldoAsync(s, czesc))).ShouldBe((0m, 300m));
        (await PlatnosciAsync(s)).Select(p => (Tekst(p, "zrodlo"), Dec(p, "kwota"))).ShouldBe([("Paczka", 1230.50m), ("Paczka", 200m)], ignoreOrder: true);
        await KodAsync(await s.Api.PostAsync($"{Url}/{id}/zrealizowana", new { }, s.Owner), HttpStatusCode.UnprocessableEntity, "przelewy.bez_pliku");
        (await PlatnosciAsync(s)).Count.ShouldBe(2);

        var akcje = await SqlAsync($"SELECT string_agg(DISTINCT action, ',' ORDER BY action) FROM audit_entries WHERE resource_id = '{id}'", s);
        akcje.ShouldBe("GenerujPlikPaczki,OznaczPaczkeZrealizowana,PobierzPlikPaczki,UtworzPaczkePrzelewow,ZmienPaczkePrzelewow,ZweryfikujPaczkePrzelewow");
        (await SqlAsync($"SELECT count(*) FROM audit_entries a WHERE resource_id = '{id}' AND a::text LIKE '%27114020040000300201355387%'", s)).ShouldBe("0");
    }

    [Fact]
    public async Task Ta_sama_zaplata_z_wyciagu_nie_rozlicza_zobowiazania_drugi_raz()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, "/api/v1/wyciagi/parowanie/ustawienia", new { autoAkceptacja = true }, s.Owner));

        // Połowa faktury: po zapłacie z paczki zostaje dokładnie taka sama kwota do zapłaty.
        var r = await ZobowiazanieAsync(s, "FV/20/2026", "200");
        var paczka = await ZPlikiemAsync(s, new { rozrachunekId = r, kwota = "100" });
        await BodyAsync(await s.Api.PostAsync($"{Url}/{paczka}/zrealizowana", new { }, s.Owner));
        (await SaldoAsync(s, r)).ShouldBe(100m);

        var t = await WyciagAsync(s, 100m, "FV/20/2026");
        var cele = (await PropozycjeAsync(s, t)).Select(p => Tekst(p, "cel")).ToList();
        cele.ShouldNotContain("rozrachunki");
        await factory.DrainOutboxAsync();
        (await SaldoAsync(s, r)).ShouldBe(100m);
        (await PlatnosciAsync(s)).Count.ShouldBe(1);

        // Odwrotna kolejność: wyciąg rozliczył przelew wcześniej, więc paczka dołącza się do tej płatności.
        var r2 = await ZobowiazanieAsync(s, "FV/21/2026", "300");
        var paczka2 = await ZPlikiemAsync(s, new { rozrachunekId = r2, kwota = "150" });
        var t2 = await WyciagAsync(s, 150m, "FV/21/2026");
        await factory.DrainOutboxAsync();
        if (await SaldoAsync(s, r2) == 300m)
        {
            var propozycja = (await PropozycjeAsync(s, t2)).First(p => Tekst(p, "cel") == "rozrachunki");
            await BodyAsync(await s.Api.PostAsync($"/api/v1/wyciagi/transakcje/{t2}/akceptuj", new { klucz = Tekst(propozycja, "klucz") }, s.Owner));
        }

        (await SaldoAsync(s, r2)).ShouldBe(150m);
        var wynik = await BodyAsync(await s.Api.PostAsync($"{Url}/{paczka2}/zrealizowana", new { }, s.Owner));
        wynik.GetProperty("pozycje")[0].GetProperty("zapisUtworzony").GetBoolean().ShouldBeFalse();
        wynik.GetProperty("pozycje")[0].GetProperty("zapisId").ValueKind.ShouldBe(JsonValueKind.String);
        (await SaldoAsync(s, r2)).ShouldBe(150m);
        (await PlatnosciAsync(s)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Firma_moze_czekac_z_platnosciami_na_wyciag()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { rejestrujPlatnosci = false }, await StepUpAsync(s)));
        var r = await ZobowiazanieAsync(s, "FV/25", "100");
        var id = await ZPlikiemAsync(s, new { rozrachunekId = r });
        var wynik = await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/zrealizowana", new { }, s.Owner));
        (Tekst(wynik, "stan"), wynik.GetProperty("pozycje")[0].GetProperty("zapisId").ValueKind).ShouldBe(("Zrealizowana", JsonValueKind.Null));
        (await SaldoAsync(s, r)).ShouldBe(100m);
    }

    /// <summary>Token z odświeżonym potwierdzeniem tożsamości.</summary>
    private static async Task<string> StepUpAsync(Stan s) => Tekst(await BodyAsync(await s.Api.PostAsync("/api/v1/auth/step-up", new { password = AuthApi.Password }, s.Owner)), "accessToken")!;

    [Fact]
    public async Task Rachunek_spoza_wykazu_i_niedostepny_wykaz_blokuja_do_akceptacji_ryzyka()
    {
        var s = await SetupAsync();
        var duzy = await ZobowiazanieAsync(s, "FV/30", "15000.01");
        var maly = await ZobowiazanieAsync(s, "FV/31", "15000");
        factory.Rejestry.Przypisany = false;
        var id = await PaczkaAsync(s, new { rozrachunekId = duzy, kwota = "10" }, new { rozrachunekId = maly });
        var paczka = await WeryfikujAsync(s, id);
        Tekst(paczka, "stan").ShouldBe("Robocza");
        (Poziom(paczka, "wykaz_spoza"), Poziom(paczka, "wykaz_spoza_do_limitu")).ShouldBe(("Blad", "Ostrzezenie"));
        await KodAsync(await GenerujAsync(s, id), HttpStatusCode.UnprocessableEntity, "przelewy.niezweryfikowana");

        var (p1, p2) = (Id(paczka.GetProperty("pozycje")[0]), Id(paczka.GetProperty("pozycje")[1]));
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje/{p1}/akceptuj-ryzyko", s.Owner, new { uzasadnienie = "tak" })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/pozycje/{Guid.CreateVersion7()}/akceptuj-ryzyko", s.Owner, new { uzasadnienie = "sprawdzone telefonicznie" })).ShouldBe(HttpStatusCode.NotFound);
        await KodAsync(await s.Api.PostAsync($"{Url}/{id}/pozycje/{p2}/akceptuj-ryzyko", new { uzasadnienie = "sprawdzone telefonicznie" }, s.Owner), HttpStatusCode.UnprocessableEntity, "przelewy.nic_do_akceptacji");
        var zaakceptowana = await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/pozycje/{p1}/akceptuj-ryzyko", new { uzasadnienie = "sprawdzone telefonicznie" }, s.Owner));
        Tekst(zaakceptowana, "stan").ShouldBe("Zweryfikowana");
        var akceptacja = zaakceptowana.GetProperty("pozycje")[0].GetProperty("akceptacja");
        (Tekst(akceptacja, "uzasadnienie"), akceptacja.GetProperty("kody")[0].GetString()).ShouldBe(("sprawdzone telefonicznie", "wykaz_spoza"));
        (await SqlAsync($"SELECT count(*) FROM audit_entries WHERE resource_id = '{id}' AND action = 'AkceptujRyzykoPrzelewu' AND outcome = 'Success'", s)).ShouldBe("1");
        Tekst(await BodyAsync(await GenerujAsync(s, id)), "stan").ShouldBe("Wygenerowana");
    }

    [Fact]
    public async Task Brak_odpowiedzi_wykazu_nie_oznacza_zgody()
    {
        var s = await SetupAsync();
        var duzy = await ZobowiazanieAsync(s, "FV/32", "20000");
        factory.Rejestry.Blad = Error.Failure("wykaz.niedostepny", "x");
        var id = await PaczkaAsync(s, new { rozrachunekId = duzy });
        var paczka = await WeryfikujAsync(s, id);
        (Tekst(paczka, "stan"), Poziom(paczka, "wykaz_niedostepny")).ShouldBe(("Robocza", "Blad"));

        factory.Rejestry.Blad = null;
        Tekst(await WeryfikujAsync(s, id), "stan").ShouldBe("Zweryfikowana");
    }

    [Fact]
    public async Task Niedawno_dodany_rachunek_wymaga_ponownego_potwierdzenia_tozsamosci()
    {
        var s = await SetupAsync(dniTemu: 3);
        var id = await PaczkaAsync(s, new { rozrachunekId = await ZobowiazanieAsync(s, "FV/40", "100") });
        var paczka = await WeryfikujAsync(s, id);
        (Tekst(paczka, "stan"), Poziom(paczka, "rachunek_nowy"), paczka.GetProperty("wymagaPotwierdzenia").GetBoolean()).ShouldBe(("Zweryfikowana", "Ostrzezenie", true));

        // Samo zalogowanie sprzed kilkunastu minut nie wystarczy.
        await KodAsync(await GenerujAsync(s, id), HttpStatusCode.Forbidden, "auth.step_up_wymagany");
        (await SqlAsync($"SELECT count(*) FROM paczki_pliki WHERE paczka_id = '{id}'", s)).ShouldBe("0");
        Tekst(await BodyAsync(await GenerujAsync(s, id, await StepUpAsync(s))), "stan").ShouldBe("Wygenerowana");
    }

    [Fact]
    public async Task Podmieniony_rachunek_zatrzymuje_paczke()
    {
        var s = await SetupAsync();
        var r = await ZobowiazanieAsync(s, "FV/41", "100");
        var id = await PaczkaAsync(s, new { rozrachunekId = r });
        Tekst(await WeryfikujAsync(s, id), "stan").ShouldBe("Zweryfikowana");
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/kontrahenci/{s.Kontrahent}/rachunki/{s.Rachunek}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        await BodyAsync(await s.Api.PostAsync($"/api/v1/kontrahenci/{s.Kontrahent}/rachunki", new { numer = "PL49101000712222526025027400" }, s.Owner), HttpStatusCode.Created);

        // Ponowne sprawdzenie przy tworzeniu pliku wykrywa zmianę po weryfikacji.
        await KodAsync(await GenerujAsync(s, id), HttpStatusCode.Conflict, "przelewy.weryfikacja_zmieniona");
        Poziom(await WeryfikujAsync(s, id), "rachunek_usuniety").ShouldBe("Blokada");

        // Nowa paczka weźmie nowy rachunek, ale poprosi o potwierdzenie.
        var nowa = await PaczkaAsync(s, new { rozrachunekId = r });
        (await WeryfikujAsync(s, nowa)).GetProperty("wymagaPotwierdzenia").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Zmiana_daty_lub_pozycji_uniewaznia_sprawdzenie()
    {
        var s = await SetupAsync();
        var r = await ZobowiazanieAsync(s, "FV/50", "100");
        var id = await PaczkaAsync(s, new { rozrachunekId = r });
        await WeryfikujAsync(s, id);
        var zmieniona = await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/{id}", new { dataRealizacji = "2026-12-23", pozycje = new[] { new { rozrachunekId = r } } }, s.Owner));
        (Tekst(zmieniona, "stan"), zmieniona.GetProperty("dzienWeryfikacji").ValueKind, zmieniona.GetProperty("pozycje")[0].GetProperty("wyniki").GetArrayLength()).ShouldBe(("Robocza", JsonValueKind.Null, 0));
        await KodAsync(await GenerujAsync(s, id), HttpStatusCode.UnprocessableEntity, "przelewy.niezweryfikowana");

        await WeryfikujAsync(s, id);
        await SqlAsync($"UPDATE paczki_przelewow SET dzien_weryfikacji = dzien_weryfikacji - 1 WHERE id = '{id}'", s);
        await KodAsync(await GenerujAsync(s, id), HttpStatusCode.UnprocessableEntity, "przelewy.weryfikacja_nieaktualna");
        await WeryfikujAsync(s, id);
        Tekst(await BodyAsync(await GenerujAsync(s, id)), "stan").ShouldBe("Wygenerowana");
    }

    [Fact]
    public async Task Duplikat_w_innej_paczce_ostrzega_a_w_gotowym_pliku_blokuje()
    {
        var s = await SetupAsync();
        var r = await ZobowiazanieAsync(s, "FV/60", "100");
        var (a, b) = (await PaczkaAsync(s, new { rozrachunekId = r }), await PaczkaAsync(s, new { rozrachunekId = r }));
        Poziom(await WeryfikujAsync(s, a), "duplikat").ShouldBe("Ostrzezenie");
        await BodyAsync(await GenerujAsync(s, a));
        Poziom(await WeryfikujAsync(s, b), "duplikat_ponad_saldo").ShouldBe("Blokada");

        // Po anulowaniu pierwszej paczki druga może zapłacić.
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/{a}/anuluj", s.Owner, new { })).ShouldBe(HttpStatusCode.BadRequest);
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Url}/{a}/anuluj", new { powod = "nie wgrano do banku" }, s.Owner)), "stan").ShouldBe("Anulowana");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Url}/{a}/plik", null, s.Owner), HttpStatusCode.UnprocessableEntity, "przelewy.plik_anulowany");
        Tekst(await WeryfikujAsync(s, b), "stan").ShouldBe("Zweryfikowana");

        // Dwa razy w tej samej paczce.
        Poziom(await WeryfikujAsync(s, await PaczkaAsync(s, new { rozrachunekId = r }, new { rozrachunekId = r, kwota = "0.01" })), "kwota_ponad_saldo").ShouldBe("Blokada");
    }

    [Fact]
    public async Task Nowe_ostrzezenie_przy_generowaniu_zostaje_zapisane_a_nowy_blad_zatrzymuje()
    {
        var s = await SetupAsync();
        var (r, r2) = (await ZobowiazanieAsync(s, "FV/62", "100"), await ZobowiazanieAsync(s, "FV/63", "20000"));
        var (a, b) = (await PaczkaAsync(s, new { rozrachunekId = r }), await PaczkaAsync(s, new { rozrachunekId = r2 }));
        Kody(await WeryfikujAsync(s, a)).ShouldNotContain("duplikat");
        await WeryfikujAsync(s, b);
        await PaczkaAsync(s, new { rozrachunekId = r });
        var gotowa = await BodyAsync(await GenerujAsync(s, a));
        (Tekst(gotowa, "stan"), Poziom(gotowa, "duplikat")).ShouldBe(("Wygenerowana", "Ostrzezenie"));
        Poziom(await DaneAsync(s, a), "duplikat").ShouldBe("Ostrzezenie");

        // Płatność wpisana ręcznie po sprawdzeniu: kwota przekracza już saldo, więc plik nie powstaje.
        await BodyAsync(await s.Api.PostAsync("/api/v1/platnosci", new { kierunek = "Wyplyw", data = "2026-12-21", kwota = "1", alokacje = new[] { new { rozrachunekId = r2, kwota = "1" } } }, s.Owner), HttpStatusCode.Created);
        await KodAsync(await GenerujAsync(s, b), HttpStatusCode.Conflict, "przelewy.weryfikacja_zmieniona");
        (await SqlAsync($"SELECT count(*) FROM paczki_pliki WHERE paczka_id = '{b}'", s)).ShouldBe("0");
    }

    [Fact]
    public async Task Rownolegle_generowanie_nie_zaplaci_dwa_razy()
    {
        var s = await SetupAsync();
        var r = await ZobowiazanieAsync(s, "FV/61", "100");
        var paczki = new[] { await PaczkaAsync(s, new { rozrachunekId = r }), await PaczkaAsync(s, new { rozrachunekId = r }) };
        foreach (var p in paczki)
        {
            Tekst(await WeryfikujAsync(s, p), "stan").ShouldBe("Zweryfikowana");
        }

        var wyniki = await Task.WhenAll(paczki.Concat(paczki).Select(p => GenerujAsync(s, p)));
        wyniki.Count(w => w.StatusCode == HttpStatusCode.OK).ShouldBe(1, string.Join(',', wyniki.Select(w => w.StatusCode)));
        (await SqlAsync("SELECT count(*) FROM paczki_pliki", s, factory.AppConnectionString)).ShouldBe("1");

        var gotowa = (await s.Api.GetJsonAsync($"{Url}?stan=Wygenerowana", s.Owner)).GetProperty("items").EnumerateArray().Select(Id).Single();
        var realizacje = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => s.Api.PostAsync($"{Url}/{gotowa}/zrealizowana", new { }, s.Owner)));
        realizacje.Count(w => w.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        ((await SaldoAsync(s, r)), (await PlatnosciAsync(s)).Count).ShouldBe((0m, 1));
    }

    [Fact]
    public async Task Faktura_z_oznaczeniem_MPP_dostaje_komunikat_z_numerem_KSeF()
    {
        var s = await SetupAsync();
        await s.Api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/status-vat", s.Owner, new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" });
        var ksef = $"{s.Nip}-20261210-0123456789AB-CD";
        var zakup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy?typ=FZ", new
        {
            numerObcy = "FZ/7/2026", dataWystawienia = "2026-12-10", numerKsef = ksef, mechanizmPodzielonejPlatnosci = true, kontrahentId = s.Kontrahent,
            dostawca = new { nazwa = "Dostawca SA", nip = s.Nip, kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Stal", kategoria = "uslugi_obce", netto = "20000.00", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{zakup}/zatwierdz", null, s.Owner));
        await factory.DrainOutboxAsync();
        var r = Id((await s.Api.GetJsonAsync("/api/v1/rozrachunki?rodzaj=Zobowiazanie", s.Owner)).GetProperty("items").EnumerateArray().Single());

        var bez = await WeryfikujAsync(s, await PaczkaAsync(s, new { rozrachunekId = r, mpp = false }));
        Poziom(bez, "mpp_wymagany").ShouldBe("Blad");

        // Domyślnie: komunikat MPP, VAT proporcjonalnie do części, numer KSeF zamiast numeru faktury.
        var id = await PaczkaAsync(s, new { rozrachunekId = r, kwota = "12300" });
        var paczka = await WeryfikujAsync(s, id);
        var pozycja = paczka.GetProperty("pozycje")[0];
        (pozycja.GetProperty("mpp").GetBoolean(), Dec(pozycja, "kwotaVat"), Tekst(pozycja, "numerDokumentu")).ShouldBe((true, 2300m, ksef));
        Kody(paczka).ShouldContain("mpp_brak_rachunku_vat");
        await BodyAsync(await GenerujAsync(s, id));
        var wiersz = (await PlikAsync(s, id)).Tekst;
        wiersz.Replace("|", string.Empty, StringComparison.Ordinal).ShouldContain($"\"/VAT/2300,00/IDC/{s.Nip}/INV/{ksef}\"");
        wiersz.ShouldEndWith("\"53\",\"\"\r\n");
    }

    [Fact]
    public async Task Od_2027_przelew_za_fakture_ustrukturyzowana_powinien_miec_numer_KSeF()
    {
        var s = await SetupAsync();
        await s.Api.StatusOfAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/status-vat", s.Owner, new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" });
        var ksef = $"{s.Nip}-20261210-0123456789AB-CE";
        var zakup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy?typ=FZ", new
        {
            numerObcy = "FZ/8/2026", dataWystawienia = "2026-12-10", numerKsef = ksef, kontrahentId = s.Kontrahent,
            dostawca = new { nazwa = "Dostawca SA", nip = s.Nip, kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Hosting", kategoria = "uslugi_obce", netto = "100.00", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{zakup}/zatwierdz", null, s.Owner));
        await factory.DrainOutboxAsync();
        var r = Id((await s.Api.GetJsonAsync("/api/v1/rozrachunki?rodzaj=Zobowiazanie", s.Owner)).GetProperty("items").EnumerateArray().Single());

        async Task<JsonElement> Na(string dzien, string? tytul) =>
            await WeryfikujAsync(s, Id(await BodyAsync(await s.Api.PostAsync(Url, new { dataRealizacji = dzien, pozycje = new[] { new { rozrachunekId = r, tytul } } }, s.Owner), HttpStatusCode.Created)));

        var domyslny = await Na("2027-01-04", null);
        Tekst(domyslny.GetProperty("pozycje")[0], "tytul").ShouldBe($"FZ/8/2026 {ksef}");
        Kody(domyslny).ShouldNotContain("ksef_brak_w_tytule");
        Poziom(await Na("2027-01-04", "hosting"), "ksef_brak_w_tytule").ShouldBe("Ostrzezenie");
        Kody(await Na("2026-12-30", "hosting")).ShouldNotContain("ksef_brak_w_tytule");
    }

    [Fact]
    public async Task Dzien_realizacji_wolny_od_pracy_daje_ostrzezenie()
    {
        var s = await SetupAsync();
        foreach (var (dzien, nastepny) in new[] { ("2026-12-25", "2026-12-28"), ("2026-12-27", "2026-12-28"), ("2026-12-28", null) })
        {
            var p = await WeryfikujAsync(s, Id(await BodyAsync(
                await s.Api.PostAsync(Url, new { dataRealizacji = dzien, pozycje = new[] { new { rodzaj = "podatek", symbol = "PIT", okres = "2026-11", kwota = "321" } } }, s.Owner), HttpStatusCode.Created)));
            Poziom(p, "dzien_wolny").ShouldBe(nastepny is null ? null : "Ostrzezenie", dzien);
            if (nastepny is not null)
            {
                p.ToString().ShouldContain(nastepny);
            }
        }
    }

    [Fact]
    public async Task Podatki_i_ZUS_na_rachunki_publiczne()
    {
        var s = await SetupAsync();
        var token = await StepUpAsync(s);
        (await s.Api.StatusOfAsync(HttpMethod.Post, Url, s.Owner, new { pozycje = new[] { new { rodzaj = "zus", okres = "2026-11", kwota = "1500" } } })).ShouldBe(HttpStatusCode.BadRequest);
        foreach (var zly in new[] { RachunekDostawcy, "PL123", "PL69600000020260001234563218" })
        {
            (await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { rachunekZus = zly }, token), HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("rachunekZus", out _).ShouldBeTrue(zly);
        }

        var ustawienia = await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { rachunekZus = RachunekZus, domyslnyFormat = "elixir-o-millennium" }, token));
        Tekst(ustawienia, "rachunekZusMaskowany")!.ShouldNotContain("5260250");

        var id = await PaczkaAsync(
            s, new { rodzaj = "podatek", symbol = "PIT", okres = "2026-11", kwota = "321" }, new { rodzaj = "podatek", symbol = "JPKV7M", okres = "2026-11", kwota = "900" },
            new { rodzaj = "zus", okres = "2026-11", kwota = "1500.55" });
        Tekst(await WeryfikujAsync(s, id), "stan").ShouldBe("Zweryfikowana");
        await BodyAsync(await GenerujAsync(s, id));
        var wiersze = (await PlikAsync(s, id)).Tekst.Split("\r\n");
        wiersze[0].ShouldContain("\"49101000712222526025027400\"");
        wiersze[0].ShouldContain("\"Urząd Skarbowy|||\",0,10100071,\"/TI/N5260250274/OKR/26M11/SFP/PIT\",\"\",\"\",\"71\",\"\"");
        wiersze[1].ShouldContain("\"/TI/N5260250274/OKR/26M11|/SFP/JPK-V7M\"");
        wiersze[2].ShouldContain($"\"{RachunekZus[2..]}\"");
        wiersze[2].ShouldContain("\"Składki ZUS 2026-11\",\"\",\"\",\"51\"");

        // Ten sam okres w kolejnej paczce.
        Poziom(await WeryfikujAsync(s, await PaczkaAsync(s, new { rodzaj = "podatek", symbol = "PIT", okres = "2026-11", kwota = "321" })), "duplikat_publiczny").ShouldBe("Blad");

        var gotowa = await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/zrealizowana", new { }, s.Owner));
        gotowa.GetProperty("pozycje")[0].GetProperty("zapisUtworzony").GetBoolean().ShouldBeTrue();
        gotowa.GetProperty("pozycje")[1].GetProperty("zapisUtworzony").GetBoolean().ShouldBeTrue();
        (await SqlAsync("SELECT max(okres) || '/' || sum(kwota) FROM vat_wplaty", s, factory.AppConnectionString)).ShouldBe("2026-11/900.00");
        (await SqlAsync("SELECT count(*) || '/' || max(okres) FROM pit_wplaty", s, factory.AppConnectionString)).ShouldBe("1/2026-11");
    }

    [Fact]
    public async Task Walidacja_paczki_i_ustawien()
    {
        var s = await SetupAsync();
        var naleznosc = await ZobowiazanieAsync(s, "N/1", "100", "Naleznosc");
        var r = await ZobowiazanieAsync(s, "FV/70", "100");
        async Task BladAsync(object dane, string pole) =>
            (await BodyAsync(await s.Api.PostAsync(Url, dane, s.Owner), HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().Select(e => e.Name).ShouldContain(pole);

        await BladAsync(new { pozycje = Array.Empty<object>() }, "pozycje");
        await BladAsync(new { pozycje = new[] { new { rozrachunekId = Guid.CreateVersion7() } } }, "pozycje[0].rozrachunekId");
        await BladAsync(new { pozycje = new[] { new { rozrachunekId = naleznosc } } }, "pozycje[0].rozrachunekId");
        await BladAsync(new { pozycje = new[] { new { rozrachunekId = r, kwota = "-1" } } }, "pozycje[0].kwota");
        await BladAsync(new { pozycje = new[] { new { rozrachunekId = r, rachunekKontrahentaId = Guid.CreateVersion7() } } }, "pozycje[0].rachunekKontrahentaId");
        await BladAsync(new { pozycje = new[] { new { rozrachunekId = r, mpp = true } } }, "pozycje[0].kwotaVat");
        await BladAsync(new { pozycje = new[] { new { rodzaj = "nieznany" } } }, "pozycje[0].rodzaj");
        await BladAsync(new { pozycje = new[] { new { rodzaj = "podatek", symbol = "PIT", okres = "2026-13", kwota = "1" } } }, "pozycje[0].okres");
        await BladAsync(new { pozycje = new[] { new { rodzaj = "podatek", symbol = "CIT", okres = "2026-11", kwota = "1" } } }, "pozycje[0].symbol");
        await BladAsync(new { format = "xyz", rachunekFirmyId = Guid.CreateVersion7(), pozycje = new[] { new { rozrachunekId = r } } }, "format");
        await BladAsync(new { dataRealizacji = "2026-12-20", pozycje = new[] { new { rozrachunekId = r } } }, "dataRealizacji");
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}?stan=Zly", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/{Guid.CreateVersion7()}", s.Owner)).ShouldBe(HttpStatusCode.NotFound);

        // Ustawienia: bez świeżego potwierdzenia nie, ze złą wagą nie, a wag stałych nie da się zmienić.
        await KodAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { }, s.Owner), HttpStatusCode.Forbidden, "auth.step_up_wymagany");
        var token = await StepUpAsync(s);
        (await s.Api.StatusOfAsync(HttpMethod.Put, $"{Url}/ustawienia", token, new { dniNowegoRachunku = 0 })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Put, $"{Url}/ustawienia", token, new { poziomy = new { wykaz_spoza = "Ok" } })).ShouldBe(HttpStatusCode.BadRequest);
        var u = await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { poziomy = new { duplikat = "Blad", duplikat_ponad_saldo = "Ostrzezenie" } }, token));
        Tekst(u.GetProperty("poziomy"), "duplikat").ShouldBe("Blad");
        u.GetProperty("poziomy").TryGetProperty("duplikat_ponad_saldo", out _).ShouldBeFalse();
        var (a, b) = (await PaczkaAsync(s, new { rozrachunekId = r }), await PaczkaAsync(s, new { rozrachunekId = r }));
        Poziom(await WeryfikujAsync(s, a), "duplikat").ShouldBe("Blad");
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { weryfikacjaObowiazkowa = false, poziomy = new { duplikat = "Blad" } }, token));
        Tekst(await WeryfikujAsync(s, b), "stan").ShouldBe("Zweryfikowana");
    }

    [Fact]
    public async Task Powtorzone_zadanie_z_kluczem_idempotencji_nie_tworzy_drugiej_paczki()
    {
        var s = await SetupAsync();
        var r = await ZobowiazanieAsync(s, "FV/80", "100");
        async Task<Guid> Wyslij()
        {
            using var zadanie = new HttpRequestMessage(HttpMethod.Post, Url) { Content = System.Net.Http.Json.JsonContent.Create(new { pozycje = new[] { new { rozrachunekId = r } } }) };
            zadanie.Headers.Authorization = new("Bearer", s.Owner);
            zadanie.Headers.Add("Idempotency-Key", $"paczka-{r}");
            return Id(await BodyAsync(await s.Api.Client.SendAsync(zadanie, TestContext.Current.CancellationToken), HttpStatusCode.Created));
        }

        (await Wyslij()).ShouldBe(await Wyslij());
        (await s.Api.GetJsonAsync($"{Url}?q=Dostawca", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Rotacja_klucza_przeszyfrowuje_rachunki_i_plik_bez_zmiany_tresci()
    {
        var s = await SetupAsync();
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { rachunekZus = RachunekZus }, await StepUpAsync(s)));
        var id = await ZPlikiemAsync(s, new { rodzaj = "zus", okres = "2026-11", kwota = "10" });
        var przed = await PlikAsync(s, id);
        Task<string?> Szyfrogramy() => SqlAsync(
            $"SELECT (SELECT tresc_zaszyfrowana FROM paczki_pliki WHERE paczka_id = '{id}') || '|' || (SELECT rachunek_zaszyfrowany FROM paczki_pozycje WHERE paczka_id = '{id}') || '|' || (SELECT rachunek_zus_zaszyfrowany FROM przelewy_ustawienia WHERE tenant_id = '{s.Tenant}') || '|' || (SELECT string_agg(numer_zaszyfrowany, ',' ORDER BY id) FROM kontrahent_rachunki WHERE tenant_id = '{s.Tenant}')", s);
        var stare = (await Szyfrogramy())!.Split('|');

        using (var scope = factory.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<IDekRotation>().RotateAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<ReencryptionRunner>().RunAsync(new TenantId(s.Tenant), 50, TestContext.Current.CancellationToken);
        }

        var nowe = (await Szyfrogramy())!.Split('|');
        nowe.Zip(stare).ShouldAllBe(x => x.First != x.Second);
        (await PlikAsync(s, id)).Tresc.ShouldBe(przed.Tresc);
    }

    [Fact]
    public async Task Rola_aplikacji_moze_przeszyfrowac_kazda_kolumne_z_szyfrogramem()
    {
        var s = await SetupAsync();
        // Bez prawa UPDATE rotacja klucza zatrzymuje się na pierwszej takiej tabeli.
        (await SqlAsync(
            "SELECT string_agg(c.table_name || '.' || c.column_name, ', ' ORDER BY 1) FROM information_schema.columns c JOIN pg_class t ON t.oid = to_regclass(quote_ident(c.table_name)) WHERE c.table_schema = 'public' AND t.relkind = 'r' AND c.column_name LIKE '%zaszyfrowan%' AND NOT has_column_privilege('mojekpir_app', t.oid, c.column_name, 'UPDATE')", s))
            .ShouldBeNullOrEmpty();
    }

    [Fact]
    public async Task Wiersz_starszej_kopii_bez_nowej_kolumny_dostaje_wartosc_domyslna()
    {
        var s = await SetupAsync();
        using var scope = factory.Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(new TenantId(s.Tenant), null);
        var baza = scope.ServiceProvider.GetRequiredService<IBackupDatabase>();
        await using var tx = await baza.BeginAsync(false, TestContext.Current.CancellationToken);
        DataObject? wiersz = null;
        await foreach (var w in baza.ReadAsync("kontrahent_rachunki", null, TestContext.Current.CancellationToken))
        {
            wiersz ??= w;
        }

        wiersz!.Remove("dodano_o").ShouldBeTrue();
        wiersz["id"] = Guid.CreateVersion7().ToString();
        wiersz["numer_indeks"] = "starsza-kopia";
        wiersz["nieznana_kolumna"] = "x";
        await baza.InsertAsync("kontrahent_rachunki", wiersz, TestContext.Current.CancellationToken);
        (await baza.CountAsync("kontrahent_rachunki", "numer_indeks = 'starsza-kopia' AND dodano_o IS NOT NULL", TestContext.Current.CancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_paczki_z_plikiem()
    {
        var s = await SetupAsync();
        var token = await StepUpAsync(s);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/ustawienia", new { rachunekZus = RachunekZus, dniNowegoRachunku = 7 }, token));
        var id = await ZPlikiemAsync(s, new { rozrachunekId = await ZobowiazanieAsync(s, "FV/90", "100") });
        await BodyAsync(await s.Api.PostAsync($"{Url}/{id}/zrealizowana", new { }, s.Owner));
        var (tresc, skrot, _) = await PlikAsync(s, id);

        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, token), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, token);
        var (_, docelowy) = await s.Api.CreateFirmAsync(token, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());

        var cel = s with { Owner = docelowy };
        var odtworzona = Id((await s.Api.GetJsonAsync(Url, docelowy)).GetProperty("items").EnumerateArray().Single());
        odtworzona.ShouldNotBe(id);
        var (tresc2, skrot2, _) = await PlikAsync(cel, odtworzona);
        (tresc2.SequenceEqual(tresc), skrot2).ShouldBe((true, skrot));
        (await DaneAsync(cel, odtworzona)).GetProperty("pozycje")[0].GetProperty("zapisId").GetGuid().ShouldBe(Id((await PlatnosciAsync(cel)).Single()));
        var u = await s.Api.GetJsonAsync($"{Url}/ustawienia", docelowy);
        (u.GetProperty("dniNowegoRachunku").GetInt32(), Tekst(u, "rachunekZusMaskowany") is null).ShouldBe((7, false));
        await BodyAsync(await s.Api.PostAsync(Url, new { pozycje = new[] { new { rodzaj = "zus", okres = "2026-12", kwota = "10" } } }, docelowy), HttpStatusCode.Created);
    }
}
