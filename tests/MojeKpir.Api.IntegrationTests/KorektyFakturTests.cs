using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Faktury korygujące (05b-1, ADR-075): authz, walidacja, różnice, łańcuch korekt, numeracja, księgowanie różnicy do KPiR.</summary>
public sealed class KorektyFakturTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/faktury";
    private static readonly string[] TypyFv = ["FV"];
    private static readonly string[] TypyKorekt = ["FVK"];

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static object Dane(Guid kontrahent, string cena = "100", string? przyczyna = null, string dataWystawienia = "2026-12-18", string ilosc = "2", bool aktualizuj = false, string? opis = null) => new
    {
        dataWystawienia,
        dataSprzedazy = "2026-12-15",
        kontrahentId = kontrahent,
        pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc, cenaJednostkowa = cena, stawkaVat = "23" } },
        przyczynaKorektyKod = przyczyna,
        przyczynaKorektyOpis = opis,
        aktualizujNabywce = aktualizuj,
    };

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, Guid Kontrahent, Guid Faktura)> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, token), HttpStatusCode.OK);
        var kontrahent = (await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", Kontrahent("Krzywa"), token), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, token), HttpStatusCode.Created);
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "KOR", nazwa = "Korekty", typyDokumentow = TypyKorekt, wzorzec = "KOR/{NR}/{RRRR}", reset = "roczny" }, token), HttpStatusCode.Created);
        var id = (await BodyAsync(await api.PostAsync(Url, Dane(kontrahent), token), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/korekty", token)).ShouldBe(HttpStatusCode.UnprocessableEntity); // szkic
        await BodyAsync(await api.PostAsync($"{Url}/{id}/wystaw", null, token), HttpStatusCode.OK);
        return (api, token, viewer.AccessToken, otherToken, kontrahent, id);
    }

    private static object Kontrahent(string ulica) => new
    {
        rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
        adres = new { ulica, nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
    };

    [Fact]
    public async Task Authz_i_obca_firma()
    {
        var (api, _, viewer, other, _, id) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/korekty", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/korekty", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/korekty", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/korekty", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/korekty", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/korekty", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}?typ=FVK", other, Dane(Guid.Empty))).ShouldBe(HttpStatusCode.BadRequest); // korekta nie powstaje zwykłym tworzeniem
    }

    [Fact]
    public async Task Lancuch_korekt_liczy_roznice_nadaje_numery_i_ksieguje_roznice()
    {
        var (api, owner, _, _, kontrahent, id) = await SetupAsync();
        var szkic = await BodyAsync(await api.PostAsync($"{Url}/{id}/korekty", null, owner), HttpStatusCode.Created);
        var k1 = szkic.GetProperty("id").GetGuid();
        szkic.GetProperty("typDokumentu").GetString().ShouldBe("FVK");
        szkic.GetProperty("korekta").GetProperty("korygowanyNumer").GetString().ShouldBe("FV/1/2026");
        (await BodyAsync(await api.PostAsync($"{Url}/{id}/korekty", null, owner), HttpStatusCode.Conflict)).GetProperty("code").GetString().ShouldBe("faktura.korekta_w_toku");
        (await BodyAsync(await api.PostAsync($"{Url}/{k1}/wystaw", null, owner), HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("przyczynaKorektyKod", out _).ShouldBeTrue();
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{k1}", owner, Dane(kontrahent, "80", "nieznana", "2026-12-20"))).ShouldBe(HttpStatusCode.BadRequest);

        // Podgląd istniejącej korekty liczy różnicę i niczego nie zapisuje.
        Dec(await BodyAsync(await api.PostAsync($"{Url}/przelicz?id={k1}", Dane(kontrahent, "50", "opust", "2026-12-20"), owner), HttpStatusCode.OK), "nettoRazem").ShouldBe(-100m);

        var zmieniona = await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{k1}", Dane(kontrahent, "80", "opust", "2026-12-20"), owner), HttpStatusCode.OK);
        (Dec(zmieniona, "nettoRazem"), Dec(zmieniona, "vatRazem"), Dec(zmieniona, "bruttoRazem")).ShouldBe((-40m, -9.20m, -49.20m));
        zmieniona.GetProperty("korekta").GetProperty("charakter").GetString().ShouldBe("Nastepcza");
        Dec(zmieniona.GetProperty("korekta"), "bruttoPo").ShouldBe(196.80m);
        (await BodyAsync(await api.PostAsync($"{Url}/{k1}/wystaw", null, owner), HttpStatusCode.OK)).GetProperty("numer").GetString().ShouldBe("KOR/1/2026");
        (await api.StatusOfAsync(HttpMethod.Put, $"{Url}/{k1}", owner, Dane(kontrahent, "70", "opust", "2026-12-20"))).ShouldBe(HttpStatusCode.UnprocessableEntity);

        // Korekta korekty: błąd pierwotny wraca do daty przychodu faktury pierwotnej.
        var k2 = (await BodyAsync(await api.PostAsync($"{Url}/{k1}/korekty", null, owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{k2}", Dane(kontrahent, "90", "pomylka", "2026-12-20"), owner), HttpStatusCode.OK);
        Dec(await BodyAsync(await api.PostAsync($"{Url}/{k2}/wystaw", null, owner), HttpStatusCode.OK), "nettoRazem").ShouldBe(20m);
        var lista = (await api.GetJsonAsync($"{Url}/{id}/korekty", owner)).EnumerateArray().ToList();
        lista.Select(k => k.GetProperty("nrKorekty").GetInt32()).ShouldBe([1, 2]);

        await factory.DrainOutboxAsync();
        var wpisy = (await api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026&miesiac=12", owner)).GetProperty("items").EnumerateArray()
            .Where(w => w.GetProperty("regulaZrodlowa").GetString() == "faktura.korekta_sprzedazy")
            .ToDictionary(w => w.GetProperty("dokumentZrodlowyId").GetGuid());
        wpisy.Count.ShouldBe(2);
        (Dec(wpisy[k1].GetProperty("kwoty"), "przychod_sprzedaz"), wpisy[k1].GetProperty("dataZdarzenia").GetString()).ShouldBe((-40m, "2026-12-20"));
        (Dec(wpisy[k2].GetProperty("kwoty"), "przychod_sprzedaz"), wpisy[k2].GetProperty("dataZdarzenia").GetString()).ShouldBe((20m, "2026-12-15"));
    }

    [Fact]
    public async Task Korekta_danych_nabywcy_przepisuje_kartoteke_tylko_na_zadanie_i_nie_trafia_do_ksiegi()
    {
        var (api, owner, _, _, kontrahent, id) = await SetupAsync();
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"/api/v1/kontrahenci/{kontrahent}", Kontrahent("Nowa"), owner), HttpStatusCode.OK);
        var k = (await BodyAsync(await api.PostAsync($"{Url}/{id}/korekty", null, owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();

        var bez = await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{k}", Dane(kontrahent, przyczyna: "pomylka", dataWystawienia: "2026-12-20"), owner), HttpStatusCode.OK);
        bez.GetProperty("nabywca").GetProperty("adresL1").GetString().ShouldBe("Krzywa 2");
        (await BodyAsync(await api.PostAsync($"{Url}/{k}/wystaw", null, owner), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("faktura.korekta_bez_zmian");

        var z = await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{k}", Dane(kontrahent, przyczyna: "pomylka", dataWystawienia: "2026-12-20", aktualizuj: true), owner), HttpStatusCode.OK);
        z.GetProperty("nabywca").GetProperty("adresL1").GetString().ShouldBe("Nowa 2");
        z.GetProperty("korekta").GetProperty("nabywcaPrzed").GetProperty("adresL1").GetString().ShouldBe("Krzywa 2");
        Dec(await BodyAsync(await api.PostAsync($"{Url}/{k}/wystaw", null, owner), HttpStatusCode.OK), "bruttoRazem").ShouldBe(0m);
        await factory.DrainOutboxAsync();
        (await api.GetJsonAsync("/api/v1/kpir/autoksiegowanie", owner)).EnumerateArray().ShouldAllBe(r => r.GetProperty("dokumentId").GetGuid() != k);
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_lancuch_korekt_z_nowymi_powiazaniami()
    {
        var (api, owner, _, _, kontrahent, id) = await SetupAsync();
        for (var i = 1; i <= 2; i++)
        {
            var k = (await BodyAsync(await api.PostAsync($"{Url}/{id}/korekty", null, owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
            await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{k}", Dane(kontrahent, $"{100 - (i * 10)}", "opust", "2026-12-20"), owner), HttpStatusCode.OK);
            await BodyAsync(await api.PostAsync($"{Url}/{k}/wystaw", null, owner), HttpStatusCode.OK);
        }

        var backup = (await BodyAsync(await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = "bardzo-dlugie-haslo-testowe-1" }, owner), HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        plik.StatusCode.ShouldBe(HttpStatusCode.OK);
        var archiwum = await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);

        var (_, docelowy) = await api.CreateFirmAsync(owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("bardzo-dlugie-haslo-testowe-1"), "haslo");
        form.Add(new ByteArrayContent(archiwum), "plik", "kopia.mkbk");
        var restore = (await BodyAsync(await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        stan.GetProperty("status").GetString().ShouldBe("Gotowy", stan.ToString());

        var pierwotna = (await api.GetJsonAsync($"{Url}?limit=100", docelowy)).GetProperty("items").EnumerateArray().Single(f => f.GetProperty("numer").GetString() == "FV/1/2026").GetProperty("id").GetGuid();
        pierwotna.ShouldNotBe(id);
        (await api.GetJsonAsync($"{Url}/{pierwotna}/korekty", docelowy)).EnumerateArray().Select(k => (k.GetProperty("nrKorekty").GetInt32(), Dec(k, "nettoRazem"))).ShouldBe([(1, -20m), (2, -20m)]);
    }

    [Fact]
    public async Task Metadane_korekty_maja_przyczyne_i_wlasny_uklad_a_akcja_zalezy_od_stanu()
    {
        var (api, owner, _, _, _, id) = await SetupAsync();
        (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("_actions").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "koryguj").GetProperty("enabled").GetBoolean().ShouldBeTrue();
        var k = (await BodyAsync(await api.PostAsync($"{Url}/{id}/korekty", null, owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await api.GetJsonAsync($"{Url}/{k}", owner)).GetProperty("_actions").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "koryguj").GetProperty("enabled").GetBoolean().ShouldBeFalse();

        var meta = await api.GetJsonAsync($"{Url}/metadane-formularza?id={k}", owner);
        meta.GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "przyczynaKorektyKod").GetProperty("options").EnumerateArray()
            .Select(o => o.GetProperty("value").GetString()).ShouldContain("zwrot_towaru");
        (await api.GetJsonAsync($"{Url}/metadane-formularza?id={id}", owner)).GetProperty("pola").EnumerateArray()
            .Select(p => p.GetProperty("name").GetString()).ShouldNotContain("przyczynaKorektyKod");
    }

    [Fact]
    public async Task Faktura_w_walucie_ma_kurs_NBP_sprzed_sprzedazy_i_trafia_do_ksiegi_w_zlotych()
    {
        var (api, owner, _, _, kontrahent, _) = await SetupAsync();
        // Sprzedaż w poniedziałek 14.12 → ostatni dzień roboczy przed nią to piątek 11.12.
        factory.KursyNbp.Dodaj("CHF", Domain.KursyWalut.TabelaKursow.A, new DateOnly(2026, 12, 11), 4.5000m);
        factory.KursyNbp.Dodaj("CHF", Domain.KursyWalut.TabelaKursow.A, new DateOnly(2026, 12, 14), 4.9000m);
        object Walutowa(string waluta, string dataSprzedazy = "2026-12-14", decimal? reczny = null, string? uzasadnienie = null, string dataWystawienia = "2026-12-18") => new
        {
            dataWystawienia, dataSprzedazy, kontrahentId = kontrahent, waluta, kursReczny = reczny?.ToString(CultureInfo.InvariantCulture), kursUzasadnienie = uzasadnienie,
            pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = "100", stawkaVat = "23" } },
        };

        (await api.StatusOfAsync(HttpMethod.Post, Url, owner, Walutowa("CH"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Url, owner, Walutowa("CHF", reczny: 4.6m))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, Url, owner, Walutowa("PLN", reczny: 4.6m, uzasadnienie: "x"))).ShouldBe(HttpStatusCode.BadRequest);

        var szkic = await BodyAsync(await api.PostAsync(Url, Walutowa("chf"), owner), HttpStatusCode.Created);
        var id = szkic.GetProperty("id").GetGuid();
        (Dec(szkic.GetProperty("kurs"), "kurs"), szkic.GetProperty("kurs").GetProperty("dataTabeli").GetString()).ShouldBe((4.5m, "2026-12-11"));
        (Dec(szkic, "bruttoRazem"), Dec(szkic, "bruttoRazemPln")).ShouldBe((123m, 553.50m));
        await BodyAsync(await api.PostAsync($"{Url}/{id}/wystaw", null, owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        var wpis = (await api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026&miesiac=12", owner)).GetProperty("items").EnumerateArray()
            .Single(w => w.GetProperty("dokumentZrodlowyId").GetGuid() == id);
        Dec(wpis.GetProperty("kwoty"), "przychod_sprzedaz").ShouldBe(450m);

        // Brak notowań: szkic z ostrzeżeniem, wystawienie zablokowane; przyszła data — jeszcze nie ma kursu; kurs ręczny odblokowuje.
        var bez = await BodyAsync(await api.PostAsync(Url, Walutowa("SEK"), owner), HttpStatusCode.Created);
        bez.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldContain("faktura.ostrzezenie.brak_kursu");
        var bezId = bez.GetProperty("id").GetGuid();
        (await BodyAsync(await api.PostAsync($"{Url}/{bezId}/wystaw", null, owner), HttpStatusCode.NotFound)).GetProperty("code").GetString().ShouldBe("kursy.brak_kursu");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{bezId}", Walutowa("SEK", reczny: 0.391234m, uzasadnienie: "kurs z umowy"), owner), HttpStatusCode.OK);
        (await BodyAsync(await api.PostAsync($"{Url}/{bezId}/wystaw", null, owner), HttpStatusCode.OK)).GetProperty("kurs").GetProperty("zrodlo").GetString().ShouldBe("Reczny");
        var przyszla = (await BodyAsync(await api.PostAsync(Url, Walutowa("CHF", "2026-12-29", dataWystawienia: "2026-12-28"), owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        (await BodyAsync(await api.PostAsync($"{Url}/{przyszla}/wystaw", null, owner), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("faktura.kurs_przyszly");
    }
}
