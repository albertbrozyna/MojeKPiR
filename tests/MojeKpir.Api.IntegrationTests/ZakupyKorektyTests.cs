using System.Globalization;
using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Korekty zakupu, dowody wewnętrzne i noty (05c-2, ADR-080): okres ujęcia w KPiR i VAT, numeracja własna, walidacja, izolacja.</summary>
public sealed class ZakupyKorektyTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/zakupy";
    private const string Wpisy = "/api/v1/kpir/wpisy";
    private const string ZapisyVat = "/api/v1/vat/zapisy";
    private static readonly string[] TypyDw = ["DW"];

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static object Poz(string netto, string kategoria = "uslugi_obce", string? stawka = "23") => new { opis = "Hosting", kategoria, netto, stawkaVat = stawka };

    private static readonly object Dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" };

    private static object Zakup(string numer, string data, string netto = "1000.00", string? wplyw = null) => new
    {
        numerObcy = numer, dataWystawienia = data, dataWplywu = wplyw, dostawca = Dostawca, pozycje = new[] { Poz(netto) },
    };

    private static object Korekta(string numer, Guid? korygowany, string przyczyna, string netto = "-200.00", string data = "2026-12-05", string wplyw = "2026-12-08") => new
    {
        numerObcy = numer, dataWystawienia = data, dataWplywu = wplyw, korekta = new { korygowanyId = korygowany, przyczynaKod = przyczyna }, pozycje = new[] { Poz(netto) },
    };

    private static object Dowod(string? podstawa, object? dane, params object[] pozycje) => new
    {
        dataWystawienia = "2026-12-10", dowodWewnetrzny = new { podstawa, dane },
        pozycje = pozycje.Length > 0 ? pozycje : [new { opis = "Parkowanie, bilet", kategoria = "samochod_firmowy_wylacznie", netto = "30.00" }],
    };

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) =>
        (await BodyAsync(r, expected)).GetProperty("code").GetString().ShouldBe(kod);

    private static async Task<List<JsonElement>> ListaAsync(AuthApi api, string url, string token)
    {
        var e = await api.GetJsonAsync(url, token);
        return [.. (e.ValueKind == JsonValueKind.Array ? e : e.GetProperty("items")).EnumerateArray()];
    }

    private static async Task<Guid> SzkicAsync(AuthApi api, string token, string typ, object dane) =>
        Id(await BodyAsync(await api.PostAsync($"{Url}?typ={typ}", dane, token), HttpStatusCode.Created));

    private async Task<Guid> ZatwierdzonyAsync(AuthApi api, string token, string typ, object dane)
    {
        var id = await SzkicAsync(api, token, typ, dane);
        await BodyAsync(await api.PostAsync($"{Url}/{id}/zatwierdz", null, token), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private static async Task<JsonElement> ZapisAsync(AuthApi api, string token, Guid dokument) =>
        (await ListaAsync(api, ZapisyVat, token)).Single(z => z.GetProperty("dokumentId").GetGuid() == dokument);

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        foreach (var token in new[] { owner, other })
        {
            await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
            {
                nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
                adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
            }, token), HttpStatusCode.OK);
            (await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, token)).IsSuccessStatusCode.ShouldBeTrue();
            (await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/okres-vat", new { odDnia = "2026-01-01", wartosc = "Miesieczny" }, token)).IsSuccessStatusCode.ShouldBeTrue();
        }

        return (api, owner, viewer.AccessToken, other);
    }

    [Theory]
    [InlineData("opust", "2026-12-08")] // przyczyna następcza: dzień otrzymania korekty (art. 22 ust. 7c ustawy o PIT)
    [InlineData("pomylka", "2026-11-10")] // błąd od początku: okres dokumentu pierwotnego
    public async Task Korekta_zmniejsza_koszt_we_wlasciwym_okresie_a_VAT_w_miesiacu_otrzymania(string przyczyna, string dzienKosztu)
    {
        var (api, owner, _, _) = await SetupAsync();
        var pierwotny = await ZatwierdzonyAsync(api, owner, "FZ", Zakup("FV/1", "2026-11-10", wplyw: "2026-11-12"));
        (await api.GetJsonAsync($"{Url}/{pierwotny}", owner)).GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("koryguj");

        var id = await ZatwierdzonyAsync(api, owner, "FZK", Korekta("KOR/1", pierwotny, przyczyna));
        var korekta = (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("data");
        korekta.GetProperty("dostawca").GetProperty("nip").GetString().ShouldBe("1234563218"); // z dokumentu pierwotnego
        korekta.GetProperty("korekta").GetProperty("korygowanyNumer").GetString().ShouldBe("FV/1");
        Dec(korekta, "vatOdliczony").ShouldBe(-46m);

        var wpis = (await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).Single(w => Dec(w.GetProperty("kwoty"), "pozostale_wydatki") < 0m);
        Dec(wpis.GetProperty("kwoty"), "pozostale_wydatki").ShouldBe(-200m);
        wpis.GetProperty("dataZdarzenia").GetString().ShouldBe(dzienKosztu);

        // Zmniejszenie podatku naliczonego: zawsze okres otrzymania korekty (art. 86 ust. 19a), bez przesuwania na dogodny miesiąc.
        var zapis = await ZapisAsync(api, owner, id);
        Dec(zapis, "kwotaPodatku").ShouldBe(-46m);
        zapis.GetProperty("miesiac").GetString()!.ShouldStartWith("2026-12");
        (await BodyAsync(await api.PostAsync($"{ZapisyVat}/{Id(zapis)}/ujecie", new { miesiac = "2027-01" }, owner), HttpStatusCode.BadRequest)).ToString().ShouldContain("miesiac");
        var rozliczenie = await BodyAsync(await api.PostAsync("/api/v1/vat/rozliczenia/2026-12/przelicz", new { }, owner), HttpStatusCode.OK);
        rozliczenie.ToString().ShouldContain("-46");

        // Dokument pierwotny pokazuje korektę i nie da się go anulować przed nią.
        (await api.GetJsonAsync($"{Url}/{pierwotny}", owner)).GetProperty("data").GetProperty("korekty").EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(id);
        await KodAsync(await api.PostAsync($"{Url}/{pierwotny}/anuluj", new { powod = "x" }, owner), HttpStatusCode.UnprocessableEntity, "zakup.ma_korekty");
        await BodyAsync(await api.PostAsync($"{Url}/{id}/anuluj", new { powod = "x" }, owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).ShouldHaveSingleItem(); // zapis roboczy korekty zniknął
        (await ListaAsync(api, ZapisyVat, owner)).ShouldHaveSingleItem();
        await BodyAsync(await api.PostAsync($"{Url}/{pierwotny}/anuluj", new { powod = "x" }, owner), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Korekta_przed_odliczeniem_podatku_czeka_na_miesiac_dokumentu_pierwotnego()
    {
        var (api, owner, _, _) = await SetupAsync();
        var pierwotny = await ZatwierdzonyAsync(api, owner, "FZ", Zakup("FV/1", "2026-10-10"));
        await BodyAsync(await api.PostAsync($"{ZapisyVat}/{Id(await ZapisAsync(api, owner, pierwotny))}/ujecie", new { miesiac = "2026-12" }, owner), HttpStatusCode.OK);
        var id = await ZatwierdzonyAsync(api, owner, "FZK", Korekta("KOR/1", pierwotny, "opust", data: "2026-11-05", wplyw: "2026-11-06"));
        (await ZapisAsync(api, owner, id)).GetProperty("miesiac").GetString()!.ShouldStartWith("2026-12");
    }

    [Fact]
    public async Task Korekta_zwiekszajaca_dziedziczy_procenty_i_idzie_zasadami_ogolnymi()
    {
        var (api, owner, _, _) = await SetupAsync();
        var pierwotny = await ZatwierdzonyAsync(api, owner, "FZ", new
        {
            numerObcy = "FV/1", dataWystawienia = "2026-11-10", dostawca = Dostawca,
            pozycje = new[] { new { opis = "Paliwo", kategoria = "samochod_firmowy_mieszany", netto = "100", stawkaVat = "23", procentKup = "60" } },
        });
        var id = await ZatwierdzonyAsync(api, owner, "FZK", new
        {
            numerObcy = "KOR/1", dataWystawienia = "2026-12-05", dataWplywu = "2026-12-08", korekta = new { korygowanyId = pierwotny, przyczynaKod = "podwyzszenie_ceny" },
            pozycje = new[] { Poz("10", "samochod_firmowy_mieszany") },
        });
        var d = (await api.GetJsonAsync($"{Url}/{id}", owner)).GetProperty("data");
        Dec(d, "vatOdliczony").ShouldBe(1.15m);
        Dec(d, "kosztRazem").ShouldBe(6.69m); // (10 + 1,15) × 60 %
        (await ZapisAsync(api, owner, id)).GetProperty("zasada").GetString().ShouldBe("zakup_ogolny");
    }

    [Fact]
    public async Task Walidacja_i_izolacja_korekty()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var pierwotny = await SzkicAsync(api, owner, "FZ", Zakup("FV/1", "2026-11-10"));
        async Task BladAsync(string typ, object dane, string pole, string? token = null) =>
            (await BodyAsync(await api.PostAsync($"{Url}?typ={typ}", dane, token ?? owner), HttpStatusCode.BadRequest)).ToString().ShouldContain(pole);

        await BladAsync("FZK", Korekta("K/1", pierwotny, "opust"), "korekta.korygowanyId"); // szkicu nie koryguje się
        await BodyAsync(await api.PostAsync($"{Url}/{pierwotny}/zatwierdz", null, owner), HttpStatusCode.OK);
        await BladAsync("FZK", Korekta("K/1", pierwotny, "opust"), "korekta.korygowanyId", other); // cudzy dokument jak nieistniejący
        await BladAsync("FZK", Korekta("K/1", pierwotny, "nieznana"), "korekta.przyczynaKod");
        await BladAsync("FZK", Zakup("K/1", "2026-12-05", "-1"), "korekta.korygowanaData");
        await BladAsync("FZ", Korekta("K/1", pierwotny, "opust"), "korekta");
        await BladAsync("FZ", Zakup("K/1", "2026-12-05", "-1"), "pozycje[0].netto");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}?typ=FZK", viewer, Korekta("K/1", pierwotny, "opust"))).ShouldBe(HttpStatusCode.Forbidden);

        // Dokument spoza programu: numer i data podane ręcznie.
        var id = await SzkicAsync(api, owner, "FZK", new
        {
            numerObcy = "K/2", dataWystawienia = "2026-12-05", dataWplywu = "2026-12-06", dostawca = Dostawca,
            korekta = new { korygowanyNumer = "STARA/9", korygowanaData = "2026-03-01", przyczynaKod = "zwrot_towaru" }, pozycje = new[] { Poz("-50") },
        });
        await BodyAsync(await api.PostAsync($"{Url}/{id}/zatwierdz", null, owner), HttpStatusCode.OK);
        await BladAsync("FZK", Korekta("K/3", id, "opust"), "korekta.korygowanyId"); // korekta korekty wskazuje dokument pierwotny
    }

    [Fact]
    public async Task Dowod_wewnetrzny_ma_wlasny_numer_podstawe_i_trafia_do_ksiegi()
    {
        var (api, owner, _, _) = await SetupAsync();
        async Task BladAsync(object dane, params string[] pola)
        {
            var tekst = (await BodyAsync(await api.PostAsync($"{Url}?typ=DW", dane, owner), HttpStatusCode.BadRequest)).ToString();
            foreach (var pole in pola)
            {
                tekst.ShouldContain(pole);
            }
        }

        await BladAsync(Dowod(null, null), "dowodWewnetrzny.podstawa");
        await BladAsync(Dowod("parkowanie", null), "dowodWewnetrzny.dane.osoba_dokonujaca_wydatku");
        await BladAsync(Dowod("podroz_sluzbowa", new { osoba_dokonujaca_wydatku = "Jan" }), "dowodWewnetrzny.dane.cel_podrozy", "dowodWewnetrzny.dane.stawka_diet");
        await BladAsync(Dowod("skup_surowcow_wtornych", new { osoba_dokonujaca_wydatku = "Jan" }), "pozycje[0].ilosc", "pozycje[0].cenaJednostkowa");
        await BladAsync(Dowod("parkowanie", new { osoba_dokonujaca_wydatku = "Jan", obce_pole = "x" }), "dowodWewnetrzny.dane");

        var id = await SzkicAsync(api, owner, "DW", Dowod("parkowanie", new { osoba_dokonujaca_wydatku = "Jan Kowalski" }));
        await KodAsync(await api.PostAsync($"{Url}/{id}/zatwierdz", null, owner), HttpStatusCode.UnprocessableEntity, "numeracja.brak_serii");
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "DW", nazwa = "Dowody", typyDokumentow = TypyDw, wzorzec = "DW/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        (await BodyAsync(await api.PostAsync($"{Url}/{id}/zatwierdz", null, owner), HttpStatusCode.OK)).GetProperty("numerObcy").GetString().ShouldBe("DW/1/2026");
        await factory.DrainOutboxAsync();
        var wpis = (await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).ShouldHaveSingleItem();
        wpis.GetProperty("podstawaDowoduWewnetrznego").GetString().ShouldBe("parkowanie");
        wpis.GetProperty("daneDowoduWewnetrznego").GetProperty("osoba_dokonujaca_wydatku").GetString().ShouldBe("Jan Kowalski");
        wpis.GetProperty("teksty").GetProperty("numer_dowodu").GetString().ShouldBe("DW/1/2026");
        Dec(wpis.GetProperty("kwoty"), "pozostale_wydatki").ShouldBe(30m);
        (await ListaAsync(api, ZapisyVat, owner)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("NOTA")]
    [InlineData("WB")]
    public async Task Nota_i_dowod_oplaty_sa_kosztem_bez_VAT(string typ)
    {
        var (api, owner, _, _) = await SetupAsync();
        object Dane(string? stawka, string? vat) => new
        {
            numerObcy = "N/1", dataWystawienia = "2026-12-10", dostawca = Dostawca,
            pozycje = new[] { new { opis = "Opłata", kategoria = "oplaty_bankowe", netto = "12.50", stawkaVat = stawka, vat } },
        };
        await BodyAsync(await api.PostAsync($"{Url}?typ={typ}", Dane("23", "2.88"), owner), HttpStatusCode.BadRequest);
        await ZatwierdzonyAsync(api, owner, typ, Dane(null, null));
        Dec((await ListaAsync(api, $"{Wpisy}?rok=2026", owner)).ShouldHaveSingleItem().GetProperty("kwoty"), "pozostale_wydatki").ShouldBe(12.5m);
        (await ListaAsync(api, ZapisyVat, owner)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Formularz_zalezy_od_rodzaju_dokumentu()
    {
        var (api, owner, _, _) = await SetupAsync();
        async Task<(HashSet<string> Pola, HashSet<string> Pozycje, string Tekst)> PolaAsync(string typ)
        {
            var m = await api.GetJsonAsync($"{Url}/metadane-formularza?typ={typ}", owner);
            HashSet<string> Nazwy(string lista) =>
                [.. m.GetProperty(lista).EnumerateArray().Where(p => p.GetProperty("visible").GetBoolean()).Select(p => p.GetProperty("name").GetString()!)];
            return (Nazwy("pola"), Nazwy("polaPozycji"), m.ToString());
        }

        var fz = await PolaAsync("FZ");
        fz.Pola.ShouldNotContain(p => p.StartsWith("korekta.", StringComparison.Ordinal) || p.StartsWith("dowodWewnetrzny.", StringComparison.Ordinal));
        fz.Pozycje.ShouldNotContain("ilosc");
        var fzk = await PolaAsync("FZK");
        fzk.Pola.ShouldContain("korekta.przyczynaKod");
        var dw = await PolaAsync("DW");
        dw.Pola.ShouldContain("dowodWewnetrzny.dane.cel_podrozy");
        dw.Pola.ShouldNotContain("numerObcy");
        dw.Pozycje.ShouldContain("ilosc");
        dw.Pozycje.ShouldNotContain("vat");
        foreach (var tekst in new[] { fzk.Tekst, dw.Tekst })
        {
            tekst.ShouldNotContain("\"zakup.");
            tekst.ShouldNotContain("\"kpir.dowod");
            tekst.ShouldNotContain("\"faktura.");
        }

        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/metadane-formularza?typ=FV", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }
}
