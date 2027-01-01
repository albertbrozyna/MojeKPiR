using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Ewidencja i rozliczenie VAT (08a, ADR-032): authz, okresy ujęcia, zatwierdzanie i korekty, metoda kasowa, limit zwolnienia, niezmienność, kopia.</summary>
public sealed class VatTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Vat = "/api/v1/vat";
    private const string Zapisy = $"{Vat}/zapisy";
    private const string Rozliczenia = $"{Vat}/rozliczenia";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";
    private static readonly string[] TypyFv = ["FV"];
    private static readonly string[] TypyKorekt = ["FVK"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Kontrahent);

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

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

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) => Tekst(await BodyAsync(r, expected), "code").ShouldBe(kod);

    private static async Task PoleAsync(HttpResponseMessage r, string pole) =>
        (await BodyAsync(r, HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty(pole, out _).ShouldBeTrue(pole);

    private static Task<HttpResponseMessage> UstawAsync(Stan s, string rodzaj, string wartosc, string od) =>
        s.Api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{rodzaj}", new { odDnia = od, wartosc }, s.Owner);

    private async Task<Stan> SetupAsync(string statusVat = "CzynnyPodatnik", string okres = "Miesieczny", bool kasowa = false)
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "KOR", nazwa = "Korekty", typyDokumentow = TypyKorekt, wzorzec = "KOR/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        var s = new Stan(api, tenantId, owner, viewer.AccessToken, other, kontrahent);
        (await UstawAsync(s, "status-vat", statusVat, "2026-01-01")).IsSuccessStatusCode.ShouldBeTrue();
        (await UstawAsync(s, "okres-vat", okres, "2026-01-01")).IsSuccessStatusCode.ShouldBeTrue();
        if (kasowa)
        {
            (await UstawAsync(s, "kasowy-vat", "tak", "2026-01-01")).IsSuccessStatusCode.ShouldBeTrue();
        }

        return s;
    }

    private static object FakturaDane(Stan s, string data, string netto, string stawka, string? przyczyna = null) => new
    {
        dataWystawienia = data, dataSprzedazy = data, kontrahentId = s.Kontrahent, przyczynaKorektyKod = przyczyna,
        podstawaZwolnieniaKod = stawka == "zw" ? "art113ust1" : null,
        pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = netto, stawkaVat = stawka } },
    };

    private async Task<Guid> FakturaAsync(Stan s, string data, string netto = "1000", string stawka = "23")
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", FakturaDane(s, data, netto, stawka), s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private async Task<Guid> KorektaAsync(Stan s, Guid faktura, string dataSprzedazy, string netto, string przyczyna)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{faktura}/korekty", null, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"/api/v1/faktury/{id}", new
        {
            dataWystawienia = "2026-12-20", dataSprzedazy, kontrahentId = s.Kontrahent, przyczynaKorektyKod = przyczyna,
            pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = netto, stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private async Task<Guid> ZakupAsync(Stan s, string numer, string data, string netto = "100", string? wplyw = null, string kategoria = "uslugi_obce")
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = numer, dataWystawienia = data, dataWplywu = wplyw,
            dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Usługa", kategoria, netto, stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{id}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private static async Task<List<JsonElement>> ListaAsync(Stan s, string url) => [.. (await s.Api.GetJsonAsync(url, s.Owner)).GetProperty("items").EnumerateArray()];

    private static async Task<JsonElement> ZapisDokumentuAsync(Stan s, Guid dokument) =>
        (await ListaAsync(s, $"{Zapisy}?limit=100")).Single(z => z.GetProperty("dokumentId").GetGuid() == dokument && Tekst(z, "rodzaj") == "Dokument");

    private static Task<HttpResponseMessage> ZatwierdzAsync(Stan s, string okres, object? dane = null) =>
        s.Api.PostAsync($"{Rozliczenia}/{okres}/zatwierdz", dane ?? new { }, s.Owner);

    [Fact]
    public async Task Authz_i_walidacja()
    {
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-11-10");
        var id = Id(await ZapisDokumentuAsync(s, faktura));
        var bezFirmy = (await s.Api.RegisterAndLoginAsync()).AccessToken;
        (HttpMethod M, string Sciezka, object? Body, bool Odczyt)[] trasy =
        [
            (HttpMethod.Get, Zapisy, null, true), (HttpMethod.Get, $"{Zapisy}/metadane-listy", null, true), (HttpMethod.Get, $"{Zapisy}/metadane-formularza", null, true),
            (HttpMethod.Get, $"{Zapisy}/{id}", null, true), (HttpMethod.Post, $"{Zapisy}/{id}/ujecie", new { data = "2026-11-10" }, false),
            (HttpMethod.Post, $"{Zapisy}/uzupelnij", new { od = "2026-01-01", @do = "2026-12-31" }, false),
            (HttpMethod.Get, $"{Rozliczenia}?rok=2026", null, true), (HttpMethod.Get, $"{Rozliczenia}/metadane-listy", null, true),
            (HttpMethod.Get, $"{Rozliczenia}/metadane-formularza?okres=2026-11", null, true), (HttpMethod.Get, $"{Rozliczenia}/2026-11", null, true),
            (HttpMethod.Post, $"{Rozliczenia}/2026-11/przelicz", new { }, true), (HttpMethod.Post, $"{Rozliczenia}/2026-11/zatwierdz", new { }, false),
            (HttpMethod.Get, $"{Vat}/limit-zwolnienia?rok=2026", null, true),
            (HttpMethod.Get, $"{Vat}/wplaty", null, true), (HttpMethod.Get, $"{Vat}/wplaty/metadane-listy", null, true), (HttpMethod.Get, $"{Vat}/wplaty/metadane-formularza", null, true),
            (HttpMethod.Post, $"{Vat}/wplaty", new { data = "2026-12-01", okres = "2026-11", kwota = "1" }, false), (HttpMethod.Delete, $"{Vat}/wplaty/{Guid.Empty}", null, false),
        ];
        foreach (var (m, sciezka, body, odczyt) in trasy)
        {
            (await s.Api.StatusOfAsync(m, sciezka, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {sciezka}");
            (await s.Api.StatusOfAsync(m, sciezka, bezFirmy, body)).ShouldBe(HttpStatusCode.Forbidden, $"{m} {sciezka}");
            (await s.Api.StatusOfAsync(m, sciezka, s.Viewer, body)).ShouldBe(odczyt ? HttpStatusCode.OK : HttpStatusCode.Forbidden, $"{m} {sciezka}");
            if (sciezka.Contains(id.ToString(), StringComparison.Ordinal))
            {
                (await s.Api.StatusOfAsync(m, sciezka, s.Other, body)).ShouldBe(HttpStatusCode.NotFound, $"{m} {sciezka}");
            }
        }

        // Firma bez ustawień VAT nie widzi cudzych danych i dostaje czytelną przyczynę.
        (await s.Api.GetJsonAsync(Zapisy, s.Other)).GetProperty("items").GetArrayLength().ShouldBe(0);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{Rozliczenia}/2026-11", null, s.Other), HttpStatusCode.UnprocessableEntity, "vat.brak_okresu");

        foreach (var zly in new[] { $"{Zapisy}?rejestr=inny", $"{Zapisy}?status=x", $"{Zapisy}?miesiac=2026-13", $"{Zapisy}?sort=haslo", $"{Zapisy}?cursor=zly", $"{Rozliczenia}?rok=1", $"{Rozliczenia}/2026-Q4", $"{Vat}/limit-zwolnienia?rok=1" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, zly, s.Owner)).ShouldBe(HttpStatusCode.BadRequest, zly);
        }

        await PoleAsync(await s.Api.PostAsync($"{Zapisy}/{id}/ujecie", new { }, s.Owner), "data");
        await PoleAsync(await s.Api.PostAsync($"{Zapisy}/{id}/ujecie", new { data = "2026-12-21" }, s.Owner), "data"); // przyszłość
        await PoleAsync(await s.Api.PostAsync($"{Zapisy}/{id}/ujecie", new { data = "2026-12-01" }, s.Owner), "uzasadnienie");
        await PoleAsync(await s.Api.PostAsync($"{Zapisy}/{id}/ujecie", new { miesiac = "2026-12" }, s.Owner), "miesiac"); // sprzedaż: decyduje data
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Zapisy}/uzupelnij", s.Owner, new { od = "2026-12-31", @do = "2026-01-01" })).ShouldBe(HttpStatusCode.BadRequest);
        await KodAsync(await ZatwierdzAsync(s, "2026-12"), HttpStatusCode.UnprocessableEntity, "vat.okres_trwa");
    }

    [Fact]
    public async Task Rozliczenie_miesieczne_z_przeniesieniem_i_korekta_po_doplynieciu_dokumentow()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-10-05", "1000");
        await ZakupAsync(s, "Z/1", "2026-10-06", "2000");
        await ZakupAsync(s, "Z/2", "2026-10-07", "100", kategoria: "samochod_firmowy_mieszany"); // 50 % podatku
        await ZakupAsync(s, "Z/3", "2026-10-08", "50", kategoria: "reprezentacja");
        await FakturaAsync(s, "2026-11-05", "3000");

        var pazdziernik = await s.Api.GetJsonAsync($"{Rozliczenia}/2026-10", s.Owner);
        Tekst(pazdziernik, "status").ShouldBe("Robocze");
        Dec(pazdziernik, "vatNalezny").ShouldBe(230m);
        var naliczony = Dec(pazdziernik, "vatNaliczony");
        naliczony.ShouldBe(472m); // 460 + 11,50; reprezentacja domyślnie bez odliczenia
        var nadwyzka = naliczony - 230m;
        Dec(pazdziernik, "nadwyzka").ShouldBe(nadwyzka);

        // Podgląd decyzji niczego nie zapisuje; zatwierdzenie sprawdza liczbę zapisów widzianą przez użytkownika.
        Dec(await BodyAsync(await s.Api.PostAsync($"{Rozliczenia}/2026-10/przelicz", new { doZwrotu = "42", terminZwrotu = "40_dni" }, s.Owner), HttpStatusCode.OK), "doPrzeniesienia")
            .ShouldBe(nadwyzka - 42m);
        await PoleAsync(await s.Api.PostAsync($"{Rozliczenia}/2026-10/przelicz", new { doZwrotu = "42" }, s.Owner), "terminZwrotu");
        await PoleAsync(await s.Api.PostAsync($"{Rozliczenia}/2026-10/przelicz", new { doZwrotu = "99999", terminZwrotu = "40_dni" }, s.Owner), "doZwrotu");
        await KodAsync(await ZatwierdzAsync(s, "2026-10", new { liczbaZapisow = 1 }), HttpStatusCode.Conflict, "vat.ewidencja_zmieniona");
        var v1 = await BodyAsync(await ZatwierdzAsync(s, "2026-10", new { liczbaZapisow = pazdziernik.GetProperty("liczbaZapisow").GetInt32() }), HttpStatusCode.OK);
        (Tekst(v1, "status"), v1.GetProperty("wersja").GetInt32()).ShouldBe(("Zatwierdzone", 1));
        await KodAsync(await ZatwierdzAsync(s, "2026-10", new { uzasadnienie = "x" }), HttpStatusCode.UnprocessableEntity, "vat.rozliczenie_bez_zmian");

        // Listopad: nadwyżka z października pomniejsza podatek; użytkownik nie może jej zmienić.
        var listopad = await s.Api.GetJsonAsync($"{Rozliczenia}/2026-11", s.Owner);
        (Dec(listopad, "zPrzeniesienia"), Dec(listopad, "doWplaty"), Tekst(listopad, "termin")).ShouldBe((nadwyzka, 690m - nadwyzka, "2026-12-28")); // 25.12 to święto w piątek
        await PoleAsync(await ZatwierdzAsync(s, "2026-11", new { zPrzeniesienia = "1" }), "zPrzeniesienia");
        await BodyAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.OK);

        // Spóźniona faktura sprzedaży z października: oba okresy wymagają korekty, zmieniona nadwyżka przechodzi dalej.
        await FakturaAsync(s, "2026-10-20", "100");
        Tekst(await s.Api.GetJsonAsync($"{Rozliczenia}/2026-10", s.Owner), "status").ShouldBe("WymagaKorekty");
        await PoleAsync(await ZatwierdzAsync(s, "2026-10"), "uzasadnienie");
        var v2 = await BodyAsync(await ZatwierdzAsync(s, "2026-10", new { uzasadnienie = "Pominięta faktura" }), HttpStatusCode.OK);
        v2.GetProperty("wersja").GetInt32().ShouldBe(2);
        v2.GetProperty("wersje").EnumerateArray().Select(w => Dec(w, "vatNalezny")).ShouldBe([230m, 253m]);
        var poKorekcie = await s.Api.GetJsonAsync($"{Rozliczenia}/2026-11", s.Owner);
        (Tekst(poKorekcie, "status"), Dec(poKorekcie, "doWplaty")).ShouldBe(("WymagaKorekty", 690m - nadwyzka + 23m));

        var lista = await ListaAsync(s, $"{Rozliczenia}?rok=2026");
        lista.Select(r => Tekst(r, "okres")).Take(3).ShouldBe(["2026-12", "2026-11", "2026-10"]);
        lista.Count.ShouldBe(12);
    }

    [Fact]
    public async Task Wplaty_zamykaja_okres_w_rozliczeniu_i_kalendarzu()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-11-05", "1000");
        await BodyAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.OK);
        async Task<(decimal, decimal)> StanAsync()
        {
            var r = await s.Api.GetJsonAsync($"{Rozliczenia}/2026-11", s.Owner);
            return (Dec(r, "zaplacono"), Dec(r, "pozostaloDoZaplaty"));
        }

        async Task<(bool, decimal)> TerminAsync()
        {
            var t = (await s.Api.GetJsonAsync("/api/v1/kalendarz?dataOd=2026-12-01&dataDo=2026-12-31", s.Owner)).EnumerateArray().Single(t => Tekst(t, "zrodlo") == "vat" && t.TryGetProperty("kwota", out var k) && k.ValueKind == JsonValueKind.String);
            return (t.GetProperty("wykonany").GetBoolean(), Dec(t, "kwota"));
        }

        (await StanAsync()).ShouldBe((0m, 230m));
        (await TerminAsync()).ShouldBe((false, 230m));
        foreach (var (pole, dane) in new (string, object)[]
        {
            ("okres", new { data = "2026-12-01", okres = "2026", kwota = "1" }), ("okres", new { data = "2026-12-01", okres = "x", kwota = "1" }),
            ("kwota", new { data = "2026-12-01", okres = "2026-11", kwota = "0" }), ("data", new { data = "2027-12-01", okres = "2026-11", kwota = "1" }),
        })
        {
            await PoleAsync(await s.Api.PostAsync($"{Vat}/wplaty", dane, s.Owner), pole);
        }

        await BodyAsync(await s.Api.PostAsync($"{Vat}/wplaty", new { data = "2026-12-10", okres = "2026-11", kwota = "200" }, s.Owner), HttpStatusCode.OK);
        (await StanAsync()).ShouldBe((200m, 30m));
        (await TerminAsync()).ShouldBe((false, 30m));
        var druga = Id(await BodyAsync(await s.Api.PostAsync($"{Vat}/wplaty", new { data = "2026-12-11", okres = "2026-11", kwota = "30", opis = "reszta" }, s.Owner), HttpStatusCode.OK));
        (await TerminAsync()).ShouldBe((true, 0m));
        (await ListaAsync(s, $"{Vat}/wplaty?rok=2026")).Select(w => Tekst(w, "data")).ShouldBe(["2026-12-11", "2026-12-10"]);

        // Nadpłata i wpłata za kwartał przy rozliczeniu miesięcznym dają uwagi; druga nie liczy się do zapłaty.
        async Task<List<string?>> UwagiAsync(string okres) => [.. (await s.Api.GetJsonAsync($"{Rozliczenia}/{okres}", s.Owner)).GetProperty("ostrzezenia").EnumerateArray().Select(x => x.GetString())];
        (await UwagiAsync("2026-11")).ShouldBeEmpty();
        var nadplata = Id(await BodyAsync(await s.Api.PostAsync($"{Vat}/wplaty", new { data = "2026-12-12", okres = "2026-11", kwota = "0.01" }, s.Owner), HttpStatusCode.OK));
        (await UwagiAsync("2026-11")).ShouldBe(["vat.ostrzezenie.nadplata"]);
        var kwartal = Id(await BodyAsync(await s.Api.PostAsync($"{Vat}/wplaty", new { data = "2026-12-12", okres = "2026-Q4", kwota = "50" }, s.Owner), HttpStatusCode.OK));
        (await UwagiAsync("2026-11")).ShouldBe(["vat.ostrzezenie.nadplata", "vat.ostrzezenie.wplata_inny_okres"]);
        (await UwagiAsync("2026-09")).ShouldNotContain("vat.ostrzezenie.wplata_inny_okres");
        foreach (var id in new[] { nadplata, kwartal })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Vat}/wplaty/{id}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        }

        (await ListaAsync(s, $"{Vat}/wplaty?rok=2025")).ShouldBeEmpty();

        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Vat}/wplaty/{druga}", s.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Vat}/wplaty/{druga}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await StanAsync()).ShouldBe((200m, 30m));
    }

    [Fact]
    public async Task Zakup_mozna_odliczyc_w_oknie_a_po_zatwierdzeniu_trafia_do_nastepnego_okresu()
    {
        var s = await SetupAsync();
        // Prawo powstaje najwcześniej z otrzymaniem faktury.
        var pozny = await ZapisDokumentuAsync(s, await ZakupAsync(s, "W/1", "2026-08-10", wplyw: "2026-09-02"));
        (Tekst(pozny, "miesiac"), Tekst(pozny, "dataVat"), Tekst(pozny, "zasada")).ShouldBe(("2026-09", "2026-09-02", "zakup_ogolny"));
        await PoleAsync(await s.Api.PostAsync($"{Zapisy}/{Id(pozny)}/ujecie", new { miesiac = "2026-08" }, s.Owner), "miesiac");
        await PoleAsync(await s.Api.PostAsync($"{Zapisy}/{Id(pozny)}/ujecie", new { miesiac = "2027-01" }, s.Owner), "miesiac");
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Zapisy}/{Id(pozny)}/ujecie", new { miesiac = "2026-12" }, s.Owner), HttpStatusCode.OK), "miesiac").ShouldBe("2026-12");

        await BodyAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.OK);
        var doplynal = await ZakupAsync(s, "W/2", "2026-10-15");
        Tekst(await ZapisDokumentuAsync(s, doplynal), "miesiac").ShouldBe("2026-11");
        Tekst(await s.Api.GetJsonAsync($"{Rozliczenia}/2026-10", s.Owner), "status").ShouldBe("Zatwierdzone");

        // Anulowanie: nierozliczony zapis znika, rozliczony dostaje storno i okres wymaga korekty.
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{doplynal}/anuluj", new { powod = "Pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await ListaAsync(s, $"{Zapisy}?q=W/2")).ShouldBeEmpty();
        var rozliczony = await ZakupAsync(s, "W/3", "2026-11-15");
        await BodyAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.OK);
        await KodAsync(await s.Api.PostAsync($"{Zapisy}/{Id(await ZapisDokumentuAsync(s, rozliczony))}/ujecie", new { miesiac = "2026-12" }, s.Owner), HttpStatusCode.UnprocessableEntity, "vat.zapis_rozliczony");
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{rozliczony}/anuluj", new { powod = "Pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await ListaAsync(s, $"{Zapisy}?q=W/3")).Sum(z => Dec(z, "kwotaPodatku")).ShouldBe(0m);
        var r = await s.Api.GetJsonAsync($"{Rozliczenia}/2026-11", s.Owner);
        (Tekst(r, "status"), Dec(r, "vatNaliczony")).ShouldBe(("WymagaKorekty", 0m));
    }

    [Fact]
    public async Task Korekta_zmniejszajaca_czeka_na_potwierdzenie_a_zwiekszajaca_idzie_wg_przyczyny()
    {
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-10-10", "1000");
        var minus = await ZapisDokumentuAsync(s, await KorektaAsync(s, faktura, "2026-10-10", "800", "opust"));
        (Tekst(minus, "status"), Tekst(minus, "powodOczekiwania"), Dec(minus, "kwotaPodatku")).ShouldBe(("Oczekujacy", "potwierdzenie_korekty", -46m));
        var grudzien = await s.Api.GetJsonAsync($"{Rozliczenia}/2026-12", s.Owner);
        (grudzien.GetProperty("liczbaOczekujacych").GetInt32(), Dec(grudzien, "vatNalezny")).ShouldBe((1, 0m));
        grudzien.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldContain("vat.ostrzezenie.oczekujace");
        await PoleAsync(await s.Api.PostAsync($"{Zapisy}/{Id(minus)}/ujecie", new { miesiac = "2026-12" }, s.Owner), "data");
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Zapisy}/{Id(minus)}/ujecie", new { data = "2026-12-20" }, s.Owner), HttpStatusCode.OK), "miesiac").ShouldBe("2026-12");
        Dec(await s.Api.GetJsonAsync($"{Rozliczenia}/2026-12", s.Owner), "doPrzeniesienia").ShouldBe(46m);

        // Zwiększenie z błędu pierwotnego wraca do okresu faktury.
        var plus = await ZapisDokumentuAsync(s, await KorektaAsync(s, faktura, "2026-10-10", "900", "pomylka"));
        (Tekst(plus, "miesiac"), Dec(plus, "kwotaPodatku"), Tekst(plus, "zasada")).ShouldBe(("2026-10", 23m, "korekta_zwiekszajaca"));
    }

    [Fact]
    public async Task Metoda_kasowa_kwartalna_ujmuje_dopiero_po_zaplacie()
    {
        var s = await SetupAsync(okres: "Kwartalny", kasowa: true);
        var sprzedaz = await ZapisDokumentuAsync(s, await FakturaAsync(s, "2026-07-10", "1000"));
        var zakup = await ZapisDokumentuAsync(s, await ZakupAsync(s, "K/1", "2026-07-11", "100", wplyw: "2026-08-05"));
        new[] { sprzedaz, zakup }.ShouldAllBe(z => Tekst(z, "powodOczekiwania") == "zaplata");
        await BodyAsync(await s.Api.PostAsync($"{Zapisy}/{Id(sprzedaz)}/ujecie", new { data = "2026-09-30" }, s.Owner), HttpStatusCode.OK);
        // Zapłata przed otrzymaniem faktury nie przyspiesza odliczenia.
        Tekst(await BodyAsync(await s.Api.PostAsync($"{Zapisy}/{Id(zakup)}/ujecie", new { data = "2026-07-12" }, s.Owner), HttpStatusCode.OK), "miesiac").ShouldBe("2026-08");
        var kwartal = await BodyAsync(await ZatwierdzAsync(s, "2026-08"), HttpStatusCode.OK);
        (Tekst(kwartal, "okres"), Tekst(kwartal, "nazwa"), Tekst(kwartal, "termin"), Dec(kwartal, "doWplaty")).ShouldBe(("2026-07", "2026-Q3", "2026-10-26", 207m)); // 25.10 to niedziela
        (await ListaAsync(s, $"{Rozliczenia}?rok=2026")).Select(r => Tekst(r, "nazwa")).ShouldBe(["2026-Q4", "2026-Q3", "2026-Q2", "2026-Q1"]);
    }

    [Fact]
    public async Task Ustawien_nie_zmienia_sie_wstecz_a_luka_blokuje_zatwierdzenie()
    {
        var s = await SetupAsync();
        await BodyAsync(await ZatwierdzAsync(s, "2026-09", new { zPrzeniesienia = "150" }), HttpStatusCode.OK);
        await KodAsync(await UstawAsync(s, "okres-vat", "Kwartalny", "2026-09-15"), HttpStatusCode.UnprocessableEntity, "vat.ustawienie_okres_rozliczony");
        (await UstawAsync(s, "forma-opodatkowania", "Liniowy", "2026-09-15")).IsSuccessStatusCode.ShouldBeTrue();
        await KodAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.UnprocessableEntity, "vat.poprzedni_niezatwierdzony");
        Dec(await BodyAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.OK), "doPrzeniesienia").ShouldBe(150m);
        await BodyAsync(await ZatwierdzAsync(s, "2026-11"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Zwolniony_nie_prowadzi_rozliczen_ale_widzi_limit()
    {
        var s = await SetupAsync("ZwolnionyPodmiotowo");
        await FakturaAsync(s, "2026-10-10", "200000", "zw");
        (await ListaAsync(s, Zapisy)).ShouldBeEmpty();
        (await ListaAsync(s, $"{Rozliczenia}?rok=2026")).ShouldBeEmpty();
        await KodAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.UnprocessableEntity, "vat.nie_czynny");
        var limit = await s.Api.GetJsonAsync($"{Vat}/limit-zwolnienia?rok=2026", s.Owner);
        (Dec(limit, "limit"), Dec(limit, "sprzedaz"), Tekst(limit, "poziom"), limit.GetProperty("czynnyPodatnik").GetBoolean()).ShouldBe((240_000m, 200_000m, "ostrzezenie", false));
        await FakturaAsync(s, "2026-11-10", "40000.01", "zw");
        var po = await s.Api.GetJsonAsync($"{Vat}/limit-zwolnienia?rok=2026", s.Owner);
        (Tekst(po, "poziom"), Tekst(po, "dataPrzekroczenia"), Tekst(po, "numerPrzekroczenia")).ShouldBe(("przekroczony", "2026-11-10", "FV/2/2026"));

        // Status ustawiony później: uzupełnienie dopisuje tylko dokumenty z okresu czynnego i jest powtarzalne.
        (await UstawAsync(s, "status-vat", "CzynnyPodatnik", "2026-11-01")).IsSuccessStatusCode.ShouldBeTrue();
        async Task<(int, int)> UzupelnijAsync()
        {
            var u = await BodyAsync(await s.Api.PostAsync($"{Zapisy}/uzupelnij", new { od = "2026-01-01", @do = "2026-12-31" }, s.Owner), HttpStatusCode.OK);
            return (u.GetProperty("dodano").GetInt32(), u.GetProperty("pominieto").GetInt32());
        }

        (await UzupelnijAsync()).ShouldBe((1, 1));
        (await UzupelnijAsync()).ShouldBe((0, 1));
    }

    [Fact]
    public async Task Baza_chroni_rozliczone_dane()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-10-10");
        await BodyAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.OK);
        await FakturaAsync(s, "2026-12-10");
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var sql in new[]
        {
            "UPDATE vat_rozliczenia SET do_wplaty = 0", "DELETE FROM vat_rozliczenia", "DELETE FROM vat_zapisy WHERE rozliczenie_id IS NOT NULL",
            "UPDATE vat_zapisy SET rozliczenie_id = NULL WHERE rozliczenie_id IS NOT NULL", "UPDATE vat_zapisy SET kwota_podatku = 0 WHERE rozliczenie_id IS NULL",
        })
        {
            (await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken))).SqlState.ShouldBe("42501", sql);
        }
    }

    [Fact]
    public async Task Metadane_raport_i_kopia_zapasowa()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-10-10");
        var zakup = await ZakupAsync(s, "R/1", "2026-10-11");
        await BodyAsync(await ZatwierdzAsync(s, "2026-10"), HttpStatusCode.OK);
        foreach (var url in new[] { $"{Zapisy}/metadane-listy", $"{Zapisy}/metadane-formularza", $"{Rozliczenia}/metadane-listy", $"{Rozliczenia}/metadane-formularza?okres=2026-11" })
        {
            (await s.Api.GetJsonAsync(url, s.Owner)).ToString().ShouldNotContain("\"vat.pole.");
        }

        bool Edytowalne(JsonElement m, string pole) => m.GetProperty("pola").EnumerateArray().Single(p => Tekst(p, "name") == pole).GetProperty("editable").GetBoolean();
        Edytowalne(await s.Api.GetJsonAsync($"{Rozliczenia}/metadane-formularza?okres=2026-11", s.Owner), "zPrzeniesienia").ShouldBeFalse();
        Edytowalne(await s.Api.GetJsonAsync($"{Rozliczenia}/metadane-formularza?okres=2026-10", s.Owner), "zPrzeniesienia").ShouldBeTrue();
        Edytowalne(await s.Api.GetJsonAsync($"{Rozliczenia}/metadane-formularza?okres=2026-10", s.Viewer), "doZwrotu").ShouldBeFalse();
        (await s.Api.GetJsonAsync($"{Zapisy}/{Id(await ZapisDokumentuAsync(s, zakup))}", s.Owner)).GetProperty("_actions")[0].GetProperty("enabled").GetBoolean().ShouldBeFalse();

        var raport = await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/vat.ewidencja/wykonaj", new { parametry = new { rejestr = "Zakup", rok = "2026", miesiac = "10" } }, s.Owner), HttpStatusCode.OK);
        raport.ToString().ShouldContain("R/1");

        var backup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, s.Owner), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await s.Api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, s.Owner);
        var (_, docelowy) = await s.Api.CreateFirmAsync(s.Owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await s.Api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        Tekst(stan, "status").ShouldBe("Gotowy", stan.ToString());
        var r = await s.Api.GetJsonAsync($"{Rozliczenia}/2026-10", docelowy);
        (Tekst(r, "status"), Dec(r, "doWplaty")).ShouldBe(("Zatwierdzone", 207m));
    }
}
