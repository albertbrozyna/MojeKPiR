using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kontrahenci.Weryfikacje;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Fabryka z włączonym połączeniem z atrapą wykazu i VIES.</summary>
public sealed class RejestryOnlineFactory : ApiFactory
{
    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["BialaLista:Tryb"] = "Online", ["Vies:Tryb"] = "Online", ["RateLimiting:HeavyPermitPerMinute"] = "100000",
            ["Identity:AccessTokenLifetime"] = "10.00:00:00", // testy przesuwają zegar o całe dni
        }));
    }
}

/// <summary>Etap 04b: wykaz podatników VAT, VIES, dowody i ostrzeżenia. Każdy test ma własną serię dni, bo limit i pamięć odpowiedzi są wspólne.</summary>
public sealed class WeryfikacjeTests(RejestryOnlineFactory factory) : IClassFixture<RejestryOnlineFactory>
{
    private const string Url = "/api/v1/kontrahenci";
    private static int _nip = 10;
    private static int _dzien;

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Id, Guid Rachunek, string Nip)
    {
        public string Baza => $"{Url}/{Id}";

        public string Rachunki => $"{Baza}/rachunki/{Rachunek}/weryfikuj";
    }

    /// <summary>Każdy test pyta o inny NIP: pamięć odpowiedzi jest wspólna dla instancji.</summary>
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

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode kod)
    {
        using (r)
        {
            var tresc = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(kod, tresc);
            return tresc.Length == 0 ? default : JsonDocument.Parse(tresc).RootElement.Clone();
        }
    }

    private static string? Tekst(JsonElement e, string pole) => e.TryGetProperty(pole, out var w) ? w.GetString() : null;

    private async Task<Stan> SetupAsync()
    {
        // Kolejne testy w kolejnych dniach: licznik zapytań i pamięć odpowiedzi zaczynają się od nowa.
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 10, 1, 10, 0, 0, TimeSpan.Zero).AddDays(5 * Interlocked.Increment(ref _dzien)));
        factory.Rejestry.Blad = null;
        factory.Rejestry.Status = StatusWykazu.Czynny;
        factory.Rejestry.Przypisany = true;
        factory.Rejestry.Wazny = true;
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        var nip = NowyNip();
        var id = (await BodyAsync(await api.PostAsync(Url, new { rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = nip, nazwa = "Dostawca", kraj = "PL", adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" }, dostawca = true, odbiorca = false }, owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        var rachunek = (await BodyAsync(await api.PostAsync($"{Url}/{id}/rachunki", new { numer = "PL61109010140000071219812874" }, owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        return new Stan(api, tenant, owner, viewer.AccessToken, other, id, rachunek, nip);
    }

    private static async Task<JsonElement> SprawdzAsync(Stan s, string url, object? dane = null) => await BodyAsync(await s.Api.PostAsync(url, dane ?? new { }, s.Owner), HttpStatusCode.OK);

    private static async Task<JsonElement> KartaAsync(Stan s) => (await s.Api.GetJsonAsync(s.Baza, s.Owner)).GetProperty("data");

    private static async Task<string?> StatusRachunkuAsync(Stan s) => Tekst((await KartaAsync(s)).GetProperty("rachunki")[0], "statusWeryfikacji");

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
    public async Task Authz_walidacja_i_obca_firma()
    {
        var s = await SetupAsync();
        foreach (var url in new[] { $"{s.Baza}/weryfikacje/biala-lista", $"{s.Baza}/weryfikacje/vies", s.Rachunki })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Post, url, string.Empty, new { })).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Post, url, s.Viewer, new { })).ShouldBe(HttpStatusCode.Forbidden, url);
            (await s.Api.StatusOfAsync(HttpMethod.Post, url, s.Other, new { })).ShouldBe(HttpStatusCode.NotFound, url);
        }

        foreach (var (url, viewer) in new[]
        {
            ($"{s.Baza}/weryfikacje", HttpStatusCode.OK), ($"{Url}/weryfikacje/metadane-listy", HttpStatusCode.OK), ($"/api/v1/weryfikacje/podmiot?nip={s.Nip}", HttpStatusCode.Forbidden),
        })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Viewer)).ShouldBe(viewer, url);
        }

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{s.Baza}/weryfikacje", s.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/weryfikacje/podmiot?nip=1234567890", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Get, "/api/v1/weryfikacje/podmiot", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        foreach (var data in new[] { "2027-12-31", "2020-12-31" })
        {
            (await BodyAsync(await s.Api.PostAsync(s.Rachunki, new { data }, s.Owner), HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("data", out _).ShouldBeTrue();
        }

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{s.Baza}/rachunki/{Guid.CreateVersion7()}/weryfikuj", s.Owner, new { })).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Rachunek_w_wykazie_zostawia_dowod_i_wpis_audytu()
    {
        var s = await SetupAsync();
        var wynik = await SprawdzAsync(s, s.Rachunki);
        (Tekst(wynik, "wynik"), Tekst(wynik, "zrodlo")).ShouldBe(("Potwierdzony", "Online"));
        Tekst(wynik, "identyfikatorZapytania")!.ShouldStartWith("test-");
        Tekst(wynik, "rachunek")!.ShouldNotContain("1014");
        (await StatusRachunkuAsync(s)).ShouldBe("NaWykazie");
        (await KartaAsync(s)).GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);

        // Drugie pytanie tego dnia korzysta z pamięci i zachowuje identyfikator pierwszego zapytania.
        var przed = factory.Rejestry.Wywolania;
        var drugi = await SprawdzAsync(s, s.Rachunki);
        (Tekst(drugi, "zrodlo"), Tekst(drugi, "identyfikatorZapytania")).ShouldBe(("Cache", Tekst(wynik, "identyfikatorZapytania")));
        factory.Rejestry.Wywolania.ShouldBe(przed);

        (await s.Api.GetJsonAsync($"{s.Baza}/weryfikacje", s.Owner)).GetArrayLength().ShouldBe(2);
        (await SqlAsync($"SELECT count(*) FROM audit_entries WHERE resource_id = '{s.Rachunek}' AND resource_type = 'kontrahent-rachunek'", s)).ShouldBe("2");
        (await SqlAsync($"SELECT count(*) FROM weryfikacje_cache WHERE odpowiedz::text LIKE '%{s.Nip}%' OR klucz LIKE '%{s.Nip}%'", s)).ShouldBe("0");
    }

    [Fact]
    public async Task Rachunek_spoza_wykazu_ostrzega_ale_niczego_nie_blokuje()
    {
        var s = await SetupAsync();
        factory.Rejestry.Przypisany = false;
        Tekst(await SprawdzAsync(s, s.Rachunki), "wynik").ShouldBe("Niepotwierdzony");
        (await StatusRachunkuAsync(s)).ShouldBe("SpozaWykazu");
        (await KartaAsync(s)).GetProperty("ostrzezenia")[0].GetString()!.ShouldContain("wykazie podatników VAT");

        async Task<JsonElement> ZaplacAsync(string kwota, string dataDokumentu, string forma)
        {
            var r = (await BodyAsync(await s.Api.PostAsync("/api/v1/rozrachunki", new { rodzaj = "Zobowiazanie", numer = $"Z/{kwota}/{dataDokumentu}/{forma}", dataDokumentu, kwota, kontrahentId = s.Id }, s.Owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
            return await BodyAsync(await s.Api.PostAsync("/api/v1/platnosci", new
            {
                kierunek = "Wyplyw", data = "2026-10-02", kwota, forma, alokacje = new[] { new { rozrachunekId = r, kwota } },
            }, s.Owner), HttpStatusCode.Created);
        }

        var ostrzezenia = (await ZaplacAsync("15000.01", "2026-09-30", "przelew")).GetProperty("ostrzezenia");
        ostrzezenia.GetArrayLength().ShouldBe(1);
        ostrzezenia[0].GetString()!.ShouldContain("nie jest kosztem");
        ostrzezenia[0].GetString()!.ShouldContain("ZAW-NR");
        (await ZaplacAsync("15000", "2026-09-30", "przelew")).GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);

        // Podmiot nieczynny: wykaz nie zawiera jego rachunków, więc nie ma podejrzanego rachunku.
        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        factory.Rejestry.Status = StatusWykazu.Zwolniony;
        Tekst(await SprawdzAsync(s, s.Rachunki), "kodStatusu").ShouldBe(StatusWykazu.Zwolniony);
        (await StatusRachunkuAsync(s)).ShouldBe("BezPodatnikaCzynnego");
        (await KartaAsync(s)).GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Niedostepnosc_nie_jest_wynikiem_negatywnym()
    {
        var s = await SetupAsync();
        factory.Rejestry.Blad = WeryfikacjeBledy.Niedostepna;
        var pierwsza = await SprawdzAsync(s, s.Rachunki);
        (Tekst(pierwsza, "wynik"), Tekst(pierwsza, "zrodlo"), Tekst(pierwsza, "powod")).ShouldBe(("Nieustalony", "Brak", "weryfikacja.niedostepna"));
        (await StatusRachunkuAsync(s)).ShouldBe("DoWeryfikacji");

        factory.Rejestry.Blad = null;
        await SprawdzAsync(s, s.Rachunki);
        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        factory.Rejestry.Blad = WeryfikacjeBledy.Niedostepna;
        var starsza = await SprawdzAsync(s, s.Rachunki);
        (Tekst(starsza, "wynik"), Tekst(starsza, "zrodlo"), starsza.GetProperty("nieaktualna").GetBoolean()).ShouldBe(("Potwierdzony", "Cache", true));
        (await StatusRachunkuAsync(s)).ShouldBe("NaWykazie");
    }

    [Fact]
    public async Task Limit_uslugi_zatrzymuje_pytania_do_konca_dnia()
    {
        var s = await SetupAsync();
        factory.Rejestry.Blad = WeryfikacjeBledy.Limit;
        Tekst(await SprawdzAsync(s, $"{s.Baza}/weryfikacje/biala-lista"), "powod").ShouldBe("weryfikacja.limit");
        factory.Rejestry.Blad = null;
        var przed = factory.Rejestry.Wywolania;
        Tekst(await SprawdzAsync(s, $"{s.Baza}/weryfikacje/biala-lista"), "powod").ShouldBe("weryfikacja.limit");
        factory.Rejestry.Wywolania.ShouldBe(przed);
        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        Tekst(await SprawdzAsync(s, $"{s.Baza}/weryfikacje/biala-lista"), "wynik").ShouldBe("Potwierdzony");
    }

    [Fact]
    public async Task Vies_status_i_ostrzezenie_na_zakupie()
    {
        var s = await SetupAsync();
        factory.Rejestry.Wazny = false;
        factory.Rejestry.Status = StatusWykazu.NieFiguruje;
        var vies = await SprawdzAsync(s, $"{s.Baza}/weryfikacje/vies");
        (Tekst(vies, "wynik"), Tekst(vies, "identyfikator")).ShouldBe(("Niepotwierdzony", "PL" + s.Nip));
        factory.Rejestry.OstatniPytajacy.ShouldBeNull();
        (await KartaAsync(s)).GetProperty("ostrzezenia")[0].GetString()!.ShouldContain("VIES");

        await SprawdzAsync(s, $"{s.Baza}/weryfikacje/biala-lista");
        var zakup = await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = "F/1", dataWystawienia = "2026-09-30", kontrahentId = s.Id,
            pozycje = new[] { new { opis = "Usługa", kategoria = "uslugi_obce", netto = "100", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created);
        var szczegoly = await s.Api.GetJsonAsync($"/api/v1/zakupy/{zakup.GetProperty("id").GetGuid()}", s.Owner);
        szczegoly.ToString().ShouldContain("zakup.ostrzezenie.dostawca_nieczynny_vat");
    }

    [Fact]
    public async Task Numer_niepotwierdzony_w_vies_ostrzega_na_fakturze_dla_nabywcy_z_ue()
    {
        var s = await SetupAsync();
        var adres = new { ulica = "Weg", nrBudynku = "2", kodPocztowy = "10115", miejscowosc = "Berlin", kraj = "DE" };
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Testowy", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, s.Owner), HttpStatusCode.OK);
        var nabywca = (await BodyAsync(await s.Api.PostAsync(Url, new { rodzaj = "podmiotZagraniczny", rodzajIdentyfikatora = "numerVatUe", identyfikator = "DE123456788", nazwa = "Kunde", kraj = "DE", adres, dostawca = false, odbiorca = true }, s.Owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        object Dane(string stawka) => new { dataWystawienia = "2026-10-05", dataSprzedazy = "2026-10-05", kontrahentId = nabywca, pozycje = new[] { new { nazwa = "Towar", jednostka = "szt", ilosc = "1", cenaJednostkowa = "100", stawkaVat = stawka } } };
        async Task<string> OstrzezeniaAsync(string stawka) => (await BodyAsync(await s.Api.PostAsync("/api/v1/faktury/przelicz", Dane(stawka), s.Owner), HttpStatusCode.OK)).GetProperty("ostrzezenia").ToString();

        const string kod = "faktura.ostrzezenie.vies_niepotwierdzony";
        (await OstrzezeniaAsync("wdt")).ShouldNotContain(kod);
        factory.Rejestry.Wazny = false;
        await SprawdzAsync(s, $"{Url}/{nabywca}/weryfikacje/vies");
        (await OstrzezeniaAsync("wdt")).ShouldContain(kod);
        (await OstrzezeniaAsync("23")).ShouldNotContain(kod);
        var szkic = (await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", Dane("wdt"), s.Owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await s.Api.GetJsonAsync($"/api/v1/faktury/{szkic}", s.Owner)).ToString().ShouldContain(kod);
    }

    [Fact]
    public async Task Podpowiedz_danych_i_akcje()
    {
        var s = await SetupAsync();
        var p = await s.Api.GetJsonAsync($"/api/v1/weryfikacje/podmiot?nip={s.Nip}", s.Owner);
        (Tekst(p, "nazwa"), Tekst(p, "status"), p.GetProperty("znaleziony").GetBoolean()).ShouldBe(("Firma Testowa", "Czynny", true));
        var karta = (await s.Api.GetJsonAsync(s.Baza, s.Owner)).ToString();
        karta.ShouldContain("sprawdz-wykaz");
        karta.ShouldContain("Sprawdź w VIES");
        (await s.Api.GetJsonAsync($"{Url}/weryfikacje/metadane-listy", s.Owner)).ToString().ShouldContain("Identyfikator zapytania");
    }

    [Fact]
    public async Task Dowod_jest_niezmienny_i_znika_z_niego_numer_po_anonimizacji()
    {
        var s = await SetupAsync();
        await SprawdzAsync(s, s.Rachunki);
        foreach (var sql in new[] { "UPDATE weryfikacje_kontrahentow SET wynik = 'Niepotwierdzony'", "DELETE FROM weryfikacje_kontrahentow", "UPDATE weryfikacje_kontrahentow SET identyfikator = '1'" })
        {
            (await Should.ThrowAsync<PostgresException>(() => SqlAsync(sql, s, factory.AppConnectionString))).SqlState.ShouldBe("42501", sql);
        }

        var eksport = await s.Api.GetJsonAsync($"/api/v1/rodo/kontrahenci/{s.Id}/dane", s.Owner);
        eksport.GetProperty("dane").GetProperty("weryfikacje").GetArrayLength().ShouldBe(1);
        await BodyAsync(await s.Api.PostAsync($"/api/v1/rodo/kontrahenci/{s.Id}/anonimizuj", null, s.Owner), HttpStatusCode.OK);
        (await SqlAsync("SELECT identyfikator || coalesce(rachunek_maskowany, '-') || wynik FROM weryfikacje_kontrahentow", s)).ShouldBe("[zanonimizowano]-Potwierdzony");
    }

    [Fact]
    public async Task Codzienne_sprawdzanie_obejmuje_rachunki_bez_wyniku_i_konczy_gdy_usluga_nie_odpowiada()
    {
        var s = await SetupAsync();
        await RunAsync();
        (await StatusRachunkuAsync(s)).ShouldBe("NaWykazie");

        // Następnego dnia rachunek z wynikiem i bez długu wobec kontrahenta nie jest sprawdzany ponownie.
        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        await RunAsync();
        (await s.Api.GetJsonAsync($"{s.Baza}/weryfikacje", s.Owner)).GetArrayLength().ShouldBe(1);

        await BodyAsync(await s.Api.PostAsync("/api/v1/rozrachunki", new { rodzaj = "Zobowiazanie", numer = "D/1", dataDokumentu = "2026-10-01", kwota = "10", kontrahentId = s.Id }, s.Owner), HttpStatusCode.Created);
        factory.Rejestry.Przypisany = false;
        await RunAsync();
        (await StatusRachunkuAsync(s)).ShouldBe("SpozaWykazu");

        // Zmiana statusu trafia do osób wpisujących zapłaty; podgląd firmy jej nie dostaje, a kolejny dzień bez zmiany nie powtarza powiadomienia.
        async Task<List<JsonElement>> PowiadomieniaAsync(string token) =>
            [.. (await s.Api.GetJsonAsync("/api/v1/powiadomienia", token)).EnumerateArray().Where(p => Tekst(p, "typ") == "kontrahenci.rachunek")];
        await factory.DrainOutboxAsync();
        var powiadomienie = (await PowiadomieniaAsync(s.Owner)).ShouldHaveSingleItem();
        (Tekst(powiadomienie, "link"), Tekst(powiadomienie, "poziom")).ShouldBe(($"/kontrahenci/{s.Id}", "Pilne"));
        Tekst(powiadomienie, "tresc")!.ShouldNotContain("109010140000071219812874");
        (await PowiadomieniaAsync(s.Viewer)).ShouldBeEmpty();
        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        await RunAsync();
        await factory.DrainOutboxAsync();
        (await PowiadomieniaAsync(s.Owner)).Count.ShouldBe(1);

        factory.TimeProvider.Advance(TimeSpan.FromDays(1));
        factory.Rejestry.Blad = WeryfikacjeBledy.Niedostepna;
        (await RunAsync()).ShouldBe(0);
        (await StatusRachunkuAsync(s)).ShouldBe("SpozaWykazu");
    }

    private async Task<int> RunAsync()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ReweryfikacjaRachunkow>().RunOnceAsync(TestContext.Current.CancellationToken);
    }
}

/// <summary>Ustawienie domyślne: połączenie wyłączone, żadne pytanie nie wychodzi.</summary>
public sealed class WeryfikacjeWylaczoneTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Bez_wlaczenia_nic_nie_pyta_i_nic_nie_zapisuje()
    {
        var api = new AuthApi(factory);
        var (_, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var id = await ZalacznikiTestData.CreateKontrahentAsync(api, owner, "Dostawca", "5260250274");
        foreach (var url in new[] { "biala-lista", "vies" })
        {
            using var r = await api.PostAsync($"/api/v1/kontrahenci/{id}/weryfikacje/{url}", new { }, owner);
            r.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).ShouldContain("weryfikacja.wylaczona");
        }

        using (var scope = factory.Services.CreateScope())
        {
            (await scope.ServiceProvider.GetRequiredService<ReweryfikacjaRachunkow>().RunOnceAsync(TestContext.Current.CancellationToken)).ShouldBe(0);
        }

        factory.Rejestry.Wywolania.ShouldBe(0);
        (await api.GetJsonAsync($"/api/v1/kontrahenci/{id}/weryfikacje", owner)).GetArrayLength().ShouldBe(0);
    }
}
