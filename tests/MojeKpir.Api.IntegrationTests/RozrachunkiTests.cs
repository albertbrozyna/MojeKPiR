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

/// <summary>Rozrachunki i płatności (11a, ADR-033): dokumenty → rozrachunki → zapłaty, potrącenia, metoda kasowa VAT, wiekowanie, niezmienność, kopia.</summary>
public sealed partial class RozrachunkiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/rozrachunki";
    private const string Platnosci = "/api/v1/platnosci";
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

    private async Task<Guid> ZakupAsync(Stan s, string numer, string data, string netto = "100", string? wplyw = null, string kategoria = "uslugi_obce", bool odKasowego = false)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = numer, dataWystawienia = data, dataWplywu = wplyw, sprzedawcaKasowy = odKasowego,
            dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Usługa", kategoria, netto, stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{id}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private static async Task<List<JsonElement>> ListaAsync(Stan s, string url) => [.. (await s.Api.GetJsonAsync(url, s.Owner)).GetProperty("items").EnumerateArray()];

    private static async Task<JsonElement> DokumentuAsync(Stan s, Guid dokument) => (await ListaAsync(s, $"{Url}?dokumentId={dokument}")).Single();

    private static object Zaplata(string kwota, string data = "2026-12-20", string kierunek = "Wplyw", params object[] alokacje) => new { kierunek, data, kwota, forma = "przelew", alokacje };

    private static async Task<JsonElement> ZaplacAsync(Stan s, object dane) => await BodyAsync(await s.Api.PostAsync(Platnosci, dane, s.Owner), HttpStatusCode.Created);

    [Fact]
    public async Task Faktury_kasowe_PIT_biora_daty_zaplaty_z_rozrachunkow()
    {
        const string url = "/api/v1/kpir/faktury-kasowe/z-rozrachunkow";
        var s = await SetupAsync();
        var czesciowa = await FakturaAsync(s, "2026-11-10");
        var bezWplat = await FakturaAsync(s, "2026-11-12", "100");
        var r = Id(await DokumentuAsync(s, czesciowa));
        await ZaplacAsync(s, Zaplata("500", "2026-11-20", "Wplyw", new { rozrachunekId = r, kwota = "500" }));
        object Wybor(params Guid[] faktury) => new { rok = 2026, faktury };

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{url}?rok=2026", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Post, url, string.Empty, Wybor(czesciowa))).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Post, url, s.Viewer, Wybor(czesciowa))).ShouldBe(HttpStatusCode.Forbidden);
        await PoleAsync(await s.Api.PostAsync(url, Wybor(), s.Owner), "faktury");
        await KodAsync(await s.Api.PostAsync(url, Wybor(czesciowa), s.Owner), HttpStatusCode.UnprocessableEntity, "kpir.metoda_kasowa_niestosowana");

        object metoda = new { przychodPoprzedniegoRoku = "1000", kontynuacja = true };
        foreach (var token in new[] { s.Owner, s.Other })
        {
            await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, "/api/v1/kpir/metoda-kasowa/2026", metoda, token), HttpStatusCode.OK);
        }

        (await s.Api.GetJsonAsync($"{url}?rok=2026", s.Other)).GetArrayLength().ShouldBe(0);
        (await s.Api.StatusOfAsync(HttpMethod.Post, url, s.Other, Wybor(czesciowa))).ShouldBe(HttpStatusCode.NotFound);

        async Task<JsonElement> PropozycjaAsync(Guid faktura) =>
            (await s.Api.GetJsonAsync($"{url}?rok=2026", s.Viewer)).EnumerateArray().Single(p => p.GetProperty("fakturaId").GetGuid() == faktura);

        var p = await PropozycjaAsync(czesciowa);
        (Tekst(p, "stan"), Dec(p, "kwotaNaleznosci"), Dec(p, "uregulowano"), Tekst(p, "ostatniaZaplata")).ShouldBe(("Nowa", 1230m, 500m, "2026-11-20"));
        (await BodyAsync(await s.Api.PostAsync(url, Wybor(czesciowa, bezWplat), s.Owner), HttpStatusCode.OK)).GetProperty("dodano").GetInt32().ShouldBe(2);
        Tekst(await PropozycjaAsync(czesciowa), "stan").ShouldBe("Aktualna");

        // Druga wpłata uzupełnia wpis, a pierwsza zostaje.
        await ZaplacAsync(s, Zaplata("730", "2026-12-05", "Wplyw", new { rozrachunekId = r, kwota = "730" }));
        Tekst(await PropozycjaAsync(czesciowa), "stan").ShouldBe("DoUzupelnienia");
        (await BodyAsync(await s.Api.PostAsync(url, Wybor(czesciowa, bezWplat), s.Owner), HttpStatusCode.OK)).GetProperty("uzupelniono").GetInt32().ShouldBe(1);
        var wpisy = (await s.Api.GetJsonAsync("/api/v1/kpir/faktury-kasowe?rok=2026", s.Owner)).EnumerateArray().ToList();
        wpisy.Count.ShouldBe(2);
        Tekst(wpisy[0], "dataUregulowania").ShouldBe("2026-12-05");
        wpisy[0].GetProperty("uregulowania").GetArrayLength().ShouldBe(2);

        // Wpłata wpisana ręcznie w ewidencji nie ginie.
        await BodyAsync(
            await s.Api.SendAsync(HttpMethod.Put, $"/api/v1/kpir/faktury-kasowe/{Id(wpisy[1])}", new
            {
                dataWystawienia = "2026-11-12", numer = Tekst(wpisy[1], "numer"), kwotaNaleznosci = "123", uregulowania = new[] { new { data = "2026-12-01", kwota = "23" } },
            }, s.Owner), HttpStatusCode.OK);
        var reczna = await PropozycjaAsync(bezWplat);
        Tekst(reczna, "stan").ShouldBe("Pominieta");
        Tekst(reczna, "uwaga").ShouldNotBeNullOrEmpty();
        await KodAsync(await s.Api.PostAsync(url, Wybor(bezWplat), s.Owner), HttpStatusCode.UnprocessableEntity, "kpir.faktura_kasowa_pominieta");
    }

    [Fact]
    public async Task Authz_walidacja_i_obca_firma()
    {
        var s = await SetupAsync();
        var r = Id(await DokumentuAsync(s, await FakturaAsync(s, "2026-11-10")));
        var p = Id(await ZaplacAsync(s, Zaplata("10")));
        var alokacja = new { rozrachunekId = r, kwota = "5" };
        var reczny = new { rodzaj = "Naleznosc", numer = "BO/1", dataDokumentu = "2026-01-01", kwota = "50" };
        foreach (var (metoda, url, dane) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, Url, reczny), (HttpMethod.Post, $"{Url}/{r}/anuluj", null), (HttpMethod.Post, $"{Url}/uzupelnij", new { od = "2026-01-01", @do = "2026-12-31" }),
            (HttpMethod.Post, $"{Url}/kompensata", new { naleznoscId = r, zobowiazanieId = r, data = "2026-12-01" }), (HttpMethod.Post, Platnosci, Zaplata("1")),
            (HttpMethod.Post, $"{Platnosci}/{p}/alokacje", alokacja), (HttpMethod.Delete, $"{Platnosci}/{p}/alokacje/{r}", null), (HttpMethod.Post, $"{Platnosci}/{p}/anuluj", new { powod = "x" }),
        })
        {
            (await s.Api.StatusOfAsync(metoda, url, string.Empty, dane)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(metoda, url, s.Viewer, dane)).ShouldBe(HttpStatusCode.Forbidden, url);
        }

        foreach (var url in new[] { Url, $"{Url}/{r}", $"{Url}/salda", $"{Url}/metadane-listy", $"{Url}/metadane-formularza", Platnosci, $"{Platnosci}/{p}", $"{Platnosci}/metadane-listy", $"{Platnosci}/metadane-formularza", $"/api/v1/kontrahenci/{s.Kontrahent}/saldo" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Viewer)).ShouldBe(HttpStatusCode.OK, url);
        }

        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Url}/{r}", s.Other)).ShouldBe(HttpStatusCode.NotFound);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Platnosci}/{p}/alokacje", s.Other, alokacja)).ShouldBe(HttpStatusCode.NotFound);
        await KodAsync(await s.Api.PostAsync(Platnosci, Zaplata("5", alokacje: alokacja), s.Other), HttpStatusCode.NotFound, "rozrachunek.nie_istnieje");
        await PoleAsync(await s.Api.PostAsync(Platnosci, Zaplata("0"), s.Owner), "kwota");
        await PoleAsync(await s.Api.PostAsync(Platnosci, Zaplata("1", "2027-02-01"), s.Owner), "data");
        await PoleAsync(await s.Api.PostAsync(Platnosci, Zaplata("1", kierunek: "bok"), s.Owner), "kierunek");
        await PoleAsync(await s.Api.PostAsync(Platnosci, new { kierunek = "Wplyw", data = "2026-12-01", kwota = "1", forma = "kompensata" }, s.Owner), "forma");
        await PoleAsync(await s.Api.PostAsync(Url, new { rodzaj = "Naleznosc", dataDokumentu = "2026-01-01", kwota = "5" }, s.Owner), "numer");
        await KodAsync(await s.Api.PostAsync($"{Url}/{r}/anuluj", null, s.Owner), HttpStatusCode.UnprocessableEntity, "rozrachunek.z_dokumentu");
    }

    [Fact]
    public async Task Faktura_zaplata_korekta_i_zwrot()
    {
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-11-10");
        var r = await DokumentuAsync(s, faktura);
        (Tekst(r, "rodzaj"), Tekst(r, "numer"), Dec(r, "saldo"), Tekst(r, "status")).ShouldBe(("Naleznosc", "FV/1/2026", 1230m, "Otwarty"));

        var p = await ZaplacAsync(s, Zaplata("1300", alokacje: new { rozrachunekId = Id(r) }));
        (Dec(p, "nierozliczono"), Tekst(p, "kontrahentNazwa")).ShouldBe((70m, "Klient SA"));
        (await ListaAsync(s, $"{Url}?otwarte=true")).ShouldBeEmpty();
        (await ListaAsync(s, $"{Platnosci}?nierozliczone=true")).Count.ShouldBe(1);

        var korekta = await KorektaAsync(s, faktura, "2026-11-10", "900", "pomylka");
        r = await DokumentuAsync(s, korekta);
        (Dec(r, "kwota"), Dec(r, "saldo"), Tekst(r, "status"), r.GetProperty("zmiany").GetArrayLength()).ShouldBe((1107m, -123m, "Nadplata", 1));
        await ZaplacAsync(s, Zaplata("123", kierunek: "Wyplyw", alokacje: new { rozrachunekId = Id(r) }));
        var szczegoly = await s.Api.GetJsonAsync($"{Url}/{Id(r)}", s.Owner);
        szczegoly.GetProperty("_actions").EnumerateArray().Single(a => Tekst(a, "id") == "zaplata").GetProperty("enabled").GetBoolean().ShouldBeFalse();
        szczegoly.GetProperty("data").GetProperty("zaplaty").EnumerateArray().Select(z => (Tekst(z, "kierunek"), Dec(z, "kwota"))).ShouldBe([("Wplyw", 1230m), ("Wyplyw", 123m)], ignoreOrder: true);

        // Cofnięcie zwraca saldo, a anulowanej płatności nie da się użyć ponownie.
        Dec(await BodyAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Platnosci}/{Id(p)}/alokacje/{Id(r)}", null, s.Owner), HttpStatusCode.OK), "nierozliczono").ShouldBe(1300m);
        await BodyAsync(await s.Api.PostAsync($"{Platnosci}/{Id(p)}/anuluj", new { powod = "zwrot banku" }, s.Owner), HttpStatusCode.OK);
        await KodAsync(await s.Api.PostAsync($"{Platnosci}/{Id(p)}/alokacje", new { rozrachunekId = Id(r) }, s.Owner), HttpStatusCode.UnprocessableEntity, "platnosc.anulowana");
        Dec(await DokumentuAsync(s, faktura), "saldo").ShouldBe(1230m);
    }

    [Fact]
    public async Task Automatyczne_przypisanie_kompensata_salda_i_wiekowanie()
    {
        var s = await SetupAsync();
        foreach (var (numer, termin, kwota) in new[] { ("BO/1", "2026-12-01", "100"), ("BO/2", "2026-10-01", "200"), ("BO/3", "2027-01-15", "300") })
        {
            await BodyAsync(await s.Api.PostAsync(Url, new { rodzaj = "Naleznosc", numer, kontrahentId = s.Kontrahent, dataDokumentu = "2026-09-01", termin, kwota }, s.Owner), HttpStatusCode.Created);
        }

        var p = await ZaplacAsync(s, new { kierunek = "Wplyw", data = "2026-12-20", kwota = "250", kontrahentId = s.Kontrahent, automatycznie = true });
        p.GetProperty("alokacje").EnumerateArray().Select(a => (Tekst(a, "numer"), Dec(a, "kwota"))).ShouldBe([("BO/2", 200m), ("BO/1", 50m)], ignoreOrder: true);

        var otwarte = await ListaAsync(s, $"{Url}?otwarte=true&sort=termin");
        otwarte.Select(o => Tekst(o, "numer")).ShouldBe(["BO/1", "BO/3"]);
        (await ListaAsync(s, $"{Url}?przeterminowane=true")).Single().GetProperty("dniPoTerminie").GetInt32().ShouldBe(19);

        var zakup = await DokumentuAsync(s, await ZakupAsync(s, "Z/1", "2026-12-05", "100"));
        (Tekst(zakup, "rodzaj"), Dec(zakup, "saldo")).ShouldBe(("Zobowiazanie", 123m));
        var pary = await BodyAsync(
            await s.Api.PostAsync($"{Url}/kompensata", new { naleznoscId = Id(otwarte[1]), zobowiazanieId = Id(zakup), data = "2026-12-20" }, s.Owner), HttpStatusCode.OK);
        pary.GetArrayLength().ShouldBe(2);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Platnosci}/{Id(pary[0])}/alokacje/{Id(otwarte[1])}", null, s.Owner), HttpStatusCode.UnprocessableEntity, "platnosc.kompensata");
        var saldo = (await s.Api.GetJsonAsync($"/api/v1/kontrahenci/{s.Kontrahent}/saldo", s.Owner))[0];
        (Dec(saldo, "naleznosci"), Dec(saldo, "naleznosciPrzeterminowane"), Dec(saldo, "bilans")).ShouldBe((227m, 50m, 227m));

        var raport = await BodyAsync(await s.Api.PostAsync("/api/v1/raporty/rozrachunki.wiekowanie/wykonaj", new { parametry = new { rodzaj = "Naleznosc", progi = "10,20" } }, s.Owner), HttpStatusCode.OK);
        raport.GetProperty("wiersze")[0].EnumerateArray().Select(k => k.ToString()).ShouldBe(["Klient SA", "PLN", "177.00", "0", "50.00", "0", "227.00"]);

        // Dzień przed zapłatą i potrąceniem: BO/2 otwarty 79 dni po terminie, BO/1 — 18 dni, BO/3 przed terminem.
        var wczoraj = await BodyAsync(
            await s.Api.PostAsync("/api/v1/raporty/rozrachunki.wiekowanie/wykonaj", new { parametry = new { rodzaj = "Naleznosc", progi = "10,20", naDzien = "2026-12-19" } }, s.Owner), HttpStatusCode.OK);
        wczoraj.GetProperty("wiersze")[0].EnumerateArray().Select(k => k.ToString()).ShouldBe(["Klient SA", "PLN", "300.00", "0", "100.00", "200.00", "600.00"]);

        // Anulowanie jednej strony potrącenia znosi obie.
        await BodyAsync(await s.Api.PostAsync($"{Platnosci}/{Id(pary[1])}/anuluj", new { powod = "pomyłka" }, s.Owner), HttpStatusCode.OK);
        (Dec((await s.Api.GetJsonAsync($"{Url}/{Id(zakup)}", s.Owner)).GetProperty("data"), "saldo"), Dec((await s.Api.GetJsonAsync($"{Url}/{Id(otwarte[1])}", s.Owner)).GetProperty("data"), "saldo")).ShouldBe((123m, 300m));
    }

    [Fact]
    public async Task Metoda_kasowa_dostaje_okres_z_zaplaty()
    {
        var s = await SetupAsync(kasowa: true);
        var (f1, f2) = (await FakturaAsync(s, "2026-09-10"), await FakturaAsync(s, "2026-09-11"));
        var zakup = await ZakupAsync(s, "K/1", "2026-09-12", wplyw: "2026-11-05");
        async Task<(string?, string?)> OkresAsync(Guid dokument)
        {
            var z = (await ListaAsync(s, "/api/v1/vat/zapisy?limit=100")).Single(x => x.GetProperty("dokumentId").GetGuid() == dokument);
            return (Tekst(z, "status"), Tekst(z, "miesiac"));
        }

        var p = await ZaplacAsync(s, Zaplata("1230", "2026-10-15", alokacje: new { rozrachunekId = Id(await DokumentuAsync(s, f1)) }));
        await ZaplacAsync(s, Zaplata("1000", "2026-10-15", alokacje: new { rozrachunekId = Id(await DokumentuAsync(s, f2)) }));
        await ZaplacAsync(s, Zaplata("230", "2026-11-15", alokacje: new { rozrachunekId = Id(await DokumentuAsync(s, f2)) }));
        await ZaplacAsync(s, Zaplata("123", "2026-10-01", "Wyplyw", new { rozrachunekId = Id(await DokumentuAsync(s, zakup)) }));
        await factory.DrainOutboxAsync();
        (await OkresAsync(f1)).ShouldBe(("Ujety", "2026-10"));
        (await OkresAsync(f2)).ShouldBe(("Oczekujacy", null)); // zapłata w dwóch miesiącach — podatek powstaje częściami
        (await OkresAsync(zakup)).ShouldBe(("Ujety", "2026-11"));

        await BodyAsync(await s.Api.PostAsync($"{Platnosci}/{Id(p)}/anuluj", new { powod = "pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await OkresAsync(f1)).ShouldBe(("Oczekujacy", null));
    }

    [Fact]
    public async Task Dokument_dopisany_do_ewidencji_po_zaplacie_dostaje_okres_z_zaplaty()
    {
        // Firma ustawiła status czynnego podatnika dopiero po zapłacie, więc zdarzenie zapłaty nie znalazło zapisu.
        var s = await SetupAsync("ZwolnionyPodmiotowo", kasowa: true);
        var (zaplacona, naRaty, otwarta) = (await FakturaAsync(s, "2026-09-10", "100"), await FakturaAsync(s, "2026-09-11", "100"), await FakturaAsync(s, "2026-09-12", "100"));
        foreach (var (faktura, kwota, dzien) in new[] { (zaplacona, "123", "2026-10-15"), (naRaty, "23", "2026-10-15"), (naRaty, "100", "2026-11-15") })
        {
            await ZaplacAsync(s, Zaplata(kwota, dzien, "Wplyw", new { rozrachunekId = Id(await DokumentuAsync(s, faktura)) }));
        }

        await factory.DrainOutboxAsync();
        (await UstawAsync(s, "status-vat", "CzynnyPodatnik", "2026-09-01")).IsSuccessStatusCode.ShouldBeTrue();
        await BodyAsync(await s.Api.PostAsync("/api/v1/vat/zapisy/uzupelnij", new { od = "2026-09-01", @do = "2026-12-31" }, s.Owner), HttpStatusCode.OK);
        var zapisy = (await s.Api.GetJsonAsync("/api/v1/vat/zapisy?limit=100", s.Owner)).GetProperty("items").EnumerateArray().ToDictionary(z => z.GetProperty("dokumentId").GetGuid());
        (zapisy[zaplacona].GetProperty("status").GetString(), zapisy[zaplacona].GetProperty("miesiac").GetString()).ShouldBe(("Ujety", "2026-10"));
        zapisy[naRaty].GetProperty("status").GetString().ShouldBe("Oczekujacy");
        zapisy[otwarta].GetProperty("status").GetString().ShouldBe("Oczekujacy");
    }

    [Fact]
    public async Task Zakup_od_dostawcy_na_metodzie_kasowej_odlicza_sie_po_zaplacie()
    {
        var s = await SetupAsync();
        var (kasowy, zwykly) = (await ZakupAsync(s, "MK/1", "2026-09-12", odKasowego: true), await ZakupAsync(s, "Z/1", "2026-09-12", "200"));
        (await s.Api.GetJsonAsync($"/api/v1/zakupy/{kasowy}", s.Owner)).GetProperty("data").GetProperty("sprzedawcaKasowy").GetBoolean().ShouldBeTrue();
        async Task<(string?, string?, string?, string?)> ZapisAsync(Guid dokument)
        {
            var z = (await ListaAsync(s, "/api/v1/vat/zapisy?limit=100")).Single(x => x.GetProperty("dokumentId").GetGuid() == dokument);
            return (Tekst(z, "status"), Tekst(z, "miesiac"), Tekst(z, "powodOczekiwania"), Tekst(z.GetProperty("oznaczenia"), "typDokumentu"));
        }

        (await ZapisAsync(zwykly)).ShouldBe(("Ujety", "2026-09", null, null));
        (await ZapisAsync(kasowy)).ShouldBe(("Oczekujacy", null, "zaplata", "MK"));
        await ZaplacAsync(s, Zaplata("123", "2026-11-15", "Wyplyw", new { rozrachunekId = Id(await DokumentuAsync(s, kasowy)) }));
        await factory.DrainOutboxAsync();
        (await ZapisAsync(kasowy)).ShouldBe(("Ujety", "2026-11", null, "MK"));
    }

    [Fact]
    public async Task Zakup_zaplacony_od_razu_tworzy_platnosc_a_anulowanie_ja_wycofuje()
    {
        var s = await SetupAsync();
        object Dane(string numer, string? zaplacono, string? forma) => new
        {
            numerObcy = numer, dataWystawienia = "2026-11-05", zaplaconoDnia = zaplacono, formaZaplaty = forma,
            dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Papier", kategoria = "uslugi_obce", netto = "100", stawkaVat = "23" } },
        };
        var bledy = (await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", Dane("K/0", "2999-01-01", "muszelki"), s.Owner), HttpStatusCode.BadRequest)).GetProperty("errors");
        bledy.TryGetProperty("zaplaconoDnia", out _).ShouldBeTrue();
        bledy.TryGetProperty("formaZaplaty", out _).ShouldBeTrue();

        var zakup = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", Dane("K/1", "2026-11-06", "karta"), s.Owner), HttpStatusCode.Created));
        (await ListaAsync(s, Platnosci)).ShouldBeEmpty(); // szkic niczego nie opłaca
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{zakup}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();

        Dec(await DokumentuAsync(s, zakup), "saldo").ShouldBe(0m);
        var platnosc = (await ListaAsync(s, Platnosci)).Single();
        (Tekst(platnosc, "kierunek"), Tekst(platnosc, "data"), Tekst(platnosc, "forma"), Dec(platnosc, "kwota")).ShouldBe(("Wyplyw", "2026-11-06", "karta", 123m));

        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{zakup}/anuluj", new { powod = "Dubel" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        Tekst(await DokumentuAsync(s, zakup), "status").ShouldBe("Anulowany");
        (await s.Api.GetJsonAsync($"{Platnosci}/{Id(platnosc)}", s.Owner)).GetProperty("data").GetProperty("anulowana").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Anulowany_zakup_uzupelnienie_i_rownolegle_przypisania()
    {
        var s = await SetupAsync();
        var zakup = await ZakupAsync(s, "Z/9", "2026-12-05");
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{zakup}/anuluj", new { powod = "Dubel" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        Tekst(await DokumentuAsync(s, zakup), "status").ShouldBe("Anulowany");

        var (f1, f2) = (await FakturaAsync(s, "2026-11-10"), await FakturaAsync(s, "2026-11-11"));
        await KorektaAsync(s, f1, "2026-11-10", "900", "pomylka");
        await WBazieAsync(s, db => db.Database.ExecuteSqlRawAsync("DELETE FROM rozrachunki", TestContext.Current.CancellationToken));
        async Task<int> UzupelnijAsync() =>
            (await BodyAsync(await s.Api.PostAsync($"{Url}/uzupelnij", new { od = "2026-01-01", @do = "2026-12-31" }, s.Owner), HttpStatusCode.OK)).GetProperty("dodano").GetInt32();
        (await UzupelnijAsync()).ShouldBe(3);
        (await UzupelnijAsync()).ShouldBe(0);
        var r1 = await DokumentuAsync(s, f1);
        Dec(r1, "kwota").ShouldBe(1107m);

        var p = Id(await ZaplacAsync(s, Zaplata("100")));
        var odpowiedzi = await Task.WhenAll(new[] { Id(r1), Id(await DokumentuAsync(s, f2)) }
            .Select(r => s.Api.StatusOfAsync(HttpMethod.Post, $"{Platnosci}/{p}/alokacje", s.Owner, new { rozrachunekId = r, kwota = "100" })));
        odpowiedzi.Count(o => o == HttpStatusCode.OK).ShouldBe(1);
        Dec((await s.Api.GetJsonAsync($"{Platnosci}/{p}", s.Owner)).GetProperty("data"), "nierozliczono").ShouldBe(0m);

        foreach (var sql in new[] { "UPDATE platnosci SET kwota = kwota + 1", "DELETE FROM platnosci" })
        {
            await Should.ThrowAsync<Npgsql.PostgresException>(() => WBazieAsync(s, db => db.Database.ExecuteSqlRawAsync(sql, TestContext.Current.CancellationToken)));
        }
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_rozrachunki_i_przypisania()
    {
        var s = await SetupAsync();
        var faktura = await FakturaAsync(s, "2026-11-10");
        await KorektaAsync(s, faktura, "2026-11-10", "900", "pomylka");
        await ZaplacAsync(s, Zaplata("100", alokacje: new { rozrachunekId = Id(await DokumentuAsync(s, faktura)) }));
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
        var r = (await ListaAsync(s with { Owner = docelowy }, Url)).Single();
        (Dec(r, "saldo"), r.GetProperty("zmiany").GetArrayLength()).ShouldBe((1007m, 1));
        (await s.Api.GetJsonAsync($"{Url}/{Id(r)}", docelowy)).GetProperty("data").GetProperty("zaplaty").GetArrayLength().ShouldBe(1);
        var u = await BodyAsync(await s.Api.PostAsync($"{Url}/uzupelnij", new { od = "2026-01-01", @do = "2026-12-31" }, docelowy), HttpStatusCode.OK);
        u.GetProperty("dodano").GetInt32().ShouldBe(0);
    }

    private async Task WBazieAsync(Stan s, Func<AppDbContext, Task> akcja)
    {
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
        await akcja(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
