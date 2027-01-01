using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07b-2: spis z natury, dochód roczny (przykład z objaśnienia 24), wskaźnik kosztów ubocznych, zamknięcie roku i wydruk księgi (ADR-066).</summary>
public sealed class SpisyKpirTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Spisy = "/api/v1/kpir/spisy";
    private const string Wpisy = "/api/v1/kpir/wpisy";

    private static string Kwota(decimal kwota) => kwota.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static object Pozycje(string przyczyna, string data, params object[] pozycje) => new
    {
        przyczyna,
        dataSpisu = data,
        wlasciciel = "Jan Kowalski",
        pozycje,
        uwagi = "Spis roczny",
    };

    private static object Towar(string opis, decimal ilosc, decimal cena) => new { opis, jednostkaMiary = "szt.", ilosc = Kwota(ilosc), cena = Kwota(cena), metodaWyceny = "cena_zakupu_lub_nabycia" };

    private static object Zbiorczy(string data, string opis, string kolumna, decimal kwota) => new
    {
        dataZdarzenia = data,
        zbiorczy = true,
        teksty = new Dictionary<string, string> { ["opis_zdarzenia"] = opis },
        kwoty = new Dictionary<string, string> { [kolumna] = Kwota(kwota) },
    };

    private async Task<(AuthApi Api, string Owner, string Viewer, string Accountant, string Other, string BezFirmy)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var bezFirmy = await api.RegisterAndLoginAsync();
        return (api, token, viewer.AccessToken, accountant.AccessToken, otherToken, bezFirmy.AccessToken);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static decimal Dec(JsonElement e) => e.ValueKind == JsonValueKind.String ? decimal.Parse(e.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : e.GetDecimal();

    private static async Task<JsonElement> UtworzSpisAsync(AuthApi api, string token, object dane)
    {
        using var response = await api.PostAsync(Spisy, dane, token);
        return await JsonAsync(response, HttpStatusCode.Created);
    }

    private static async Task<JsonElement> ZatwierdzAsync(AuthApi api, string token, Guid id, string zakonczenie = "2025-12-31", string wycena = "2026-01-01")
    {
        using var response = await api.PostAsync($"{Spisy}/{id}/zatwierdz", new { dataZakonczenia = zakonczenie, dataWyceny = wycena }, token);
        return await JsonAsync(response, HttpStatusCode.OK);
    }

    private static async Task ZapiszAsync(AuthApi api, string token, object dane)
    {
        using var response = await api.PostAsync(Wpisy, dane, token);
        var wpis = await JsonAsync(response, HttpStatusCode.Created);
        using var ksieguj = await api.PostAsync($"{Wpisy}/zaksieguj", new { ids = new[] { wpis.GetProperty("id").GetGuid() } }, token);
        await JsonAsync(ksieguj, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Authz_brak_tokena_brak_firmy_rola_i_obca_firma()
    {
        var (api, owner, viewer, accountant, other, bezFirmy) = await SetupAsync();
        var spis = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2025-12-31", Towar("Śruba", 10, 12.5m)));
        var id = spis.GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Get, $"{Spisy}?rok=2025", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Spisy, string.Empty, Pozycje("koniec_roku", "2025-12-31"))).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/dochod?rok=2025", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Spisy}?rok=2025", bezFirmy)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/dochod?rok=2025", bezFirmy)).ShouldBe(HttpStatusCode.Forbidden);

        // Podgląd: odczyt tak, zmiany nie.
        foreach (var sciezka in new[] { $"{Spisy}?rok=2025", $"{Spisy}/{id}", $"{Spisy}/metody-wyceny", "/api/v1/kpir/dochod?rok=2025", "/api/v1/kpir/wskaznik-kosztow-ubocznych?rok=2025" })
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, viewer)).ShouldBe(HttpStatusCode.OK, sciezka);
        }

        (await api.StatusOfAsync(HttpMethod.Post, Spisy, viewer, Pozycje("koniec_roku", "2025-12-31"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Spisy}/{id}", viewer, Pozycje("koniec_roku", "2025-12-31"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Spisy}/{id}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{id}/zatwierdz", viewer, new { dataZakonczenia = "2025-12-31", dataWyceny = "2026-01-01" })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{id}/otworz", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{id}/wpisz-do-ksiegi", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/lata/2025/zamknij", viewer, new { bezSpisu = true })).ShouldBe(HttpStatusCode.Forbidden);

        // Księgowy: sporządza spis i zamyka rok.
        (await api.StatusOfAsync(HttpMethod.Post, Spisy, accountant, Pozycje("rozpoczecie_dzialalnosci", "2025-03-01"))).ShouldBe(HttpStatusCode.Created);

        // Obca firma nie widzi spisu ani nie może go zmienić (404 jak dla nieistniejącego).
        (await api.StatusOfAsync(HttpMethod.Get, $"{Spisy}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Spisy}/{id}", other, Pozycje("koniec_roku", "2025-12-31"))).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Spisy}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{id}/zatwierdz", other, new { dataZakonczenia = "2025-12-31", dataWyceny = "2026-01-01" })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{id}/otworz", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{id}/wpisz-do-ksiegi", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync($"{Spisy}?rok=2025", other)).GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2025", other)).GetProperty("brakSpisuKoncowego").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Data_niezgodna_z_przyczyna_daje_ostrzezenie_ale_nie_blokuje_zapisu()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        async Task<string?> OstrzezenieAsync(string przyczyna, string data) =>
            (await UtworzSpisAsync(api, owner, Pozycje(przyczyna, data, Towar("Śruba", 1, 1m)))).GetProperty("ostrzezenieDaty").GetString();

        (await OstrzezenieAsync("koniec_roku", "2026-12-30"))!.ShouldContain("31.12.2026");
        (await OstrzezenieAsync("poczatek_roku", "2026-01-02"))!.ShouldContain("01.01.2026");
        (await OstrzezenieAsync("koniec_roku", "2026-12-31")).ShouldBeNull();
        (await OstrzezenieAsync("rozpoczecie_dzialalnosci", "2026-03-15")).ShouldBeNull();
    }

    [Fact]
    public async Task Walidacja_wejscia_slownikow_i_terminu_wyceny()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();

        using (var zle = await api.PostAsync(Spisy, new
        {
            przyczyna = "nieznana",
            dataSpisu = "2025-12-31",
            wlasciciel = " ",
            pozycje = new object[] { new { opis = "", jednostkaMiary = "szt.", ilosc = "0", cena = "1.00", metodaWyceny = "nie_ma" } },
        }, owner))
        {
            var blad = await JsonAsync(zle, HttpStatusCode.BadRequest);
            blad.GetProperty("code").GetString().ShouldBe("kpir.spis_niepoprawny");
            var pola = blad.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToList();
            pola.ShouldContain("przyczyna");
            pola.ShouldContain("wlasciciel");
            pola.ShouldContain("pozycje[0].opis");
            pola.ShouldContain("pozycje[0].ilosc");
            pola.ShouldContain("pozycje[0].metodaWyceny");
        }

        (await api.StatusOfAsync(HttpMethod.Post, Spisy, owner, Pozycje("koniec_roku", "1999-12-31"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Spisy}?rok=1900", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/dochod?rok=2025&wynagrodzeniaWNaturze=-1", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/wskaznik-kosztow-ubocznych?rok=2025&doMiesiaca=13", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/lata/1900/zamknij", owner, new { bezSpisu = true })).ShouldBe(HttpStatusCode.BadRequest);

        var spis = await UtworzSpisAsync(api, owner, Pozycje("spis_miesieczny", "2025-12-01", Towar("Śruba", 1, 10)));
        var id = spis.GetProperty("id").GetGuid();

        // Wycena po 14 dniach od zakończenia — § 22 ust. 7.
        using (var poTerminie = await api.PostAsync($"{Spisy}/{id}/zatwierdz", new { dataZakonczenia = "2025-12-02", dataWyceny = "2025-12-20" }, owner))
        {
            var blad = await JsonAsync(poTerminie, HttpStatusCode.UnprocessableEntity);
            blad.GetProperty("code").GetString().ShouldBe("kpir.spis_termin_wyceny");
        }

        using (var zPrzyszlosci = await api.PostAsync($"{Spisy}/{id}/zatwierdz", new { dataZakonczenia = "2025-12-02", dataWyceny = "2026-03-01" }, owner))
        {
            (await JsonAsync(zPrzyszlosci, HttpStatusCode.BadRequest)).GetProperty("code").GetString().ShouldBe("kpir.spis_daty");
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{Guid.CreateVersion7()}/zatwierdz", owner, new { dataZakonczenia = "2025-12-02", dataWyceny = "2025-12-03" })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Spisy}/{id}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Spisy}/{id}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Przeplyw_spisu_zatwierdzenie_wpis_do_ksiegi_i_otwarcie()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var dane = new
        {
            przyczyna = "koniec_roku",
            dataSpisu = "2025-12-31",
            wlasciciel = "Jan Kowalski",
            pozycje = new object[]
            {
                Towar("Śruba M8", 10, 12.5m),
                new { opis = "Palety klienta", jednostkaMiary = "szt.", ilosc = "4", obcy = true, wlasciciel = "ABC Sp. z o.o." },
                new { opis = "Kabel", jednostkaMiary = "m", ilosc = "50", cena = "2.00", metodaWyceny = "cena_rynkowa_nizsza", cenaZakupu = "3.00" },
            },
            pomniejszenieArt22p = "20.00",
        };
        var spis = await UtworzSpisAsync(api, owner, dane);
        var id = spis.GetProperty("id").GetGuid();
        Dec(spis.GetProperty("wartoscPozycji")).ShouldBe(225m);
        Dec(spis.GetProperty("wartoscSpisu")).ShouldBe(205m);
        spis.GetProperty("klauzula").GetString().ShouldBe("Spis zakończono na pozycji 3");
        spis.GetProperty("przyczynaEtykieta").GetString().ShouldBe("Na koniec roku podatkowego");

        // Zmiana w trakcie sporządzania.
        using (var zmiana = await api.SendAsync(HttpMethod.Put, $"{Spisy}/{id}", new { dane.przyczyna, dane.dataSpisu, dane.wlasciciel, dane.pozycje, pomniejszenieArt22p = "5.00" }, owner))
        {
            Dec((await JsonAsync(zmiana, HttpStatusCode.OK)).GetProperty("wartoscSpisu")).ShouldBe(220m);
        }

        // Przed zatwierdzeniem nie wpisuje się do księgi.
        using (var za_wczesnie = await api.PostAsync($"{Spisy}/{id}/wpisz-do-ksiegi", new { }, owner))
        {
            (await JsonAsync(za_wczesnie, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.spis_niezatwierdzony");
        }

        var zatwierdzony = await ZatwierdzAsync(api, owner, id);
        zatwierdzony.GetProperty("status").GetString().ShouldBe("Zatwierdzony");
        zatwierdzony.GetProperty("terminWyceny").GetString().ShouldBe("2026-01-14");

        using (var edycja = await api.SendAsync(HttpMethod.Put, $"{Spisy}/{id}", dane, owner))
        {
            (await JsonAsync(edycja, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.spis_zatwierdzony");
        }

        (await api.StatusOfAsync(HttpMethod.Delete, $"{Spisy}/{id}", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Wpis do księgi: zapis zbiorczy w buforze, wartość w kolumnie wolnej.
        Guid wpisId;
        using (var wpis = await api.PostAsync($"{Spisy}/{id}/wpisz-do-ksiegi", new { }, owner))
        {
            var zapis = await JsonAsync(wpis, HttpStatusCode.Created);
            wpisId = zapis.GetProperty("id").GetGuid();
            zapis.GetProperty("status").GetString().ShouldBe("Roboczy");
            zapis.GetProperty("zbiorczy").GetBoolean().ShouldBeTrue();
            Dec(zapis.GetProperty("kwoty").GetProperty("kolumna_wolna")).ShouldBe(220m);
            zapis.GetProperty("teksty").GetProperty("opis_zdarzenia").GetString().ShouldBe("Spis z natury na dzień 2025-12-31 (Na koniec roku podatkowego)");
        }

        using (var drugi = await api.PostAsync($"{Spisy}/{id}/wpisz-do-ksiegi", new { }, owner))
        {
            (await JsonAsync(drugi, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.spis_wpisany");
        }

        (await api.GetJsonAsync($"{Spisy}/{id}", owner)).GetProperty("wpisKpirId").GetGuid().ShouldBe(wpisId);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Spisy}/{id}/otworz", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Usunięcie zapisu z bufora uwalnia spis: można go otworzyć, poprawić i zatwierdzić ponownie.
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Wpisy}/{wpisId}", owner)).ShouldBe(HttpStatusCode.NoContent);
        using (var otwarty = await api.PostAsync($"{Spisy}/{id}/otworz", new { }, owner))
        {
            var odczyt = await JsonAsync(otwarty, HttpStatusCode.OK);
            odczyt.GetProperty("status").GetString().ShouldBe("Roboczy");
            odczyt.GetProperty("wpisKpirId").ValueKind.ShouldBe(JsonValueKind.Null);
        }

        await ZatwierdzAsync(api, owner, id);
        var lista = await api.GetJsonAsync($"{Spisy}?rok=2025", owner);
        lista.GetArrayLength().ShouldBe(1);
        lista[0].GetProperty("liczbaPozycji").GetInt32().ShouldBe(3);
    }

    [Fact]
    public async Task Spis_zerowy_nie_trafia_do_ksiegi_a_zamkniety_okres_blokuje_wpis()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var zerowy = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2025-12-31"));
        var zerowyId = zerowy.GetProperty("id").GetGuid();
        await ZatwierdzAsync(api, owner, zerowyId);
        using (var wpis = await api.PostAsync($"{Spisy}/{zerowyId}/wpisz-do-ksiegi", new { }, owner))
        {
            (await JsonAsync(wpis, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.spis_zerowy");
        }

        var spis = await UtworzSpisAsync(api, owner, Pozycje("spis_miesieczny", "2025-11-30", Towar("Śruba", 1, 10)));
        var id = spis.GetProperty("id").GetGuid();
        await ZatwierdzAsync(api, owner, id, "2025-11-30", "2025-12-05");
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2025/11/zamknij", owner)).ShouldBe(HttpStatusCode.OK);
        using var zamkniety = await api.PostAsync($"{Spisy}/{id}/wpisz-do-ksiegi", new { }, owner);
        (await JsonAsync(zamkniety, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.okres_zamkniety");
    }

    [Fact]
    public async Task Dochod_roczny_odtwarza_przyklad_z_objasnienia_24_i_wskaznik_kosztow_ubocznych()
    {
        var (api, owner, viewer, _, other, _) = await SetupAsync();

        // Remanent początkowy: spis na koniec roku poprzedniego (§ 20 ust. 2), końcowy: spis na 31.12 roku rozliczenia.
        var poczatkowy = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2024-12-31", Towar("Zapas początkowy", 1, 58_678.28m)));
        await ZatwierdzAsync(api, owner, poczatkowy.GetProperty("id").GetGuid(), "2024-12-31", "2024-12-31");
        var koncowy = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2025-12-31", Towar("Zapas końcowy", 1, 46_524.32m)));
        await ZatwierdzAsync(api, owner, koncowy.GetProperty("id").GetGuid());

        await ZapiszAsync(api, owner, Zbiorczy("2025-03-31", "Przychód ze sprzedaży", "przychod_sprzedaz", 455_600.75m));
        await ZapiszAsync(api, owner, Zbiorczy("2025-05-31", "Zakup materiałów", "zakup_towarow", 289_288.56m));
        await ZapiszAsync(api, owner, Zbiorczy("2025-05-31", "Koszty uboczne", "koszty_uboczne", 10_320.40m));
        await ZapiszAsync(api, owner, Zbiorczy("2025-07-31", "Pozostałe wydatki", "pozostale_wydatki", 78_328.09m));

        var dochod = await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2025&wynagrodzeniaWNaturze=4826.00", viewer);
        Dec(dochod.GetProperty("przychod")).ShouldBe(455_600.75m);
        Dec(dochod.GetProperty("remanentPoczatkowy").GetProperty("wartosc")).ShouldBe(58_678.28m);
        Dec(dochod.GetProperty("zakupTowarow")).ShouldBe(289_288.56m);
        Dec(dochod.GetProperty("kosztyUboczne")).ShouldBe(10_320.40m);
        Dec(dochod.GetProperty("remanentKoncowy").GetProperty("wartosc")).ShouldBe(46_524.32m);
        Dec(dochod.GetProperty("wydatki")).ShouldBe(78_328.09m);
        Dec(dochod.GetProperty("kosztyUzyskaniaPrzychodu")).ShouldBe(385_265.01m);
        Dec(dochod.GetProperty("dochod")).ShouldBe(70_335.74m);
        dochod.GetProperty("brakSpisuPoczatkowego").GetBoolean().ShouldBeFalse();
        dochod.GetProperty("brakSpisuKoncowego").GetBoolean().ShouldBeFalse();
        dochod.GetProperty("wersjaWzoru").GetString().ShouldBe("2019");
        Dec(dochod.GetProperty("wskaznikKosztowUbocznychProc")).ShouldBe(3.57m);

        // Bez wynagrodzeń w naturze dochód jest niższy o tę kwotę.
        Dec((await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2025", owner)).GetProperty("dochod")).ShouldBe(65_509.74m);

        var wskaznik = await api.GetJsonAsync("/api/v1/kpir/wskaznik-kosztow-ubocznych?rok=2025&doMiesiaca=4", owner);
        wskaznik.GetProperty("wskaznikProc").ValueKind.ShouldBe(JsonValueKind.Null);
        Dec((await api.GetJsonAsync("/api/v1/kpir/wskaznik-kosztow-ubocznych?rok=2025", owner)).GetProperty("wskaznikProc")).ShouldBe(3.57m);

        // Izolacja: inna firma nie widzi ani zapisów, ani spisów — jej dochód to zero.
        var cudzy = await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2025", other);
        Dec(cudzy.GetProperty("dochod")).ShouldBe(0m);
        cudzy.GetProperty("liczbaZapisow").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Spis_na_poczatek_roku_zastepowany_jest_przez_spis_z_konca_poprzedniego_roku()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var koniec = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2024-12-31", Towar("A", 1, 100m)));
        await ZatwierdzAsync(api, owner, koniec.GetProperty("id").GetGuid(), "2024-12-31", "2024-12-31");
        var poczatek = await UtworzSpisAsync(api, owner, Pozycje("poczatek_roku", "2025-01-01", Towar("A", 1, 999m)));
        await ZatwierdzAsync(api, owner, poczatek.GetProperty("id").GetGuid(), "2025-01-01", "2025-01-01");

        var dochod = await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2025", owner);
        Dec(dochod.GetProperty("remanentPoczatkowy").GetProperty("wartosc")).ShouldBe(100m);
        dochod.GetProperty("remanentPoczatkowy").GetProperty("przyczyna").GetString().ShouldBe("koniec_roku");
        dochod.GetProperty("brakSpisuKoncowego").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Zamkniecie_roku_wymaga_zakonczonego_roku_pustego_bufora_i_spisu()
    {
        var (api, owner, _, _, other, _) = await SetupAsync();

        using (var wTrakcie = await api.PostAsync("/api/v1/kpir/lata/2026/zamknij", new { bezSpisu = true }, owner))
        {
            (await JsonAsync(wTrakcie, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.rok_nie_zakonczony");
        }

        using (var wBuforze = await api.PostAsync(Wpisy, Zbiorczy("2025-02-10", "Bufor", "przychod_sprzedaz", 10m), owner))
        {
            await JsonAsync(wBuforze, HttpStatusCode.Created);
        }

        using (var bufor = await api.PostAsync("/api/v1/kpir/lata/2025/zamknij", new { bezSpisu = true }, owner))
        {
            (await JsonAsync(bufor, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.rok_bufor");
        }

        using (var ksieguj = await api.PostAsync($"{Wpisy}/zaksieguj", new { okres = "2025-02" }, owner))
        {
            await JsonAsync(ksieguj, HttpStatusCode.OK);
        }

        using (var bezSpisu = await api.PostAsync("/api/v1/kpir/lata/2025/zamknij", new { bezSpisu = false }, owner))
        {
            (await JsonAsync(bezSpisu, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.rok_brak_spisu");
        }

        var koncowy = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2025-12-31", Towar("Zapas", 2, 50m)));
        await ZatwierdzAsync(api, owner, koncowy.GetProperty("id").GetGuid());
        using (var ok = await api.PostAsync("/api/v1/kpir/lata/2025/zamknij", new { bezSpisu = false }, owner))
        {
            var wynik = await JsonAsync(ok, HttpStatusCode.OK);
            wynik.GetProperty("okresy").GetArrayLength().ShouldBe(12);
            wynik.GetProperty("okresy").EnumerateArray().All(o => o.GetProperty("status").GetString() == "Zamkniety").ShouldBeTrue();
            Dec(wynik.GetProperty("dochod").GetProperty("dochod")).ShouldBe(110m);
        }

        // Ponowne zamknięcie jest idempotentne; zapis w zamkniętym roku odrzucony; obca firma niezależna.
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/lata/2025/zamknij", owner, new { bezSpisu = false })).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, Wpisy, owner, Zbiorczy("2025-06-10", "Późny", "przychod_sprzedaz", 5m))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.GetJsonAsync("/api/v1/kpir/okresy?rok=2025", other))[5].GetProperty("status").GetString().ShouldBe("Otwarty");
    }

    [Fact]
    public async Task Wydruk_ksiegi_z_sumami_strony_miesiaca_i_narastajaco_oraz_eksport_csv()
    {
        var (api, owner, viewer, _, other, _) = await SetupAsync();
        for (var i = 1; i <= 7; i++)
        {
            await ZapiszAsync(api, owner, Zbiorczy($"2025-03-{i:D2}", $"Sprzedaż {i}", "przychod_sprzedaz", 100m * i));
        }

        await ZapiszAsync(api, owner, Zbiorczy("2025-04-02", "Sprzedaż kwietniowa", "przychod_sprzedaz", 1000m));

        var wynik = await WykonajAsync(api, viewer, "kpir.ksiega", new Dictionary<string, string> { ["rok"] = "2025", ["wierszeNaStronie"] = "5" });
        var kolumny = wynik.GetProperty("kolumny").EnumerateArray().Select(k => k.GetProperty("klucz").GetString()!).ToList();
        kolumny.Count.ShouldBe(18); // wzór 2019: 17 kolumn, kolumna B+R ma dwa pola
        kolumny[0].ShouldBe("lp");
        var opis = kolumny.IndexOf("opis_zdarzenia");
        var razem = kolumny.IndexOf("przychod_razem");
        var wiersze = wynik.GetProperty("wiersze").EnumerateArray().ToList();
        string Etykieta(JsonElement w) => w[opis].ValueKind == JsonValueKind.String ? w[opis].GetString()! : string.Empty;

        // 7 zapisów marca: strona 1 (5) + suma strony, strona 2 (2) + suma strony, suma miesiąca, 2 sumy narastające; potem kwiecień.
        Etykieta(wiersze[5]).ShouldBe("Suma strony 1");
        Dec(wiersze[5][razem]).ShouldBe(1500m);
        Etykieta(wiersze[8]).ShouldBe("Suma strony 2");
        Dec(wiersze[8][razem]).ShouldBe(1300m);
        Etykieta(wiersze[9]).ShouldBe("Suma miesiąca 2025-03");
        Dec(wiersze[9][razem]).ShouldBe(2800m);
        Etykieta(wiersze[10]).ShouldBe("Od początku roku do poprzedniego miesiąca");
        Dec(wiersze[10][razem]).ShouldBe(0m);
        Etykieta(wiersze[11]).ShouldBe("Razem od początku roku");
        Dec(wiersze[11][razem]).ShouldBe(2800m);
        wiersze[0][0].GetInt32().ShouldBe(1);
        var kwiecien = wiersze.First(w => Etykieta(w) == "Suma miesiąca 2025-04");
        Dec(kwiecien[razem]).ShouldBe(1000m);
        Dec(wiersze.First(w => Etykieta(w) == "Razem od początku roku" && Dec(w[razem]) == 3800m)[razem]).ShouldBe(3800m);

        // Bez sum narastających i z filtrem miesiąca.
        var tylkoKwiecien = await WykonajAsync(api, owner, "kpir.ksiega", new Dictionary<string, string> { ["rok"] = "2025", ["miesiac"] = "4", ["narastajaco"] = "false" });
        tylkoKwiecien.GetProperty("wiersze").GetArrayLength().ShouldBe(3);

        // Walidacja parametrów.
        foreach (var zle in new[] { new Dictionary<string, string>(), new() { ["rok"] = "1999" }, new() { ["rok"] = "2025.5" }, new() { ["rok"] = "2025", ["miesiac"] = "13" }, new() { ["rok"] = "2025", ["wierszeNaStronie"] = "1" } })
        {
            (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/kpir.ksiega/wykonaj", owner, new { parametry = zle })).ShouldBe(HttpStatusCode.BadRequest);
        }

        // Eksport CSV: viewer nie eksportuje, właściciel tak; obca firma widzi pustą księgę.
        var parametry = new { parametry = new Dictionary<string, string> { ["rok"] = "2025" } };
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/kpir.ksiega/eksport?format=csv", viewer, parametry)).ShouldBe(HttpStatusCode.Forbidden);
        using (var csv = await api.PostAsync("/api/v1/raporty/kpir.ksiega/eksport?format=csv", parametry, owner))
        {
            csv.StatusCode.ShouldBe(HttpStatusCode.OK);
            var tekst = await csv.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            tekst.ShouldContain("Suma miesiąca 2025-03");
            tekst.ShouldContain("2800,00");
            tekst.Split("\r\n", StringSplitOptions.RemoveEmptyEntries)[0].Split(';').Length.ShouldBe(18);
        }

        (await WykonajAsync(api, other, "kpir.ksiega", new Dictionary<string, string> { ["rok"] = "2025" })).GetProperty("wiersze").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Wydruk_spisu_i_metody_wyceny_w_jezyku_uzytkownika()
    {
        var (api, owner, viewer, _, other, _) = await SetupAsync();
        var spis = await UtworzSpisAsync(api, owner, Pozycje(
            "koniec_roku", "2025-12-31", Towar("Śruba", 10, 12.5m), new { opis = "Palety", jednostkaMiary = "szt.", ilosc = "4", obcy = true, wlasciciel = "ABC" }));
        var id = spis.GetProperty("id").GetGuid().ToString();

        var wynik = await WykonajAsync(api, viewer, "kpir.spis", new Dictionary<string, string> { ["spis"] = id });
        var wiersze = wynik.GetProperty("wiersze").EnumerateArray().ToList();
        wiersze[0][1].GetString().ShouldBe("Jan Kowalski — spis z natury na dzień 2025-12-31 (Na koniec roku podatkowego)");
        wiersze.Last()[1].GetString().ShouldBe("Spis zakończono na pozycji 2");
        wiersze.Any(w => w[1].ValueKind == JsonValueKind.String && w[1].GetString() == "Łączna wartość spisu z natury" && Dec(w[5]) == 125m).ShouldBeTrue();

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/kpir.spis/wykonaj", other, new { parametry = new Dictionary<string, string> { ["spis"] = id } })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/kpir.spis/wykonaj", owner, new { parametry = new Dictionary<string, string> { ["spis"] = "nie-guid" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/raporty/kpir.spis/wykonaj", owner, new { })).ShouldBe(HttpStatusCode.BadRequest);

        async Task<List<string>> MetodyAsync(string jezyk)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"{Spisy}/metody-wyceny?naDzien=2025-12-31", UriKind.Relative));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner);
            request.Headers.AcceptLanguage.ParseAdd(jezyk);
            using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
            var body = await JsonAsync(response, HttpStatusCode.OK);
            return [.. body.EnumerateArray().Select(m => m.GetProperty("etykieta").GetString()!)];
        }

        (await MetodyAsync("pl"))[0].ShouldBe("Cena zakupu lub nabycia");
        (await MetodyAsync("en"))[0].ShouldBe("Purchase or acquisition price");
        (await MetodyAsync("pl")).Count.ShouldBe(6);
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_spis_z_powiazaniem_z_zapisem_ksiegi()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (_, owner) = await api.CreateFirmAsync(login.AccessToken);
        var spis = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2025-12-31", Towar("Śruba", 10, 12.5m)));
        var id = spis.GetProperty("id").GetGuid();
        await ZatwierdzAsync(api, owner, id);
        using (var wpis = await api.PostAsync($"{Spisy}/{id}/wpisz-do-ksiegi", new { }, owner))
        {
            var zapis = await JsonAsync(wpis, HttpStatusCode.Created);
            using var ksieguj = await api.PostAsync($"{Wpisy}/zaksieguj", new { ids = new[] { zapis.GetProperty("id").GetGuid() } }, owner);
            await JsonAsync(ksieguj, HttpStatusCode.OK);
        }

        using var backupResponse = await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = "bardzo-dlugie-haslo-testowe-1" }, owner);
        var backup = (await JsonAsync(backupResponse, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/{backup}", owner)).GetProperty("status").GetString().ShouldBe("Gotowy");
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        var archiwum = await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        var (_, docelowy) = await api.CreateFirmAsync(login.AccessToken, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("bardzo-dlugie-haslo-testowe-1"), "haslo");
        form.Add(new ByteArrayContent(archiwum), "plik", "kopia.mkbk");
        using var restore = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy);
        restore.StatusCode.ShouldBe(HttpStatusCode.Accepted, await restore.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var restoreId = (await restore.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restoreId}", docelowy)).GetProperty("status").GetString().ShouldBe("Gotowy");

        var spisy = await api.GetJsonAsync($"{Spisy}?rok=2025", docelowy);
        spisy.GetArrayLength().ShouldBe(1);
        spisy[0].GetProperty("status").GetString().ShouldBe("Zatwierdzony");
        Dec(spisy[0].GetProperty("wartoscSpisu")).ShouldBe(125m);
        var odtworzony = await api.GetJsonAsync($"{Spisy}/{spisy[0].GetProperty("id").GetGuid()}", docelowy);
        var wpisId = odtworzony.GetProperty("wpisKpirId").GetGuid();
        (await api.GetJsonAsync($"{Wpisy}/{wpisId}", docelowy)).GetProperty("data").GetProperty("status").GetString().ShouldBe("Zaksiegowany");
        Dec((await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2025", docelowy)).GetProperty("remanentKoncowy").GetProperty("wartosc")).ShouldBe(125m);
    }

    [Fact]
    public async Task Baza_chroni_zatwierdzony_spis_nawet_przed_bezposrednim_sql()
    {
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenant, owner) = await api.CreateFirmAsync(login.AccessToken);
        var spis = await UtworzSpisAsync(api, owner, Pozycje("koniec_roku", "2025-12-31", Towar("Śruba", 10, 12.5m)));
        var id = spis.GetProperty("id").GetGuid();
        await ZatwierdzAsync(api, owner, id);

        await using var conn = new NpgsqlConnection(factory.OwnerConnectionString);
        await conn.OpenAsync(TestContext.Current.CancellationToken);
        await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
        {
            set.Parameters.AddWithValue("t", tenant.ToString());
            await set.ExecuteScalarAsync(TestContext.Current.CancellationToken);
        }

        foreach (var sql in new[]
        {
            "UPDATE kpir_spisy SET wartosc_spisu = 1, wartosc_pozycji = 1 WHERE id = @id",
            "UPDATE kpir_spisy SET pozycje = '[]'::jsonb WHERE id = @id",
            "UPDATE kpir_spisy SET data_spisu = '2025-12-30' WHERE id = @id",
            "DELETE FROM kpir_spisy WHERE id = @id",
        })
        {
            await using var cmd = new NpgsqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("id", id);
            var blad = await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
            blad.SqlState.ShouldBeOneOf("42501", "23514");
        }
    }

    private static async Task<JsonElement> WykonajAsync(AuthApi api, string token, string kod, Dictionary<string, string> parametry)
    {
        using var response = await api.PostAsync($"/api/v1/raporty/{kod}/wykonaj", new { parametry }, token);
        return await JsonAsync(response, HttpStatusCode.OK);
    }
}
