using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07b-1 (ADR-070): zestawienie sprzedaży z wpisem zbiorczym, raporty fiskalne z korektami, faktury kasowe i metoda kasowa.</summary>
public sealed class EwidencjeKpirTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Ewidencje = "/api/v1/kpir/ewidencje";
    private const string Faktury = "/api/v1/kpir/faktury-kasowe";
    private const string Metoda = "/api/v1/kpir/metoda-kasowa";

    private static object Zestawienie(int miesiac, params object[] pozycje) => new { rodzaj = "ZestawienieSprzedazy", rok = 2026, miesiac, pozycje };

    private static object Kasa(int miesiac, params object[] pozycje) => new { rodzaj = "KasaRejestrujaca", rok = 2026, miesiac, pozycje };

    private static object Sprzedaz(string data, string kwota) => new { rodzaj = "sprzedaz_nieudokumentowana_faktura", data, kwota };

    private static object Faktura(string numer = "FV/1/2026", string kwota = "1230.00", params object[] uregulowania) =>
        new { dataWystawienia = "2026-01-15", numer, kontrahent = "ABC sp. z o.o.", kwotaNaleznosci = kwota, uregulowania };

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

    private static async Task<JsonElement> UtworzAsync(AuthApi api, string token, string sciezka, object dane)
    {
        using var response = await api.PostAsync(sciezka, dane, token);
        return await JsonAsync(response, HttpStatusCode.Created);
    }

    [Fact]
    public async Task Authz_brak_tokena_brak_firmy_rola_i_obca_firma()
    {
        var (api, owner, viewer, accountant, other, bezFirmy) = await SetupAsync();
        var id = (await UtworzAsync(api, owner, Ewidencje, Zestawienie(1, Sprzedaz("2026-01-05", "100")))).GetProperty("id").GetGuid();
        var fid = (await UtworzAsync(api, owner, Faktury, Faktura())).GetProperty("id").GetGuid();

        foreach (var sciezka in new[] { $"{Ewidencje}?rok=2026", $"{Faktury}?rok=2026", $"{Metoda}/2026" })
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
        }

        (await api.StatusOfAsync(HttpMethod.Post, Ewidencje, string.Empty, Zestawienie(2))).ShouldBe(HttpStatusCode.Unauthorized);

        foreach (var sciezka in new[]
        {
            $"{Ewidencje}?rok=2026", $"{Ewidencje}/{id}", $"{Ewidencje}/{id}/akcje", $"{Ewidencje}/rodzaje-pozycji", $"{Ewidencje}/metadane-formularza", $"{Ewidencje}/metadane-listy",
            $"{Faktury}?rok=2026", $"{Faktury}/{fid}", $"{Faktury}/{fid}/akcje", $"{Faktury}/metadane-formularza", $"{Faktury}/metadane-listy", $"{Metoda}/2026",
        })
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, viewer)).ShouldBe(HttpStatusCode.OK, sciezka);
        }

        (await api.StatusOfAsync(HttpMethod.Post, Ewidencje, viewer, Zestawienie(2))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Ewidencje}/{id}", viewer, Zestawienie(1))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Ewidencje}/{id}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Ewidencje}/{id}/wpisz-do-ksiegi", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, Faktury, viewer, Faktura("FV/2"))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Faktury}/{fid}", viewer, Faktura())).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Faktury}/{fid}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Metoda}/2026", viewer, new { przychodPoprzedniegoRoku = "1", kontynuacja = true })).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Metoda}/2026", viewer)).ShouldBe(HttpStatusCode.Forbidden);

        (await api.StatusOfAsync(HttpMethod.Post, Ewidencje, accountant, Kasa(1))).ShouldBe(HttpStatusCode.Created);
        (await api.StatusOfAsync(HttpMethod.Post, Faktury, accountant, Faktura("FV/9"))).ShouldBe(HttpStatusCode.Created);

        // Obca firma: 404 jak dla nieistniejącego zasobu, puste listy.
        (await api.StatusOfAsync(HttpMethod.Get, $"{Ewidencje}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Ewidencje}/{id}", other, Zestawienie(1))).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Ewidencje}/{id}/wpisz-do-ksiegi", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Ewidencje}/{id}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Faktury}/{fid}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Faktury}/{fid}", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync($"{Ewidencje}?rok=2026", other)).GetArrayLength().ShouldBe(0);
        (await api.GetJsonAsync($"{Faktury}?rok=2026", other)).GetArrayLength().ShouldBe(0);
        (await api.StatusOfAsync(HttpMethod.Post, Ewidencje, other, Zestawienie(1))).ShouldBe(HttpStatusCode.Created);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Metoda}/2026", owner, new { przychodPoprzedniegoRoku = "1", kontynuacja = true })).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync($"{Metoda}/2026", other)).GetProperty("stosowana").GetBoolean().ShouldBeFalse();
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Metoda}/2026", other)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Walidacja_ewidencji_faktur_i_metody_kasowej()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        using (var zly = await api.PostAsync(Ewidencje, new { rodzaj = "Inny", rok = 1999, miesiac = 13 }, owner))
        {
            var blad = await JsonAsync(zly, HttpStatusCode.BadRequest);
            blad.GetProperty("errors").EnumerateObject().Select(p => p.Name.Split('.')[^1].ToLowerInvariant()).ShouldBe(["rodzaj", "rok", "miesiac"], ignoreOrder: true);
        }

        using (var zlaPozycja = await api.PostAsync(Ewidencje, Kasa(2, new { rodzaj = "korekta_raportu_fiskalnego", data = "2026-02-03", kwota = "10" }), owner))
        {
            (await JsonAsync(zlaPozycja, HttpStatusCode.BadRequest)).GetProperty("code").GetString().ShouldBe("kpir.ewidencja_niepoprawna");
        }

        var id = (await UtworzAsync(api, owner, Ewidencje, Zestawienie(3))).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, Ewidencje, owner, Zestawienie(3))).ShouldBe(HttpStatusCode.Conflict);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Ewidencje}/{id}", owner, Zestawienie(4))).ShouldBe(HttpStatusCode.BadRequest);
        using (var pusta = await api.PostAsync($"{Ewidencje}/{id}/wpisz-do-ksiegi", null, owner))
        {
            (await JsonAsync(pusta, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.ewidencja_pusta");
        }

        (await api.StatusOfAsync(HttpMethod.Post, Faktury, owner, Faktura("FV/1", "100", new { data = "2026-02-01", kwota = "150" }))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Faktury, owner, Faktura("FV/1"))).ShouldBe(HttpStatusCode.Created);
        (await api.StatusOfAsync(HttpMethod.Post, Faktury, owner, Faktura("FV/1"))).ShouldBe(HttpStatusCode.Conflict);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Faktury}?rok=1999", owner)).ShouldBe(HttpStatusCode.BadRequest);

        using (var limit = await api.SendAsync(HttpMethod.Put, $"{Metoda}/2026", new { przychodPoprzedniegoRoku = "2000000.01", dataOswiadczenia = "2026-02-01", kontynuacja = false }, owner))
        {
            (await JsonAsync(limit, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.metoda_kasowa_limit");
        }

        (await api.StatusOfAsync(HttpMethod.Put, $"{Metoda}/2026", owner, new { przychodPoprzedniegoRoku = "1", dataOswiadczenia = "2026-02-21", kontynuacja = false }))
            .ShouldBe(HttpStatusCode.UnprocessableEntity);
        // P-12: na 2025 r. reguła z Dz.U. 2024 poz. 1593 (limit 1 000 000 zł); przed 2025 r. art. 14c nie obowiązywał — brak reguły.
        using (var limit2025 = await api.SendAsync(HttpMethod.Put, $"{Metoda}/2025", new { przychodPoprzedniegoRoku = "1000000.01", kontynuacja = true }, owner))
        {
            (await JsonAsync(limit2025, HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("kpir.metoda_kasowa_limit");
        }

        (await api.StatusOfAsync(HttpMethod.Put, $"{Metoda}/2024", owner, new { przychodPoprzedniegoRoku = "1", kontynuacja = true })).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Metoda}/2026", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Zestawienie_sprzedazy_ma_numeracje_ciagla_od_poczatku_roku()
    {
        // P-13 (decyzja właściciela 2026-12-17): Lp zestawienia ciągła od początku roku, także po dopisaniu wcześniejszego miesiąca.
        var (api, owner, _, _, _, _) = await SetupAsync();
        await UtworzAsync(api, owner, Ewidencje, Zestawienie(1, Sprzedaz("2026-01-05", "10"), Sprzedaz("2026-01-07", "20")));
        var marzec = await UtworzAsync(api, owner, Ewidencje, Zestawienie(3, Sprzedaz("2026-03-02", "5")));
        marzec.GetProperty("pozycje")[0].GetProperty("lp").GetInt32().ShouldBe(3);

        var luty = await UtworzAsync(api, owner, Ewidencje, Zestawienie(2, Sprzedaz("2026-02-02", "1"), Sprzedaz("2026-02-03", "2")));
        luty.GetProperty("pozycje")[1].GetProperty("lp").GetInt32().ShouldBe(4);
        var marzecPo = await api.GetJsonAsync($"{Ewidencje}/{marzec.GetProperty("id").GetGuid()}", owner);
        marzecPo.GetProperty("pozycje")[0].GetProperty("lp").GetInt32().ShouldBe(5);

        using var wpis = await api.PostAsync($"{Ewidencje}/{marzec.GetProperty("id").GetGuid()}/wpisz-do-ksiegi", null, owner);
        var po = await JsonAsync(wpis, HttpStatusCode.OK);
        po.GetProperty("pozycje")[0].GetProperty("lp").GetInt32().ShouldBe(5);
        var zapis = await api.GetJsonAsync($"/api/v1/kpir/wpisy/{po.GetProperty("wpisyKpir")[0].GetGuid()}", owner);
        var dane = zapis.TryGetProperty("data", out var d) ? d : zapis;
        dane.GetProperty("teksty").GetProperty("opis_zdarzenia").GetString()!.ShouldContain("poz. 5");
    }

    [Fact]
    public async Task Zestawienie_sprzedazy_wpisuje_jedna_pozycja_na_koniec_miesiaca_a_zamkniety_miesiac_jest_chroniony()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var e = await UtworzAsync(api, owner, Ewidencje, Zestawienie(2, Sprzedaz("2026-02-10", "300.50"), Sprzedaz("2026-02-02", "99.50")));
        var id = e.GetProperty("id").GetGuid();
        Dec(e.GetProperty("suma")).ShouldBe(400m);
        e.GetProperty("pozycje")[0].GetProperty("data").GetString().ShouldBe("2026-02-02");

        // Dopisanie pozycji (zapis raz dziennie — § 18) przez zmianę ewidencji.
        using (var zmiana = await api.SendAsync(HttpMethod.Put, $"{Ewidencje}/{id}", Zestawienie(2, Sprzedaz("2026-02-10", "300.50"), Sprzedaz("2026-02-02", "99.50"), Sprzedaz("2026-02-27", "100")), owner))
        {
            Dec((await JsonAsync(zmiana, HttpStatusCode.OK)).GetProperty("suma")).ShouldBe(500m);
        }

        using var wpis = await api.PostAsync($"{Ewidencje}/{id}/wpisz-do-ksiegi", null, owner);
        var po = await JsonAsync(wpis, HttpStatusCode.OK);
        po.GetProperty("status").GetString().ShouldBe("Wpisana");
        var wpisy = po.GetProperty("wpisyKpir").EnumerateArray().Select(w => w.GetGuid()).ToList();
        wpisy.Count.ShouldBe(1);

        var zapis = await api.GetJsonAsync($"/api/v1/kpir/wpisy/{wpisy[0]}", owner);
        var dane = zapis.TryGetProperty("data", out var d) ? d : zapis;
        dane.GetProperty("dataZdarzenia").GetString().ShouldBe("2026-02-28");
        dane.GetProperty("zbiorczy").GetBoolean().ShouldBeTrue();
        Dec(dane.GetProperty("kwoty").GetProperty("przychod_sprzedaz")).ShouldBe(500m);
        dane.GetProperty("teksty").GetProperty("opis_zdarzenia").GetString()!.ShouldContain("2026-02");

        // Wpisana: bez zmian i ponownego wpisu; akcje zablokowane z powodem.
        (await api.StatusOfAsync(HttpMethod.Put, $"{Ewidencje}/{id}", owner, Zestawienie(2))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Ewidencje}/{id}/wpisz-do-ksiegi", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        var akcje = await api.GetJsonAsync($"{Ewidencje}/{id}/akcje", owner);
        akcje.GetProperty("_actions").EnumerateArray().All(a => !a.GetProperty("enabled").GetBoolean()).ShouldBeTrue();

        // Usunięcie zapisu z bufora zwalnia ewidencję; po zamknięciu miesiąca ewidencji nie zmienia się ani nie wpisuje.
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/kpir/wpisy/{wpisy[0]}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Ewidencje}/{id}", owner, Zestawienie(2, Sprzedaz("2026-02-02", "10")))).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/2/zamknij", owner)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Ewidencje}/{id}/wpisz-do-ksiegi", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Ewidencje}/{id}", owner, Zestawienie(2))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Ewidencje}/{id}", owner)).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Post, Ewidencje, owner, Kasa(2))).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Raporty_fiskalne_i_korekta_ze_znakiem_minus_tworza_osobne_zapisy()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var e = await UtworzAsync(api, owner, Ewidencje, Kasa(
            3,
            new { rodzaj = "raport_fiskalny_dobowy", data = "2026-03-02", kwota = "1000", numer = "RD/1" },
            new { rodzaj = "raport_fiskalny_dobowy", data = "2026-03-03", kwota = "500", numer = "RD/2" },
            new { rodzaj = "korekta_raportu_fiskalnego", data = "2026-03-04", kwota = "120", numer = "DW/1", oznaczenieRaportu = "RD/1", przyczyna = "Zwrot towaru" }));
        Dec(e.GetProperty("suma")).ShouldBe(1380m);
        (await api.GetJsonAsync($"{Ewidencje}?rok=2026&rodzaj=KasaRejestrujaca", owner)).GetArrayLength().ShouldBe(1);
        (await api.GetJsonAsync($"{Ewidencje}?rok=2026&rodzaj=ZestawienieSprzedazy", owner)).GetArrayLength().ShouldBe(0);

        using var wpis = await api.PostAsync($"{Ewidencje}/{e.GetProperty("id").GetGuid()}/wpisz-do-ksiegi", null, owner);
        var wpisy = (await JsonAsync(wpis, HttpStatusCode.OK)).GetProperty("wpisyKpir").EnumerateArray().Select(w => w.GetGuid()).ToList();
        wpisy.Count.ShouldBe(3);
        var kwoty = new List<decimal>();
        foreach (var w in wpisy)
        {
            var z = await api.GetJsonAsync($"/api/v1/kpir/wpisy/{w}", owner);
            kwoty.Add(Dec((z.TryGetProperty("data", out var d) ? d : z).GetProperty("kwoty").GetProperty("przychod_sprzedaz")));
        }

        kwoty.ShouldBe([1000m, 500m, -120m]);
    }

    [Fact]
    public async Task Faktury_kasowe_i_metoda_kasowa_happy_path()
    {
        var (api, owner, _, _, _, _) = await SetupAsync();
        var f = await UtworzAsync(api, owner, Faktury, Faktura("FV/7/2026", "1230", new { data = "2026-02-01", kwota = "1000" }));
        f.GetProperty("status").GetString().ShouldBe("CzesciowoUregulowana");
        f.GetProperty("terminPrzychodu").GetString().ShouldBe("2028-01-15");
        f.GetProperty("uregulowania")[0].GetProperty("dataPrzychodu").GetString().ShouldBe("2026-02-01");

        using (var zmiana = await api.SendAsync(
            HttpMethod.Put, $"{Faktury}/{f.GetProperty("id").GetGuid()}",
            Faktura("FV/7/2026", "1230", new { data = "2026-02-01", kwota = "1000" }, new { data = "2028-06-01", kwota = "230" }), owner))
        {
            var po = await JsonAsync(zmiana, HttpStatusCode.OK);
            po.GetProperty("status").GetString().ShouldBe("Uregulowana");
            po.GetProperty("dataUregulowania").GetString().ShouldBe("2028-06-01");
            po.GetProperty("uregulowania")[1].GetProperty("dataPrzychodu").GetString().ShouldBe("2028-01-15");
        }

        (await api.GetJsonAsync($"{Faktury}?rok=2026", owner)).GetArrayLength().ShouldBe(1);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Faktury}/{f.GetProperty("id").GetGuid()}", owner)).ShouldBe(HttpStatusCode.NoContent);

        var brak = await api.GetJsonAsync($"{Metoda}/2026", owner);
        brak.GetProperty("stosowana").GetBoolean().ShouldBeFalse();
        Dec(brak.GetProperty("limitPrzychodow")).ShouldBe(2_000_000m);
        brak.GetProperty("terminOswiadczenia").GetString().ShouldBe("2026-02-20");

        using (var ustaw = await api.SendAsync(HttpMethod.Put, $"{Metoda}/2026", new { przychodPoprzedniegoRoku = "150000", dataOswiadczenia = "2026-02-10", kontynuacja = false }, owner))
        {
            (await JsonAsync(ustaw, HttpStatusCode.OK)).GetProperty("stosowana").GetBoolean().ShouldBeTrue();
        }

        (await api.StatusOfAsync(HttpMethod.Put, $"{Metoda}/2026", owner, new { przychodPoprzedniegoRoku = "150000", kontynuacja = true })).ShouldBe(HttpStatusCode.OK);
        (await api.GetJsonAsync($"{Metoda}/2026", owner)).GetProperty("kontynuacja").GetBoolean().ShouldBeTrue();
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Metoda}/2026", owner)).ShouldBe(HttpStatusCode.NoContent);

        var rodzaje = await api.GetJsonAsync($"{Ewidencje}/rodzaje-pozycji?naDzien=2026-06-01", owner);
        rodzaje.EnumerateArray().Select(r => r.GetProperty("kod").GetString()).ShouldContain("korekta_raportu_fiskalnego");
        var metadane = await api.GetJsonAsync($"{Ewidencje}/metadane-formularza", owner);
        metadane.GetProperty("polaPozycji").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("oznaczenieRaportu");
    }
}
