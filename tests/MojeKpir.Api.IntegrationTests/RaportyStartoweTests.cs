using System.Globalization;
using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Raporty startowe (12a-2, ADR-102): sumy raportów porównane z modułami źródłowymi, uprawnienia danych i izolacja firm.</summary>
public sealed class RaportyStartoweTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Raporty = "/api/v1/raporty";
    private const string Faktury = "/api/v1/faktury";
    private static readonly string[] Kody =
    [
        "dokumenty.rejestr", "kpir.przychody_koszty", "kpir.wynik", "porownanie.rok_do_roku", "rozrachunki.otwarte", "rozrachunki.przeplywy", "ryczalt.przychody", "sprzedaz.katalog",
        "sprzedaz.kontrahenci", "srodki-trwale.ewidencja", "srodki-trwale.plan", "vat.zestawienie",
    ];

    private static readonly string[] RaportyISprzedaz = ["raporty.odczyt", "faktury.odczyt"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Kontrahent);

    private static decimal Dec(JsonElement e) => e.ValueKind == JsonValueKind.Number ? e.GetDecimal() : decimal.Parse(e.GetString()!, CultureInfo.InvariantCulture);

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

    private async Task<Stan> SetupAsync(string forma = "Skala")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-01-01", dataRozpoczeciaDzialalnosci = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        foreach (var (ustawienie, wartosc) in new[] { ("forma-opodatkowania", forma), ("status-vat", "CzynnyPodatnik"), ("okres-vat", "Miesieczny") })
        {
            await BodyAsync(await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{ustawienie}", new { odDnia = "2026-01-01", wartosc }, owner), HttpStatusCode.OK);
        }

        foreach (var typ in new[] { "FV", "FVK" })
        {
            var typyDokumentow = new[] { typ };
            await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = typ, nazwa = typ, typyDokumentow, wzorzec = typ + "/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        }

        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        return new Stan(api, tenant, owner, viewer.AccessToken, other, kontrahent);
    }

    private static object Pozycja(string nazwa, string ilosc, string cena, Guid? katalog = null) =>
        new { nazwa, jednostka = "szt.", ilosc, cenaJednostkowa = cena, stawkaVat = "23", pozycjaKataloguId = katalog };

    private static object Dane(Stan s, string data, string? przyczyna, params object[] pozycje) => new { dataWystawienia = data, dataSprzedazy = data, kontrahentId = s.Kontrahent, przyczynaKorektyKod = przyczyna, pozycje };

    private async Task<Guid> FakturaAsync(Stan s, string data, params object[] pozycje)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync(Faktury, Dane(s, data, null, pozycje), s.Owner), HttpStatusCode.Created));
        return await WystawAsync(s, id);
    }

    private async Task<Guid> KorektaAsync(Stan s, Guid faktura, params object[] pozycje)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync($"{Faktury}/{faktura}/korekty", null, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Faktury}/{id}", Dane(s, "2026-12-20", "opust", pozycje), s.Owner), HttpStatusCode.OK);
        return await WystawAsync(s, id);
    }

    private async Task<Guid> WystawAsync(Stan s, Guid id)
    {
        await BodyAsync(await s.Api.PostAsync($"{Faktury}/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private async Task ZakupAsync(Stan s, string numer, string data, string netto)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = numer, dataWystawienia = data, dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Usługa", kategoria = "uslugi_obce", netto, stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{id}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
    }

    private static async Task<JsonElement> RaportAsync(Stan s, string kod, object? parametry = null, string? token = null) =>
        await BodyAsync(await s.Api.PostAsync($"{Raporty}/{kod}/wykonaj", new { parametry = parametry ?? new { } }, token ?? s.Owner), HttpStatusCode.OK);

    private static int Kolumna(JsonElement raport, string klucz) =>
        raport.GetProperty("kolumny").EnumerateArray().Select((k, i) => (Klucz: k.GetProperty("klucz").GetString(), i)).Single(k => k.Klucz == klucz).i;

    private static decimal Suma(JsonElement raport, string klucz) => Dec(raport.GetProperty("podsumowanie")[Kolumna(raport, klucz)]);

    private static List<JsonElement> Wiersze(JsonElement raport) => [.. raport.GetProperty("wiersze").EnumerateArray()];

    [Fact]
    public async Task Katalog_uprawnienia_i_obca_firma()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-12-01", Pozycja("Usługa", "1", "100"));
        var kody = (await s.Api.GetJsonAsync(Raporty, s.Viewer)).GetProperty("raporty").EnumerateArray().Select(r => r.GetProperty("kod").GetString()!).ToList();
        Kody.ShouldBeSubsetOf(kody);

        // Rola z samą sprzedażą widzi tylko raporty ze sprzedaży, a metryka z KPiR jest odrzucana przy uruchomieniu.
        var czlonek = await s.Api.AddMemberWithoutPermissionsAsync(factory, s.Owner, s.Tenant);
        var rola = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/role", new { nazwa = "Sprzedawca", uprawnienia = RaportyISprzedaz }, s.Owner), HttpStatusCode.Created));
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{czlonek.UserId}/role/{rola}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await s.Api.GetJsonAsync(Raporty, czlonek.AccessToken)).GetProperty("raporty").EnumerateArray().Select(r => r.GetProperty("kod").GetString())
            .ShouldBe(["dokumenty.rejestr", "porownanie.rok_do_roku", "sprzedaz.kontrahenci"], ignoreOrder: true);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Raporty}/porownanie.rok_do_roku/wykonaj", czlonek.AccessToken, new { parametry = new { metryka = "kpir_przychody" } })).ShouldBe(HttpStatusCode.Forbidden);
        Suma(await RaportAsync(s, "porownanie.rok_do_roku", new { metryka = "sprzedaz_netto" }, czlonek.AccessToken), "rok").ShouldBe(100m);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Raporty}/dokumenty.rejestr/wykonaj", czlonek.AccessToken, new { parametry = new { zakres = "zakup" } })).ShouldBe(HttpStatusCode.Forbidden);
        Wiersze(await RaportAsync(s, "dokumenty.rejestr", token: czlonek.AccessToken)).Count.ShouldBe(1);

        foreach (var kod in new[] { "dokumenty.rejestr", "sprzedaz.kontrahenci", "sprzedaz.katalog", "rozrachunki.otwarte", "rozrachunki.przeplywy" })
        {
            Wiersze(await RaportAsync(s, kod, token: s.Other)).ShouldBeEmpty(kod);
        }

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Raporty}/kpir.wynik/wykonaj", s.Owner, new { parametry = new { rok = "2026.5" } })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Raporty}/dokumenty.rejestr/wykonaj", s.Owner, new { parametry = new { od = "2026-12-31", @do = "2026-01-01" } })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Ksiega_i_wynik_zgadzaja_sie_z_modulem_KPiR()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-03-05", Pozycja("Usługa", "1", "1000"));
        await FakturaAsync(s, "2026-11-05", Pozycja("Usługa", "3", "333.33"));
        await ZakupAsync(s, "Z/1", "2026-03-10", "400.55");
        foreach (var okres in new[] { "2026-03", "2026-11" })
        {
            await BodyAsync(await s.Api.PostAsync("/api/v1/kpir/wpisy/zaksieguj", new { okres }, s.Owner), HttpStatusCode.OK);
        }

        var raport = await RaportAsync(s, "kpir.przychody_koszty", new { rok = "2026" });
        var dochod = await s.Api.GetJsonAsync("/api/v1/kpir/dochod?rok=2026", s.Owner);
        Suma(raport, "przychody").ShouldBe(Dec(dochod.GetProperty("przychod")));
        Suma(raport, "przychody").ShouldBe(1999.99m);
        Suma(raport, "koszty").ShouldBe(Dec(dochod.GetProperty("kosztyUzyskaniaPrzychodu")));
        var wiersze = Wiersze(raport);
        wiersze.Count.ShouldBe(12);

        var marzec = await s.Api.GetJsonAsync("/api/v1/kpir/podsumowanie?okres=2026-03", s.Owner);
        Dec(wiersze[2][1]).ShouldBe(Dec(marzec.GetProperty("kolumny").EnumerateArray().Single(k => k.GetProperty("kod").GetString() == "przychod_sprzedaz").GetProperty("miesiac")));
        (Dec(wiersze[2][2]), Dec(wiersze[11][4])).ShouldBe((400.55m, 1999.99m));
        raport.GetProperty("wykres").GetProperty("serie").EnumerateArray().Select(x => x.GetString()).ShouldBe(["przychody", "koszty"]);

        var wynik = Wiersze(await RaportAsync(s, "kpir.wynik"));
        Dec(wynik[^1][1]).ShouldBe(Dec(dochod.GetProperty("dochod")));
        wynik[1][2].GetString().ShouldNotBeNullOrEmpty(); // brak spisu z natury

        var porownanie = await RaportAsync(s, "porownanie.rok_do_roku", new { rok = "2026", metryka = "kpir_koszty" });
        (Suma(porownanie, "rok"), Suma(porownanie, "rokPoprzedni"), porownanie.GetProperty("podsumowanie")[4].ValueKind).ShouldBe((400.55m, 0m, JsonValueKind.Null));
    }

    [Fact]
    public async Task Sprzedaz_wedlug_pozycji_i_kontrahenta_rowna_sie_sumie_faktur()
    {
        var s = await SetupAsync();
        var laptop = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/katalog", new { kod = "LAP", nazwa = "Laptop", rodzaj = "towar", jednostka = "szt", cenaNetto = "99.99", waluta = "PLN", stawkaVat = "23" }, s.Owner), HttpStatusCode.Created));
        var pierwsza = await FakturaAsync(s, "2026-11-10", Pozycja("Laptop 15 cali", "3", "99.99", laptop), Pozycja("Dostawa", "1", "10.01"));
        await FakturaAsync(s, "2026-12-01", Pozycja("Laptop", "1", "80", laptop));
        await KorektaAsync(s, pierwsza, Pozycja("Laptop 15 cali", "2", "99.99", laptop), Pozycja("Dostawa", "1", "10.01"));
        await BodyAsync(await s.Api.PostAsync(Faktury, Dane(s, "2026-12-02", null, Pozycja("Szkic", "1", "5000")), s.Owner), HttpStatusCode.Created);

        var faktury = (await s.Api.GetJsonAsync($"{Faktury}?status=Wystawiona&limit=100", s.Owner)).GetProperty("items").EnumerateArray().ToList();
        faktury.Count.ShouldBe(3);
        var netto = faktury.Sum(f => Dec(f.GetProperty("nettoRazem")));
        var brutto = faktury.Sum(f => Dec(f.GetProperty("bruttoRazem")));

        var towary = await RaportAsync(s, "sprzedaz.katalog");
        (Suma(towary, "nettoPln.suma"), Suma(towary, "bruttoPln.suma")).ShouldBe((netto, brutto));
        var w = Wiersze(towary);
        w.Select(x => (x[0].GetString(), x[1].GetString(), Dec(x[3]), Dec(x[4]))).ShouldBe([("LAP", "Laptop", 3m, 279.98m), (null, "Dostawa", 1m, 10.01m)]);

        var klienci = await RaportAsync(s, "sprzedaz.kontrahenci");
        var k = Wiersze(klienci).ShouldHaveSingleItem();
        (k[0].GetString(), k[2].GetInt32(), Dec(k[3]), Dec(k[5])).ShouldBe(("Klient SA", 3, netto, brutto));

        var rejestr = await RaportAsync(s, "dokumenty.rejestr", new { od = "2026-01-01", @do = "2026-12-31" });
        Wiersze(rejestr).Sum(x => Dec(x[Kolumna(rejestr, "bruttoPln")])).ShouldBe(brutto);
        Suma(await RaportAsync(s, "porownanie.rok_do_roku", new { metryka = "sprzedaz_netto" }), "rok").ShouldBe(netto);
    }

    [Fact]
    public async Task Vat_i_rozrachunki_zgadzaja_sie_z_modulami()
    {
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-10-05", Pozycja("Usługa", "1", "1000"));
        await FakturaAsync(s, "2026-11-05", Pozycja("Usługa", "1", "3000"));
        await ZakupAsync(s, "Z/1", "2026-10-06", "2000");

        var vat = await RaportAsync(s, "vat.zestawienie", new { rok = "2026" });
        var wiersze = Wiersze(vat);
        wiersze.Count.ShouldBe(12);
        foreach (var okres in new[] { "2026-10", "2026-11", "2026-12" })
        {
            var r = await s.Api.GetJsonAsync($"/api/v1/vat/rozliczenia/{okres}", s.Owner);
            var w = wiersze.Single(x => x[0].GetString() == okres);
            foreach (var pole in new[] { "vatNalezny", "vatNaliczony", "zPrzeniesienia", "doWplaty", "doZwrotu", "doPrzeniesienia" })
            {
                Dec(w[Kolumna(vat, pole)]).ShouldBe(Dec(r.GetProperty(pole)), $"{okres} {pole}");
            }
        }

        Suma(vat, "podstawaSprzedazy").ShouldBe(4000m);

        // Zapłaty: częściowa wpłata, wypłata, anulowana wpłata (nie liczy się).
        var rozrachunek = (await s.Api.GetJsonAsync($"/api/v1/rozrachunki?dokumentId={faktura}", s.Owner)).GetProperty("items")[0];
        async Task<Guid> Zaplata(string kierunek, string data, string kwota, object? alokacje = null) =>
            Id(await BodyAsync(await s.Api.PostAsync("/api/v1/platnosci", new { kierunek, data, kwota, kontrahentId = s.Kontrahent, alokacje }, s.Owner), HttpStatusCode.Created));
        await Zaplata("Wplyw", "2026-10-20", "500", new[] { new { rozrachunekId = Id(rozrachunek) } });
        await Zaplata("Wyplyw", "2026-12-01", "120.50");
        var anulowana = await Zaplata("Wplyw", "2026-12-02", "999");
        await BodyAsync(await s.Api.PostAsync($"/api/v1/platnosci/{anulowana}/anuluj", new { powod = "pomyłka" }, s.Owner), HttpStatusCode.OK);

        var przeplywy = await RaportAsync(s, "rozrachunki.przeplywy");
        Wiersze(przeplywy).Select(x => (x[1].GetString(), Dec(x[2]), Dec(x[3]), Dec(x[5]))).ShouldBe([("2026-10", 500m, 0m, 500m), ("2026-12", 0m, 120.50m, 379.50m)]);
        Suma(przeplywy, "saldo").ShouldBe(379.50m);

        var otwarte = await RaportAsync(s, "rozrachunki.otwarte", new { filtr1 = "Naleznosc" });
        var lista = (await s.Api.GetJsonAsync("/api/v1/rozrachunki?otwarte=true&rodzaj=Naleznosc&limit=100", s.Owner)).GetProperty("items").EnumerateArray().ToList();
        Wiersze(otwarte).Count.ShouldBe(lista.Count);
        Suma(otwarte, "saldo").ShouldBe(lista.Sum(r => Dec(r.GetProperty("saldo"))));
        Suma(otwarte, "saldo").ShouldBe(4420m);
        Wiersze(await RaportAsync(s, "rozrachunki.otwarte")).Count.ShouldBe(lista.Count + 1);
    }

    [Fact]
    public async Task Przychody_ryczaltu_zgadzaja_sie_z_ewidencja()
    {
        var s = await SetupAsync("Ryczalt");
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/stawka-ryczaltu", new { odDnia = "2026-01-01", wartosc = "12" }, s.Owner), HttpStatusCode.OK);
        var ids = new List<Guid>();
        foreach (var (data, kwoty) in new[]
        {
            ("2026-02-10", new Dictionary<string, string> { ["12"] = "1000", ["3"] = "200.40" }), ("2026-04-10", new Dictionary<string, string> { ["12"] = "300" }),
        })
        {
            ids.Add(Id(await BodyAsync(await s.Api.PostAsync("/api/v1/ewidencja-przychodow", new { dataPrzychodu = data, numerDowodu = "D/" + data, kwoty }, s.Owner), HttpStatusCode.Created)));
        }

        await BodyAsync(await s.Api.PostAsync("/api/v1/ewidencja-przychodow/zaksieguj", new { ids }, s.Owner), HttpStatusCode.OK);
        var raport = await RaportAsync(s, "ryczalt.przychody", new { rok = "2026" });
        var ewidencja = await RaportAsync(s, "ryczalt.ewidencja", new { rok = "2026" });
        (Suma(raport, "razem"), Suma(raport, "stopa_12"), Suma(raport, "stopa_3")).ShouldBe((1500.40m, 1300m, 200.40m));
        Suma(raport, "razem").ShouldBe(Suma(ewidencja, "razem"));
        Dec(Wiersze(raport)[11][Kolumna(raport, "narastajaco")]).ShouldBe(1500.40m);
        Suma(await RaportAsync(s, "porownanie.rok_do_roku", new { metryka = "ryczalt_przychody" }), "rok").ShouldBe(1500.40m);
    }
}
