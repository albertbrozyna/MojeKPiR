using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Informacja podsumowująca VAT-UE (08c, ADR-087): dokumenty → ewidencja → informacja miesiąca → XML → korekta VAT-UEK.</summary>
public sealed class InformacjeVatUeTests(RejestryOnlineFactory factory) : IClassFixture<RejestryOnlineFactory>
{
    private const string Url = "/api/v1/vat/ue";
    private const string Zapisy = "/api/v1/vat/zapisy";
    private static readonly string[] TypyFv = ["FV"];
    private static readonly string[] TypyKorekt = ["FVK"];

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

    private async Task<Stan> SetupAsync(string statusVat = "CzynnyPodatnik")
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
        foreach (var (rodzaj, wartosc) in new[] { ("status-vat", statusVat), ("okres-vat", "Miesieczny") })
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

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(Tekst(e, pole)!, CultureInfo.InvariantCulture);

    private async Task<Guid> WntAsync(Stan s, string numer, string netto, string? nip = "FR12345678901")
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy?typ=FZ", new
        {
            numerObcy = numer, dataWystawienia = "2026-11-05", dataWplywu = "2026-11-06", rodzajZagraniczny = "wnt",
            dostawca = new { nazwa = "Fournisseur", nip, kodKraju = "FR", adresL1 = "Rue 1", adresL2 = "75001 Paris" },
            pozycje = new[] { new { opis = "Towar", kategoria = "uslugi_obce", netto, stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{id}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private static Task<JsonElement> InformacjaAsync(Stan s, string miesiac = "2026-11") => s.Api.GetJsonAsync($"{Url}/{miesiac}", s.Owner);

    private static Task<HttpResponseMessage> ZatwierdzAsync(Stan s, object body, string miesiac = "2026-11") => s.Api.PostAsync($"{Url}/{miesiac}/zatwierdz", body, s.Owner);

    private static async Task<XElement> XmlAsync(Stan s, string zapytanie = "")
    {
        using var r = await s.Api.SendAsync(HttpMethod.Get, $"{Url}/2026-11/plik{zapytanie}", null, s.Owner);
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        return XDocument.Parse(await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Root!;
    }

    private static List<string> Wartosci(XElement e) => [.. e.Elements().Single(x => x.Name.LocalName == "PozycjeSzczegolowe").Elements().Select(g => string.Join('|', g.Elements().Select(p => p.Value)))];

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode status, string kod) => Tekst(await BodyAsync(r, status), "code").ShouldBe(kod);

    private static async Task<List<string?>> OstrzezeniaSzkicuAsync(Stan s, string stawka, string sprzedaz)
    {
        var dane = Dane(s.Niemiecki, sprzedaz, sprzedaz, "100.00", null, stawka);
        var przeliczone = await BodyAsync(await s.Api.PostAsync("/api/v1/faktury/przelicz", dane, s.Owner), HttpStatusCode.OK);
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", dane, s.Owner), HttpStatusCode.Created));
        var odczyt = (await s.Api.GetJsonAsync($"/api/v1/faktury/{id}", s.Owner)).GetProperty("data");
        List<string?> Kody(JsonElement f) => [.. f.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString())];
        Kody(odczyt).ShouldBe(Kody(przeliczone), "podgląd i zapisany szkic ostrzegają tak samo");
        return Kody(odczyt);
    }

    private static async Task RejestracjaUeAsync(Stan s, string wartosc, string od) =>
        (await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/rejestracja-vat-ue", new { odDnia = od, wartosc }, s.Owner)).IsSuccessStatusCode.ShouldBeTrue();

    [Fact]
    public async Task Ostrzezenia_zaleza_od_rejestracji_firmy_do_vat_ue_w_dniu_transakcji()
    {
        var s = await SetupAsync();
        (await OstrzezeniaSzkicuAsync(s, "np-ue", "2026-11-10")).ShouldContain("faktura.ostrzezenie.vat_ue"); // firma nie podała, czy jest zarejestrowana

        await RejestracjaUeAsync(s, "nie", "2026-01-01");
        await RejestracjaUeAsync(s, "tak", "2026-12-01");
        var przed = await OstrzezeniaSzkicuAsync(s, "np-ue", "2026-11-10");
        przed.ShouldContain("faktura.ostrzezenie.vat_ue_niezarejestrowana");
        przed.ShouldNotContain("faktura.ostrzezenie.vat_ue");
        (await OstrzezeniaSzkicuAsync(s, "wdt", "2026-12-05")).ShouldBe(["faktura.ostrzezenie.dowody"]);
        (await OstrzezeniaSzkicuAsync(s, "23", "2026-11-10")).ShouldBeEmpty();

        foreach (var dzien in new[] { "2026-11-10", "2026-12-05" })
        {
            await FakturaAsync(s, Dane(s.Niemiecki, dzien, dzien, "100.00", null, "np-ue"));
        }

        List<string?> Kody(JsonElement i) => [.. i.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString())];
        Kody(await InformacjaAsync(s)).ShouldContain("vat.ostrzezenie.ue_niezarejestrowana");
        Kody(await InformacjaAsync(s, "2026-12")).ShouldNotContain("vat.ostrzezenie.ue_niezarejestrowana");
        Kody(await InformacjaAsync(s, "2026-10")).ShouldBeEmpty();

        var zakup = await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy?typ=FZ", new
        {
            numerObcy = "U/1", dataWystawienia = "2026-11-05", dataWplywu = "2026-11-06", rodzajZagraniczny = "import-uslug-ue",
            dostawca = new { nazwa = "Fournisseur", nip = "FR12345678901", kodKraju = "FR", adresL1 = "Rue 1", adresL2 = "75001 Paris" },
            pozycje = new[] { new { opis = "Usługa", kategoria = "uslugi_obce", netto = "10.00", stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created);
        Kody(zakup).ShouldContain("zakup.ostrzezenie.vat_ue_niezarejestrowana");
    }

    [Theory]
    [InlineData("ZwolnionyPodmiotowo", "wdt", true)]
    [InlineData("ZwolnionyPodmiotowo", "np-ue", false)]
    [InlineData("ZwolnionyPrzedmiotowo", "wdt", false)]
    public async Task Dostawa_do_ue_przez_zwolnionego_ze_wzgledu_na_obrot_daje_ostrzezenie(string status, string stawka, bool oczekiwane)
    {
        var s = await SetupAsync(status);
        (await OstrzezeniaSzkicuAsync(s, stawka, "2026-11-10")).Contains("faktura.ostrzezenie.wdt_zwolniony").ShouldBe(oczekiwane);
    }

    [Fact]
    public async Task Zwolniony_z_VAT_wykazuje_uslugi_i_nabycia_wprost_z_dokumentow()
    {
        var s = await SetupAsync("ZwolnionyPodmiotowo");
        (await InformacjaAsync(s)).GetProperty("ostrzezenia").GetArrayLength().ShouldBe(0);
        var usluga = await FakturaAsync(s, Dane(s.Niemiecki, "2026-11-10", "2026-11-12", "1000.40", null, "np-ue"));
        await FakturaAsync(s, Dane(s.Niemiecki, "2026-11-10", "2026-12-02", "7.00", null, "np-ue")); // decyduje dzień wykonania usługi
        await FakturaAsync(s, Dane(s.Niemiecki, "2026-11-10", "2026-11-12", "300.00", null, "wdt")); // zwolniony nie dokonuje WDT (art. 13 ust. 6)
        await FakturaAsync(s, Dane(s.Polski, "2026-11-10", "2026-11-12", "50.00", null, "np"));
        await WntAsync(s, "FR/1", "500.00");

        (await s.Api.GetJsonAsync($"{Zapisy}?limit=100", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(0, "zwolniony nie prowadzi ewidencji VAT");
        var i = await InformacjaAsync(s);
        (Dec(i, "dostawy"), Dec(i, "nabycia"), Dec(i, "uslugi")).ShouldBe((0m, 500m, 1007m));
        i.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldBe(["vat.ostrzezenie.ue_zwolniony"]);
        (await s.Api.GetJsonAsync("/api/v1/kalendarz?dataOd=2026-12-20&dataDo=2026-12-31", s.Owner)).EnumerateArray().Select(w => Tekst(w, "link")).ShouldContain("/vat/ue/2026-11");

        await BodyAsync(await ZatwierdzAsync(s, new { }), HttpStatusCode.OK);
        Wartosci(await XmlAsync(s)).ShouldBe(["FR|12345678901|500|1", "DE|123456789|1007"]);

        // Zmniejszenie z przyczyny późniejszej należy do miesiąca korekty, a pierwotna informacja się nie zmienia.
        var korekta = Id(await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{Id(usluga)}/korekty", null, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"/api/v1/faktury/{korekta}", Dane(s.Niemiecki, "2026-11-10", "2026-12-15", "800.40", "opust", "np-ue"), s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{korekta}/wystaw", null, s.Owner), HttpStatusCode.OK);
        Dec(await InformacjaAsync(s, "2026-12"), "uslugi").ShouldBe(-200m);
        Tekst(await InformacjaAsync(s), "status").ShouldBe("Zatwierdzone");

        // Po przejściu na czynnego podatnika wcześniejsze dokumenty nadal liczą się tylko raz.
        await BodyAsync(await s.Api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-12-16", wartosc = "CzynnyPodatnik" }, s.Owner), HttpStatusCode.OK);
        await FakturaAsync(s, Dane(s.Niemiecki, "2026-12-17", "2026-12-17", "900.00", null, "np-ue"));
        Dec(await InformacjaAsync(s, "2026-12"), "uslugi").ShouldBe(700m);
        Dec(await InformacjaAsync(s), "uslugi").ShouldBe(1007m);
    }

    [Fact]
    public async Task Informacja_korekta_i_pliki()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, Dane(s.Niemiecki, "2026-11-05", "2026-11-05", "1000.40", null, "np-ue"));
        var wdt = Id(await FakturaAsync(s, Dane(s.Niemiecki, "2026-11-07", "2026-11-07", "300", null, "wdt")));
        var wnt = await WntAsync(s, "FR-1", "200");

        var i = await InformacjaAsync(s);
        (Tekst(i, "status"), Dec(i, "dostawy"), Dec(i, "nabycia"), Dec(i, "uslugi"), Tekst(i, "termin")).ShouldBe(("Robocze", 0m, 200m, 1000m, "2026-12-28"));
        i.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldBe(["vat.ostrzezenie.ue_dowody"]);
        await UjmijAsync(s, await ZapisAsync(s, wdt), "2026-11-20");
        Dec(await InformacjaAsync(s), "razem").ShouldBe(1500m);

        // Numer niepotwierdzony w VIES jest wskazany z nazwy, ale nie zatrzymuje zatwierdzenia.
        factory.Rejestry.Wazny = false;
        await BodyAsync(await s.Api.PostAsync($"/api/v1/kontrahenci/{s.Niemiecki}/weryfikacje/vies", new { }, s.Owner), HttpStatusCode.OK);
        i = await InformacjaAsync(s);
        i.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldBe(["vat.ostrzezenie.ue_vies"]);
        i.GetProperty("niepotwierdzoneVies").EnumerateArray().Select(o => o.GetString()).ShouldBe(["DE123456789"]);

        await KodAsync(await ZatwierdzAsync(s, new { razem = "1200" }), HttpStatusCode.Conflict, "vat.ewidencja_zmieniona");
        var v1 = await BodyAsync(await ZatwierdzAsync(s, new { razem = "1500" }), HttpStatusCode.OK);
        (Tekst(v1, "status"), Tekst(v1.GetProperty("wersje")[0], "formularz")).ShouldBe(("Zatwierdzone", "VAT-UE"));
        var ue = await XmlAsync(s);
        ue.Name.NamespaceName.ShouldBe("http://crd.gov.pl/wzor/2021/01/12/10293/");
        Wartosci(ue).ShouldBe(["DE|123456789|300|1", "FR|12345678901|200|1", "DE|123456789|1000"]);
        await KodAsync(await ZatwierdzAsync(s, new { }), HttpStatusCode.UnprocessableEntity, "vat.ue_bez_zmian");

        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{wnt}/anuluj", new { powod = "Pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        await WntAsync(s, "FR-2", "250");
        var doKorekty = await InformacjaAsync(s);
        (Tekst(doKorekty, "status"), doKorekty.GetProperty("zmiany").GetArrayLength()).ShouldBe(("WymagaKorekty", 1));
        var v2 = await BodyAsync(await ZatwierdzAsync(s, new { uzasadnienie = "Pomyłka w dokumencie" }), HttpStatusCode.OK);
        v2.GetProperty("wersje").EnumerateArray().Select(w => Tekst(w, "formularz")).ShouldBe(["VAT-UE", "VAT-UEK"]);
        var uek = await XmlAsync(s);
        uek.Name.NamespaceName.ShouldBe("http://crd.gov.pl/wzor/2021/01/26/10316/");
        Wartosci(uek).ShouldBe(["FR|12345678901|200|1|FR|12345678901|250|1"]);
        Wartosci(await XmlAsync(s, "?wersja=1")).Count.ShouldBe(3);

        var lista = (await s.Api.GetJsonAsync($"{Url}?rok=2026", s.Owner)).GetProperty("items");
        lista.EnumerateArray().Select(x => Tekst(x, "miesiac")).ShouldBe(["2026-11"]);
        var termin = (await s.Api.GetJsonAsync("/api/v1/kalendarz?dataOd=2026-12-01&dataDo=2027-01-31", s.Owner)).EnumerateArray().Single(t => Tekst(t, "zrodlo") == "vat-ue");
        (Tekst(termin, "data"), Tekst(termin, "link")).ShouldBe(("2026-12-28", "/vat/ue/2026-11"));

        await BazaChroniAsync(s);
    }

    private async Task BazaChroniAsync(Stan s)
    {
        var tenant = (await s.Api.GetJsonAsync("/api/v1/me/kontekst", s.Owner)).GetProperty("activeFirm").GetProperty("id").GetGuid();
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(tenant), TestContext.Current.CancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var sql in new[] { "UPDATE vat_ue_informacje SET wersja = 9", "DELETE FROM vat_ue_informacje" })
        {
            (await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501", sql);
        }
    }

    [Fact]
    public async Task Brak_numeru_i_brak_transakcji_blokuja_zatwierdzenie()
    {
        var s = await SetupAsync();
        await KodAsync(await ZatwierdzAsync(s, new { }), HttpStatusCode.UnprocessableEntity, "vat.ue_brak_transakcji");
        await KodAsync(await ZatwierdzAsync(s, new { }, "2026-12"), HttpStatusCode.UnprocessableEntity, "vat.okres_trwa");
        await WntAsync(s, "FR-1", "200", null);
        (await InformacjaAsync(s)).GetProperty("bezNumeru").EnumerateArray().Select(n => n.GetString()).ShouldBe(["FR-1"]);
        await KodAsync(await ZatwierdzAsync(s, new { }), HttpStatusCode.UnprocessableEntity, "vat.ue_brak_numeru");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Url}/2026-11/plik", null, s.Owner), HttpStatusCode.NotFound, "vat.ue_nie_istnieje");
    }

    [Fact]
    public async Task Authz_walidacja_i_izolacja()
    {
        var s = await SetupAsync();
        await WntAsync(s, "FR-1", "200");
        await BodyAsync(await ZatwierdzAsync(s, new { }), HttpStatusCode.OK);
        var tenant = (await s.Api.GetJsonAsync("/api/v1/me/kontekst", s.Owner)).GetProperty("activeFirm").GetProperty("id").GetGuid();
        var viewer = (await s.Api.AddMemberAsync(factory, s.Owner, tenant, "Viewer")).AccessToken;
        var bezFirmy = (await s.Api.RegisterAndLoginAsync()).AccessToken;
        (HttpMethod M, string Sciezka, object? Body, bool Odczyt)[] trasy =
        [
            (HttpMethod.Get, $"{Url}?rok=2026", null, true), (HttpMethod.Get, $"{Url}/metadane-listy", null, true), (HttpMethod.Get, $"{Url}/metadane-formularza", null, true),
            (HttpMethod.Get, $"{Url}/2026-11", null, true), (HttpMethod.Get, $"{Url}/2026-11/plik", null, true), (HttpMethod.Post, $"{Url}/2026-11/zatwierdz", new { }, false),
        ];
        foreach (var (m, sciezka, body, odczyt) in trasy)
        {
            (await s.Api.StatusOfAsync(m, sciezka, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await s.Api.StatusOfAsync(m, sciezka, bezFirmy, body)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
            (await s.Api.StatusOfAsync(m, sciezka, viewer, body)).ShouldBe(odczyt ? HttpStatusCode.OK : HttpStatusCode.Forbidden, sciezka);
        }

        foreach (var sciezka in new[] { $"{Url}/2026-13", $"{Url}?rok=1", $"{Url}/2026-11/plik?wersja=0" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, sciezka, s.Owner)).ShouldBe(HttpStatusCode.BadRequest, sciezka);
        }

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/2026-11/zatwierdz", s.Owner, new { uzasadnienie = new string('x', 301) })).ShouldBe(HttpStatusCode.BadRequest);
        var (_, obcy) = await s.Api.CreateFirmAsync((await s.Api.RegisterAndLoginAsync()).AccessToken);
        (await s.Api.GetJsonAsync($"{Url}?rok=2026", obcy)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await s.Api.GetJsonAsync($"{Url}/2026-11", obcy)).GetProperty("wersje").GetArrayLength().ShouldBe(0);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/2026-11/plik", obcy)).ShouldBe(HttpStatusCode.NotFound);
    }
}
