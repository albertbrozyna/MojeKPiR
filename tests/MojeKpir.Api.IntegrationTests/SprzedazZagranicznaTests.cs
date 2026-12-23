using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Sprzedaż zagraniczna (05b-4, ADR-085): faktura → ewidencja z oczekiwaniem na dowody → rozliczenie → pola K_11/K_12/K_21/K_22 w JPK_V7M zgodnym z XSD.</summary>
public sealed class SprzedazZagranicznaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Zapisy = "/api/v1/vat/zapisy";
    private static readonly string[] TypyFv = ["FV"];
    private static readonly string[] TypyKorekt = ["FVK"];
    private static readonly string[] Pazdziernik = ["P_11", "P_12", "P_19", "P_21", "P_22", "P_37", "P_38"];
    private static readonly string[] Listopad = ["P_11", "P_21", "P_22", "P_37", "P_51"];

    private sealed record Stan(AuthApi Api, string Owner, Guid Niemiecki, Guid Polski);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Tekst(JsonElement e, string pole) => e.GetProperty(pole).GetString();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<Stan> SetupAsync(string status = "CzynnyPodatnik")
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
        var niemiecki = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "podmiotZagraniczny", rodzajIdentyfikatora = "numerVatUe", identyfikator = "DE123456789", nazwa = "Kunde GmbH", kraj = "DE", dostawca = false, odbiorca = true,
            adres = new { ulica = "Weg", nrBudynku = "2", kodPocztowy = "10115", miejscowosc = "Berlin", kraj = "DE" },
        }, owner), HttpStatusCode.Created));
        var polski = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "KOR", nazwa = "Korekty", typyDokumentow = TypyKorekt, wzorzec = "KOR/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        foreach (var (rodzaj, wartosc) in new[] { ("status-vat", status), ("okres-vat", "Miesieczny") })
        {
            (await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{rodzaj}", new { odDnia = "2026-01-01", wartosc }, owner)).IsSuccessStatusCode.ShouldBeTrue();
        }

        return new Stan(api, owner, niemiecki, polski);
    }

    private static object Dane(Guid kontrahent, string sprzedaz, string wystawienie, string netto, string? przyczyna, params string[] stawki) => new
    {
        dataWystawienia = wystawienie, dataSprzedazy = sprzedaz, kontrahentId = kontrahent, przyczynaKorektyKod = przyczyna,
        pozycje = stawki.Select(s => new { nazwa = "Pozycja", jednostka = "szt", ilosc = "1", cenaJednostkowa = netto, stawkaVat = s }).ToArray(),
    };

    private static async Task<HttpResponseMessage> WystawAsync(Stan s, object dane)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", dane, s.Owner), HttpStatusCode.Created));
        return await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner);
    }

    private async Task<JsonElement> FakturaAsync(Stan s, object dane)
    {
        var f = await BodyAsync(await WystawAsync(s, dane), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return f;
    }

    private static async Task<JsonElement> ZapisAsync(Stan s, Guid dokument) =>
        (await s.Api.GetJsonAsync($"{Zapisy}?limit=100", s.Owner)).GetProperty("items").EnumerateArray().Single(z => z.GetProperty("dokumentId").GetGuid() == dokument);

    private static async Task<string?> UjmijAsync(Stan s, JsonElement zapis, string data) =>
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Zapisy}/{Id(zapis)}/ujecie", new { data }, s.Owner), HttpStatusCode.OK), "miesiac");

    private static async Task<XElement> PlikAsync(Stan s, string miesiac)
    {
        await BodyAsync(await s.Api.PostAsync($"/api/v1/vat/rozliczenia/{miesiac}/zatwierdz", new { }, s.Owner), HttpStatusCode.OK);
        var id = Id((await BodyAsync(await s.Api.PostAsync("/api/v1/jpk/v7", new { miesiac, celZlozenia = 1 }, s.Owner), HttpStatusCode.Created)).GetProperty("plik"));
        (await s.Api.GetJsonAsync($"/api/v1/kpir/jpk/{id}/walidacja", s.Owner)).GetProperty("poprawny").GetBoolean().ShouldBeTrue();
        using var r = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kpir/jpk/{id}/plik", null, s.Owner);
        return XDocument.Parse(await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Root!;
    }

    private static string? Pole(XElement e, string nazwa) => e.Descendants(e.Name.Namespace + nazwa).FirstOrDefault()?.Value;

    private static async Task<List<string?>> OstrzezeniaAsync(Stan s, string okres) =>
        [.. (await s.Api.GetJsonAsync($"/api/v1/vat/rozliczenia/{okres}", s.Owner)).GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString())];

    [Fact]
    public async Task Dostawy_czekaja_na_dowody_a_plik_ma_pola_sprzedazy_zagranicznej()
    {
        var s = await SetupAsync();
        var usluga = await FakturaAsync(s, Dane(s.Niemiecki, "2026-10-05", "2026-10-05", "1000", null, "np-ue"));
        usluga.GetProperty("adnotacje").EnumerateArray().Select(a => a.GetString()).ShouldBe(["odwrotne obciążenie"]);
        usluga.GetProperty("ostrzezenia").EnumerateArray().Select(a => a.GetString()).ShouldContain("faktura.ostrzezenie.vat_ue");
        Tekst(usluga.GetProperty("nabywca"), "nip").ShouldBe("DE123456789");
        await FakturaAsync(s, Dane(s.Polski, "2026-10-06", "2026-10-06", "200", null, "np", "23"));
        var wdt = Id(await FakturaAsync(s, Dane(s.Niemiecki, "2026-10-07", "2026-11-20", "300", null, "wdt")));
        var eksport = Id(await FakturaAsync(s, Dane(s.Niemiecki, "2026-10-08", "2026-10-08", "400", null, "eksport")));

        // Obowiązek przy WDT: 15. dzień następnego miesiąca, bo faktura wyszła później (art. 20 ust. 1).
        var zapisWdt = await ZapisAsync(s, wdt);
        (Tekst(zapisWdt, "status"), Tekst(zapisWdt, "dataVat"), Tekst(zapisWdt, "powodOczekiwania")).ShouldBe(("Oczekujacy", "2026-11-15", "dowody_wdt"));
        var zapisEksportu = await ZapisAsync(s, eksport);
        (Tekst(zapisEksportu, "dataVat"), Tekst(zapisEksportu, "powodOczekiwania")).ShouldBe(("2026-10-08", "dowody_wywozu"));
        (await OstrzezeniaAsync(s, "2026-10")).ShouldNotContain("vat.ostrzezenie.stawka_krajowa");
        (await OstrzezeniaAsync(s, "2026-11")).ShouldContain("vat.ostrzezenie.stawka_krajowa");

        // Korekta przed dowodami czeka razem z fakturą pierwotną, a zmniejszenie nie wymaga potwierdzenia odbioru.
        var korekta = Id(await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{wdt}/korekty", null, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"/api/v1/faktury/{korekta}", Dane(s.Niemiecki, "2026-10-07", "2026-11-25", "250", "opust", "wdt"), s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{korekta}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        var zapisKorekty = await ZapisAsync(s, korekta);
        (Tekst(zapisKorekty, "powodOczekiwania"), Tekst(zapisKorekty, "zasada")).ShouldBe(("dowody_wdt", "korekta_zagraniczna"));

        // WDT zawsze wraca do okresu obowiązku; eksport z dowodami po terminie za październik wchodzi do listopada (art. 41 ust. 7).
        (await UjmijAsync(s, zapisWdt, "2026-12-10")).ShouldBe("2026-11");
        (await UjmijAsync(s, zapisKorekty, "2026-12-10")).ShouldBe("2026-11");
        (await UjmijAsync(s, zapisEksportu, "2026-12-10")).ShouldBe("2026-11");
        (await OstrzezeniaAsync(s, "2026-11")).ShouldBeEmpty();

        var pazdziernik = await PlikAsync(s, "2026-10");
        Pazdziernik.Select(p => Pole(pazdziernik, p)).ShouldBe(["1200", "1000", "200", null, null, "1400", "46"]);
        var wiersz = pazdziernik.Descendants(pazdziernik.Name.Namespace + "SprzedazWiersz").First();
        (Pole(wiersz, "KodKrajuNadaniaTIN"), Pole(wiersz, "NrKontrahenta"), Pole(wiersz, "K_11"), Pole(wiersz, "K_12")).ShouldBe(("DE", "123456789", "1000.00", "1000.00"));
        var listopad = await PlikAsync(s, "2026-11");
        Listopad.Select(p => Pole(listopad, p)).ShouldBe([null, "250", "400", "650", "0"]);
    }

    [Fact]
    public async Task Eksport_z_dowodami_w_terminie_zostaje_w_okresie_a_warunki_sa_sprawdzane()
    {
        var s = await SetupAsync();
        var eksport = Id(await FakturaAsync(s, Dane(s.Niemiecki, "2026-10-08", "2026-10-08", "400", null, "eksport")));
        (await UjmijAsync(s, await ZapisAsync(s, eksport), "2026-11-25")).ShouldBe("2026-10");
        var pozny = Id(await FakturaAsync(s, Dane(s.Niemiecki, "2026-09-08", "2026-09-08", "400", null, "eksport")));
        (await UjmijAsync(s, await ZapisAsync(s, pozny), "2026-12-01")).ShouldBe("2026-12"); // art. 41 ust. 9

        var bezNumeru = await BodyAsync(await WystawAsync(s, Dane(s.Polski, "2026-10-08", "2026-10-08", "10", null, "np-ue")), HttpStatusCode.BadRequest);
        (Tekst(bezNumeru, "code"), bezNumeru.GetProperty("errors").TryGetProperty("kontrahentId", out _)).ShouldBe(("faktura.numer_vat_ue", true));
        Tekst(await BodyAsync(await WystawAsync(s, Dane(s.Niemiecki, "2026-10-08", "2026-10-08", "10", null, "wdt", "23")), HttpStatusCode.UnprocessableEntity), "code")
            .ShouldBe("faktura.transakcja_osobno");

        var stawki = (await s.Api.GetJsonAsync("/api/v1/faktury/metadane-formularza", s.Owner)).GetProperty("polaPozycji").EnumerateArray()
            .Single(p => Tekst(p, "name") == "stawkaVat").GetProperty("options").EnumerateArray().Select(o => Tekst(o, "value")).ToList();
        stawki.ShouldBe(["23", "8", "5", "0", "zw", "wdt", "eksport", "np-ue", "np"]);
    }

    [Fact]
    public async Task Sprzedaz_poza_krajem_nie_wchodzi_do_limitu_zwolnienia()
    {
        var s = await SetupAsync("ZwolnionyPodmiotowo");
        await FakturaAsync(s, Dane(s.Niemiecki, "2026-10-05", "2026-10-05", "300000", null, "np-ue"));
        await FakturaAsync(s, Dane(s.Niemiecki, "2026-10-05", "2026-10-05", "1000", null, "eksport"));
        var limit = await s.Api.GetJsonAsync("/api/v1/vat/limit-zwolnienia?rok=2026", s.Owner);
        decimal.Parse(Tekst(limit, "sprzedaz")!, CultureInfo.InvariantCulture).ShouldBe(1000m);
    }
}
