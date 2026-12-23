using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Zakupy z podatkiem rozliczanym przez nabywcę (05b-5, ADR-086): dokument → podatek należny i naliczony → rozliczenie → pola K_23–K_32 w JPK_V7M zgodnym z XSD.</summary>
public sealed class ZakupyZagraniczneTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/zakupy";
    private const string Zapisy = "/api/v1/vat/zapisy";
    private static readonly string[] Naleznosci = ["P_23", "P_24", "P_27", "P_28", "P_29", "P_30", "P_31", "P_32", "P_37", "P_38", "P_42", "P_43", "P_51"];

    private sealed record Stan(AuthApi Api, string Owner);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(Tekst(e, pole)!, CultureInfo.InvariantCulture);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<Stan> SetupAsync(string? status = "CzynnyPodatnik")
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (_, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Testowy", dataRozpoczeciaEwidencji = "2026-01-01", email = "podatnik@example.com",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma/podatnik", new
        {
            imiePierwsze = "Jan", nazwisko = "Testowy", dataUrodzenia = "1980-01-01", kodUrzedu = "1471", kodUrzeduOd = "2026-01-01",
        }, owner), HttpStatusCode.OK);
        foreach (var (rodzaj, wartosc) in new[] { ("status-vat", status), ("okres-vat", "Miesieczny") })
        {
            if (wartosc is not null)
            {
                (await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{rodzaj}", new { odDnia = "2026-01-01", wartosc }, owner)).IsSuccessStatusCode.ShouldBeTrue();
            }
        }

        return new Stan(api, owner);
    }

    private static object Dane(
        string numer, string? rodzaj, string netto, string wystawienie = "2026-10-08", string? dostawa = null, string? stawka = "23", string kategoria = "uslugi_obce", string? nip = "DE123456789",
        string? waluta = null, object? korekta = null, string? vat = null, string? wplyw = null) => new
    {
        numerObcy = numer, dataWystawienia = wystawienie, dataSprzedazy = dostawa, dataWplywu = wplyw ?? "2026-12-01", rodzajZagraniczny = rodzaj, waluta, korekta,
        dostawca = new { nazwa = "Lieferant GmbH", nip, kodKraju = "DE", adresL1 = "Weg 1", adresL2 = "10115 Berlin" },
        pozycje = new[] { new { opis = "Pozycja", kategoria, netto, stawkaVat = stawka, vat } },
    };

    private static async Task<JsonElement> SzkicAsync(Stan s, object dane, string typ = "FZ") =>
        await BodyAsync(await s.Api.PostAsync($"{Url}?typ={typ}", dane, s.Owner), HttpStatusCode.Created);

    private async Task<JsonElement> ZakupAsync(Stan s, object dane, string typ = "FZ")
    {
        var d = await BodyAsync(await s.Api.PostAsync($"{Url}/{Id(await SzkicAsync(s, dane, typ))}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return d;
    }

    private static async Task<List<JsonElement>> ZapisyAsync(Stan s, Guid dokument) =>
        [.. (await s.Api.GetJsonAsync($"{Zapisy}?limit=100", s.Owner)).GetProperty("items").EnumerateArray().Where(z => z.GetProperty("dokumentId").GetGuid() == dokument)
            .OrderByDescending(z => Tekst(z, "rejestr"), StringComparer.Ordinal)];

    private static List<string?> Ostrzezenia(JsonElement d) => [.. d.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString())];

    private static async Task<XElement> PlikAsync(Stan s, string miesiac)
    {
        await BodyAsync(await s.Api.PostAsync($"/api/v1/vat/rozliczenia/{miesiac}/zatwierdz", new { }, s.Owner), HttpStatusCode.OK);
        var id = Id((await BodyAsync(await s.Api.PostAsync("/api/v1/jpk/v7", new { miesiac, celZlozenia = 1 }, s.Owner), HttpStatusCode.Created)).GetProperty("plik"));
        (await s.Api.GetJsonAsync($"/api/v1/kpir/jpk/{id}/walidacja", s.Owner)).GetProperty("poprawny").GetBoolean().ShouldBeTrue();
        using var r = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kpir/jpk/{id}/plik", null, s.Owner);
        return XDocument.Parse(await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Root!;
    }

    private static string? Pole(XElement e, string nazwa) => e.Descendants(e.Name.Namespace + nazwa).FirstOrDefault()?.Value;

    [Fact]
    public async Task Podatek_nalezny_i_naliczony_trafiaja_do_jednego_okresu_i_do_pliku()
    {
        var s = await SetupAsync();

        // Faktura z 20.11 za dostawę z 7.10: obowiązek 15.11, więc podatek i kurs są z listopada; koszt po kursie sprzed wystawienia.
        factory.KursyNbp.Dodaj("SEK", Domain.KursyWalut.TabelaKursow.A, new DateOnly(2026, 11, 13), 0.4000m);
        factory.KursyNbp.Dodaj("SEK", Domain.KursyWalut.TabelaKursow.A, new DateOnly(2026, 11, 19), 0.5000m);
        var wnt = await ZakupAsync(s, Dane("RE-1", "wnt", "1000", "2026-11-20", "2026-10-07", waluta: "SEK"));
        (Dec(wnt, "vatNalezny"), Dec(wnt, "vatOdliczony"), Dec(wnt, "kosztRazem"), Tekst(wnt, "dzienObowiazkuVat")).ShouldBe((92m, 92m, 500m, "2026-11-15"));
        Dec(wnt.GetProperty("kursVat"), "kurs").ShouldBe(0.4m);
        var zapisy = await ZapisyAsync(s, Id(wnt));
        zapisy.Select(z => (Tekst(z, "rejestr"), Tekst(z, "miesiac"), Tekst(z, "zasada"), Dec(z, "nettoRazem"), Dec(z, "kwotaPodatku"))).ShouldBe(
            [("Zakup", "2026-11", "zakup_zagraniczny", 400m, 92m), ("Sprzedaz", "2026-11", "zakup_zagraniczny", 400m, 92m)]);

        // Późne otrzymanie faktury nie przesuwa odliczenia (art. 86 ust. 10b pkt 2–3).
        await ZakupAsync(s, Dane("RE-2", "import-uslug-ue", "200", "2026-11-05"));
        await ZakupAsync(s, Dane("RE-3", "import-uslug", "300", "2026-11-06", nip: null));
        await ZakupAsync(s, Dane("RE-4", "dostawa-nabywca", "100", "2026-11-07", stawka: "8"));
        var bezOdliczenia = Id(await ZakupAsync(s, Dane("RE-5", "import-uslug-ue", "50", "2026-11-08", kategoria: "reprezentacja")));
        Tekst((await ZapisyAsync(s, bezOdliczenia)).ShouldHaveSingleItem(), "rejestr").ShouldBe("Sprzedaz");

        var plik = await PlikAsync(s, "2026-11");
        Naleznosci.Select(p => Pole(plik, p)).ShouldBe(["400", "92", "300", "69", "250", "58", "100", "8", "1050", "227", "1000", "215", "12"]);
        var ns = plik.Name.Namespace;
        var wiersz = plik.Descendants(ns + "SprzedazWiersz").Single(w => Pole(w, "DowodSprzedazy") == "RE-1");
        (Pole(wiersz, "KodKrajuNadaniaTIN"), Pole(wiersz, "NrKontrahenta"), Pole(wiersz, "K_23"), Pole(wiersz, "K_24")).ShouldBe(("DE", "123456789", "400.00", "92.00"));
        plik.Descendants(ns + "ZakupWiersz").Count().ShouldBe(4);

        // Anulowanie po rozliczeniu odwraca oba zapisy.
        await BodyAsync(await s.Api.PostAsync($"{Url}/{Id(wnt)}/anuluj", new { powod = "Pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await ZapisyAsync(s, Id(wnt))).Count(z => Tekst(z, "rodzaj") == "Storno").ShouldBe(2);
        Tekst(await s.Api.GetJsonAsync("/api/v1/vat/rozliczenia/2026-11", s.Owner), "status").ShouldBe("WymagaKorekty");
    }

    [Fact]
    public async Task Korekta_idzie_wg_przyczyny_i_dziedziczy_rodzaj_z_dokumentu_pierwotnego()
    {
        var s = await SetupAsync();
        var pierwotny = Id(await ZakupAsync(s, Dane("RE-1", "import-uslug-ue", "1000", "2026-09-10")));
        async Task<List<JsonElement>> KorektaAsync(string numer, string przyczyna, string netto) => await ZapisyAsync(s, Id(await ZakupAsync(
            s, Dane(numer, null, netto, "2026-11-10", stawka: null, korekta: new { korygowanyId = pierwotny, przyczynaKod = przyczyna }), "FZK")));

        var opust = await KorektaAsync("K-1", "opust", "-100");
        opust.Select(z => (Tekst(z, "miesiac"), Dec(z, "kwotaPodatku"))).ShouldBe([("2026-11", -23m), ("2026-11", -23m)]);
        var blad = await KorektaAsync("K-2", "pomylka", "10");
        blad.Select(z => (Tekst(z, "miesiac"), Dec(z, "kwotaPodatku"))).ShouldBe([("2026-09", 2.3m), ("2026-09", 2.3m)]);
    }

    [Fact]
    public async Task Metoda_kasowa_wstrzymuje_tylko_odliczenie()
    {
        var s = await SetupAsync();
        (await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/kasowy-vat", new { odDnia = "2026-01-01", wartosc = "tak" }, s.Owner)).IsSuccessStatusCode.ShouldBeTrue();
        var zapisy = await ZapisyAsync(s, Id(await ZakupAsync(s, Dane("RE-1", "import-uslug-ue", "100"))));
        zapisy.Select(z => (Tekst(z, "rejestr"), Tekst(z, "status"), Tekst(z, "powodOczekiwania"))).ShouldBe([("Zakup", "Oczekujacy", "zaplata"), ("Sprzedaz", "Ujety", null)]);
    }

    [Fact]
    public async Task Zwolniony_z_VAT_ma_podatek_w_koszcie_bez_ewidencji_a_warunki_sa_sprawdzane()
    {
        var s = await SetupAsync("ZwolnionyPodmiotowo");
        var szkic = await SzkicAsync(s, Dane("RE-1", "import-uslug-ue", "100", nip: null));
        Ostrzezenia(szkic).ShouldBe(["zakup.ostrzezenie.vat_9m", "zakup.ostrzezenie.vat_ue_dostawcy"]);
        (Dec(szkic, "vatNalezny"), Dec(szkic, "vatOdliczony"), Dec(szkic, "kosztRazem")).ShouldBe((23m, 0m, 123m));
        (await ZapisyAsync(s, Id(await ZakupAsync(s, Dane("RE-2", "import-uslug-ue", "200"))))).ShouldBeEmpty();

        async Task<List<string>> BledyAsync(object dane, string typ = "FZ") =>
            [.. (await BodyAsync(await s.Api.PostAsync($"{Url}?typ={typ}", dane, s.Owner), HttpStatusCode.BadRequest)).GetProperty("errors").EnumerateObject().Select(p => p.Name)];
        (await BledyAsync(Dane("B-1", "nieznany", "10"))).ShouldBe(["rodzajZagraniczny"]);
        (await BledyAsync(Dane("B-2", "wnt", "10"), "PAR")).ShouldBe(["rodzajZagraniczny"]);
        (await BledyAsync(Dane("B-3", "wnt", "10", stawka: null, vat: "2"))).ShouldBe(["pozycje[0].vat", "pozycje[0].stawkaVat"], ignoreOrder: true);

        var pole = (await s.Api.GetJsonAsync($"{Url}/metadane-formularza?typ=FZ", s.Owner)).GetProperty("pola").EnumerateArray().Single(p => Tekst(p, "name") == "rodzajZagraniczny");
        pole.GetProperty("options").EnumerateArray().Select(o => Tekst(o, "value")).ShouldBe(["wnt", "import-uslug-ue", "import-uslug", "dostawa-nabywca"]);

        var bezStatusu = await SetupAsync(null);
        var id = Id(await SzkicAsync(bezStatusu, Dane("RE-1", "wnt", "100")));
        Tekst(await BodyAsync(await bezStatusu.Api.PostAsync($"{Url}/{id}/zatwierdz", null, bezStatusu.Owner), HttpStatusCode.UnprocessableEntity), "code").ShouldBe("zakup.brak_statusu_vat");
    }
}
