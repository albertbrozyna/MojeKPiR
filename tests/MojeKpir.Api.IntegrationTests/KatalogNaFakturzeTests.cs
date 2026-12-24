using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Pozycje z katalogu na fakturze (05e, ADR-100): podpowiedzi i ceny, powiązanie jako migawka, obca firma, archiwum, uprawnienia, szkic pozycji katalogu, kopia.</summary>
public sealed class KatalogNaFakturzeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Faktury = "/api/v1/faktury";
    private const string Katalog = "/api/v1/katalog";
    private const string NaFakture = $"{Katalog}/na-fakture";
    private const string ZPozycji = $"{Katalog}/z-pozycji-faktury";
    private const string Haslo = "Dlugie-Haslo-Kopii-2026!";

    private static readonly string[] TylkoFaktury = ["faktury.odczyt", "faktury.edycja"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other);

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

    private static async Task BladPolaAsync(HttpResponseMessage r, string pole, string fragment = "")
    {
        var body = await BodyAsync(r, HttpStatusCode.BadRequest);
        body.GetProperty("errors").TryGetProperty(pole, out var e).ShouldBeTrue($"{pole}: {body}");
        e.ToString().ShouldContain(fragment);
    }

    private async Task<Stan> SetupAsync(string forma = "Skala")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-10-01", dataRozpoczeciaDzialalnosci = "2026-10-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        await BodyAsync(await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-10-01", wartosc = forma }, owner), HttpStatusCode.OK);
        return new Stan(api, tenant, owner, viewer.AccessToken, other);
    }

    private static object Towar(string kod, string nazwa, string cena = "100.00", string? stawka = "23", string waluta = "PLN", string? ryczalt = null) =>
        new { kod, nazwa, rodzaj = "towar", jednostka = "szt", cenaNetto = cena, waluta, stawkaVat = stawka, pkwiu = "26.20", cn = "84713000", stawkaRyczaltu = ryczalt };

    private static async Task<Guid> DodajAsync(Stan s, object towar, string? token = null) =>
        Id(await BodyAsync(await s.Api.PostAsync(Katalog, towar, token ?? s.Owner), HttpStatusCode.Created));

    private static object Pozycja(Guid? katalog, string nazwa = "Laptop") =>
        new { nazwa, jednostka = "szt.", ilosc = "1", cenaJednostkowa = "100.00", stawkaVat = "23", cn = "84713000", pozycjaKataloguId = katalog };

    private static object Faktura(params object[] pozycje) => new
    {
        dataWystawienia = "2026-12-18", dataSprzedazy = "2026-12-15", metodaLiczenia = "OdNetto", pozycje,
        nabywca = new { nazwa = "Klient", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
    };

    private static async Task<List<JsonElement>> PropozycjeAsync(Stan s, string zapytanie = "", string? token = null) =>
        [.. (await s.Api.GetJsonAsync(NaFakture + zapytanie, token ?? s.Owner)).EnumerateArray()];

    [Fact]
    public async Task Authz_brak_tokena_uprawnienia_i_obca_firma()
    {
        var s = await SetupAsync();
        await DodajAsync(s, Towar("LAP", "Laptop"));
        var bezPraw = (await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant)).AccessToken;
        (await s.Api.StatusOfAsync(HttpMethod.Get, NaFakture, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Get, NaFakture, bezPraw)).ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Get, NaFakture, s.Viewer)).ShouldBe(HttpStatusCode.OK);
        (await PropozycjeAsync(s, "?q=Laptop", s.Other)).ShouldBeEmpty();

        var body = new { nazwa = "Laptop", cenaJednostkowa = "1.00" };
        (await s.Api.StatusOfAsync(HttpMethod.Post, ZPozycji, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Post, ZPozycji, s.Viewer, body)).ShouldBe(HttpStatusCode.Forbidden);
        Tekst(await BodyAsync(await s.Api.PostAsync(ZPozycji, body, s.Other), HttpStatusCode.OK), "kod").ShouldBe("LAPTOP");
    }

    [Fact]
    public async Task Propozycja_ma_cene_wg_metody_waluty_i_stawki()
    {
        var s = await SetupAsync();
        await DodajAsync(s, Towar("LAP", "Laptop", "99.99"));
        await DodajAsync(s, Towar("BEZ", "Bez stawki", stawka: null));
        await DodajAsync(s, Towar("EUR", "Licencja", waluta: "EUR"));

        var netto = (await PropozycjeAsync(s, "?q=lap")).ShouldHaveSingleItem();
        (Tekst(netto, "nazwa"), Tekst(netto, "jednostka"), Tekst(netto, "cenaJednostkowa"), Tekst(netto, "stawkaVat"), Tekst(netto, "pkwiu"), Tekst(netto, "cn"))
            .ShouldBe(("Laptop", "szt.", "99.99", "23", "26.20", "84713000"));
        Tekst((await PropozycjeAsync(s, "?q=lap&metodaLiczenia=OdBrutto"))[0], "cenaJednostkowa").ShouldBe("122.99");

        var bez = (await PropozycjeAsync(s, "?q=bez&metodaLiczenia=OdBrutto"))[0];
        (Tekst(bez, "cenaJednostkowa"), Tekst(bez, "brakCeny")).ShouldBe((null, "stawka"));
        var eur = (await PropozycjeAsync(s, "?q=licencja"))[0];
        (Tekst(eur, "cenaJednostkowa"), Tekst(eur, "brakCeny"), Tekst(eur, "cenaNetto"), Tekst(eur, "waluta")).ShouldBe((null, "waluta", "100.00", "EUR"));
        Tekst((await PropozycjeAsync(s, "?q=licencja&waluta=EUR"))[0], "cenaJednostkowa").ShouldBe("100.00");

        foreach (var zle in new[] { "?q=a", "?metodaLiczenia=Inna", "?metodaLiczenia=7", "?waluta=ZLOTY", "?limit=0", "?limit=51" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, NaFakture + zle, s.Owner)).ShouldBe(HttpStatusCode.BadRequest, zle);
        }
    }

    [Fact]
    public async Task Stawka_ryczaltu_tylko_dla_ryczaltowca()
    {
        var ryczalt = await SetupAsync("Ryczalt");
        await DodajAsync(ryczalt, Towar("LAP", "Laptop", ryczalt: "3"));
        Tekst((await PropozycjeAsync(ryczalt))[0], "stawkaRyczaltu").ShouldBe("3");
        var skala = await SetupAsync();
        await DodajAsync(skala, Towar("LAP", "Laptop", ryczalt: "3"));
        Tekst((await PropozycjeAsync(skala))[0], "stawkaRyczaltu").ShouldBeNull();
    }

    [Fact]
    public async Task Bez_frazy_najpierw_najczesciej_uzywane_potem_reszta_bez_archiwum()
    {
        var s = await SetupAsync();
        await DodajAsync(s, Towar("A", "Adapter"));
        var kabel = await DodajAsync(s, Towar("K", "Kabel"));
        var laptop = await DodajAsync(s, Towar("L", "Laptop"));
        var stary = await DodajAsync(s, Towar("S", "Stary"));
        await BodyAsync(await s.Api.PostAsync(Faktury, Faktura(Pozycja(laptop), Pozycja(laptop), Pozycja(kabel), Pozycja(stary), Pozycja(stary), Pozycja(stary)), s.Owner), HttpStatusCode.Created);
        await s.Api.PostAsync($"{Katalog}/{stary}/archiwizuj", null, s.Owner);
        (await PropozycjeAsync(s)).Select(p => Tekst(p, "nazwa")).ShouldBe(["Laptop", "Kabel", "Adapter"]);
        (await PropozycjeAsync(s, "?limit=1")).ShouldHaveSingleItem().GetProperty("pozycjaKataloguId").GetGuid().ShouldBe(laptop);
        (await PropozycjeAsync(s, "?q=stary")).ShouldBeEmpty();
    }

    [Fact]
    public async Task Faktura_zachowuje_migawke_a_powiazanie_wymaga_aktywnej_pozycji_tej_firmy()
    {
        var s = await SetupAsync();
        var laptop = await DodajAsync(s, Towar("LAP", "Laptop"));
        var obcy = await DodajAsync(s, Towar("LAP", "Laptop"), s.Other);
        const string pole = "pozycje[0].pozycjaKataloguId";
        await BladPolaAsync(await s.Api.PostAsync(Faktury, Faktura(Pozycja(obcy)), s.Owner), pole, "nie istnieje");
        await BladPolaAsync(await s.Api.PostAsync($"{Faktury}/przelicz", Faktura(Pozycja(obcy)), s.Owner), pole, "nie istnieje");
        await BladPolaAsync(await s.Api.PostAsync(Faktury, Faktura(new { nazwa = "X", ilosc = "1", cenaJednostkowa = "1", stawkaVat = "23", cn = "84A1" }), s.Owner), "pozycje[0].cn");

        var id = Id(await BodyAsync(await s.Api.PostAsync(Faktury, Faktura(Pozycja(laptop)), s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Katalog}/{laptop}", Towar("LAP", "Laptop PRO", "999.00"), s.Owner), HttpStatusCode.OK);
        await s.Api.PostAsync($"{Katalog}/{laptop}/archiwizuj", null, s.Owner);
        var p = (await s.Api.GetJsonAsync($"{Faktury}/{id}", s.Owner)).GetProperty("data").GetProperty("pozycje")[0];
        (Tekst(p, "nazwa"), Tekst(p, "cenaJednostkowa"), Tekst(p, "cn"), p.GetProperty("pozycjaKataloguId").GetGuid()).ShouldBe(("Laptop", "100.00", "84713000", laptop));

        // Zarchiwizowanej nie da się dodać na nowo, ale dotychczasowe powiązanie szkicu zostaje.
        await BladPolaAsync(await s.Api.PostAsync(Faktury, Faktura(Pozycja(laptop)), s.Owner), pole, "zarchiwizowana");
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Faktury}/{id}", Faktura(Pozycja(laptop, "Laptop używany")), s.Owner), HttpStatusCode.OK);
        await BladPolaAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Faktury}/{id}", Faktura(Pozycja(laptop), Pozycja(laptop)), s.Owner), "pozycje[1].pozycjaKataloguId");
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Faktury}/{id}", Faktura(Pozycja(null)), s.Owner), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Bez_uprawnienia_do_katalogu_fakture_wypelnia_sie_recznie()
    {
        var s = await SetupAsync();
        var laptop = await DodajAsync(s, Towar("LAP", "Laptop"));
        var id = Id(await BodyAsync(await s.Api.PostAsync(Faktury, Faktura(Pozycja(laptop)), s.Owner), HttpStatusCode.Created));
        var rola = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "Tylko faktury", uprawnienia = TylkoFaktury }, s.Owner), HttpStatusCode.Created));
        var (token, uzytkownik) = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant) is { } m ? (m.AccessToken, m.UserId) : default;
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{uzytkownik}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);

        (await s.Api.StatusOfAsync(HttpMethod.Get, NaFakture, token)).ShouldBe(HttpStatusCode.Forbidden);
        var dostep = (await s.Api.GetJsonAsync($"{Faktury}/metadane-formularza", token)).GetProperty("katalog");
        (dostep.GetProperty("wybor").GetBoolean(), dostep.GetProperty("zapis").GetBoolean()).ShouldBe((false, false));
        await BodyAsync(await s.Api.PostAsync(Faktury, Faktura(Pozycja(null)), token), HttpStatusCode.Created);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Faktury}/{id}", Faktura(Pozycja(laptop, "Zmieniona")), token), HttpStatusCode.OK);

        var wlasciciel = (await s.Api.GetJsonAsync($"{Faktury}/metadane-formularza", s.Owner)).GetProperty("katalog");
        (wlasciciel.GetProperty("wybor").GetBoolean(), wlasciciel.GetProperty("zapis").GetBoolean()).ShouldBe((true, true));
        var podglad = (await s.Api.GetJsonAsync($"{Faktury}/metadane-formularza", s.Viewer)).GetProperty("katalog");
        podglad.GetProperty("zapis").GetBoolean().ShouldBeFalse();
    }

    [Fact]
    public async Task Szkic_pozycji_katalogu_z_pozycji_faktury_daje_sie_zapisac()
    {
        var s = await SetupAsync();
        await DodajAsync(s, Towar("USLUGA-ZOLTA", "Zajęty kod"));
        var szkic = await BodyAsync(await s.Api.PostAsync(ZPozycji, new
        {
            nazwa = "Usługa „żółta”", jednostka = "SZT.", cenaJednostkowa = "122.99", stawkaVat = "23", cn = "84713000", metodaLiczenia = "OdBrutto", waluta = "pln",
        }, s.Owner), HttpStatusCode.OK);
        (Tekst(szkic, "kod"), Tekst(szkic, "jednostka"), Tekst(szkic, "cenaNetto"), Tekst(szkic, "waluta"), Tekst(szkic, "stawkaVat")).ShouldBe(("USLUGA-ZOLTA-2", "szt", "99.99", "PLN", "23"));
        await DodajAsync(s, new
        {
            kod = Tekst(szkic, "kod"), nazwa = Tekst(szkic, "nazwa"), rodzaj = "usluga", jednostka = Tekst(szkic, "jednostka"), cenaNetto = Tekst(szkic, "cenaNetto"),
            waluta = Tekst(szkic, "waluta"), stawkaVat = Tekst(szkic, "stawkaVat"), cn = Tekst(szkic, "cn"),
        });

        var pusty = await BodyAsync(await s.Api.PostAsync(ZPozycji, new { jednostka = "paleta", stawkaVat = "wdt" }, s.Owner), HttpStatusCode.OK);
        (Tekst(pusty, "kod"), Tekst(pusty, "jednostka"), Tekst(pusty, "cenaNetto"), Tekst(pusty, "stawkaVat")).ShouldBe(("POZYCJA", null, null, null));
        (await s.Api.StatusOfAsync(HttpMethod.Post, ZPozycji, s.Owner, new { cenaJednostkowa = "-1" })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, ZPozycji, s.Owner, new { metodaLiczenia = "x" })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Kopia_zapasowa_przenosi_powiazanie_na_pozycje_nowej_firmy()
    {
        var s = await SetupAsync();
        var laptop = await DodajAsync(s, Towar("LAP", "Laptop"));
        await BodyAsync(await s.Api.PostAsync(Faktury, Faktura(Pozycja(laptop)), s.Owner), HttpStatusCode.Created);
        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Owner);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        Tekst(await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy), "status").ShouldBe("Gotowy");

        var nowy = Id((await s.Api.GetJsonAsync(Katalog, docelowy)).GetProperty("items")[0]);
        nowy.ShouldNotBe(laptop);
        var faktura = (await s.Api.GetJsonAsync(Faktury, docelowy)).GetProperty("items")[0];
        faktura.GetProperty("pozycje")[0].GetProperty("pozycjaKataloguId").GetGuid().ShouldBe(nowy);
        (await PropozycjeAsync(s, "?limit=1", docelowy))[0].GetProperty("pozycjaKataloguId").GetGuid().ShouldBe(nowy);
    }
}
