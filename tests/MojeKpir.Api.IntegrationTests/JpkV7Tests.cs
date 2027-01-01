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

/// <summary>JPK_V7M/JPK_V7K (08b, ADR-079): plik z zatwierdzonego rozliczenia zgodny z XSD (walidacja w potoku), sumy = rozliczenie, korekty, oznaczenia, authz.</summary>
public sealed class JpkV7Tests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string V7 = "/api/v1/jpk/v7";
    private const string Pliki = "/api/v1/kpir/jpk";
    private const string Zapisy = "/api/v1/vat/zapisy";
    private static readonly DateTimeOffset Start = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly string[] TypyFv = ["FV"];
    private static readonly string[] PolaDeklaracji =
        ["P_13", "P_17", "P_18", "P_19", "P_20", "P_37", "P_38", "P_40", "P_41", "P_42", "P_43", "P_48", "P_51", "P_53", "P_54", "P_560", "P_62", "P_ORDZU"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Kontrahent);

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

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) =>
        (await BodyAsync(r, expected)).GetProperty("code").GetString().ShouldBe(kod);

    private static async Task PoleAsync(HttpResponseMessage r, string pole)
    {
        var body = await BodyAsync(r, HttpStatusCode.BadRequest);
        body.GetProperty("errors").TryGetProperty(pole, out _).ShouldBeTrue(body.GetRawText());
    }

    private async Task<Stan> SetupAsync(string okres = "Miesieczny", string? email = "podatnik@example.com")
    {
        // Zegar jest wspólny dla klasy i nie cofa się, a test korekty przesuwa go o minutę.
        if (factory.TimeProvider.GetUtcNow() < Start)
        {
            factory.TimeProvider.SetUtcNow(Start);
        }

        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Testowy", dataRozpoczeciaEwidencji = "2026-01-01", email,
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma/podatnik", new
        {
            imiePierwsze = "Jan", nazwisko = "Testowy", dataUrodzenia = "1980-01-01", kodUrzedu = "1471", kodUrzeduOd = "2026-01-01",
        }, owner), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient & Syn <SA>", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = "FV", nazwa = "Faktury", typyDokumentow = TypyFv, wzorzec = "FV/{NR}/{RRRR}", reset = "roczny" }, owner), HttpStatusCode.Created);
        foreach (var (rodzaj, wartosc) in new[] { ("status-vat", "CzynnyPodatnik"), ("okres-vat", okres) })
        {
            (await api.PostAsync($"/api/v1/firma/ustawienia-podatkowe/{rodzaj}", new { odDnia = "2026-01-01", wartosc }, owner)).IsSuccessStatusCode.ShouldBeTrue();
        }

        return new Stan(api, tenantId, owner, viewer.AccessToken, other, kontrahent);
    }

    private async Task<Guid> FakturaAsync(Stan s, string data, string netto, string stawka = "23", string? sprzedaz = null)
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", new
        {
            dataWystawienia = data, dataSprzedazy = sprzedaz ?? data, kontrahentId = s.Kontrahent,
            pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = netto, stawkaVat = stawka } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return await ZapisAsync(s, id);
    }

    private async Task<Guid> ZakupAsync(Stan s, string numer, string data, string netto, string kategoria = "uslugi_obce")
    {
        var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/zakupy", new
        {
            numerObcy = numer, dataWystawienia = data,
            dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
            pozycje = new[] { new { opis = "Nabycie", kategoria, netto, stawkaVat = "23" } },
        }, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{id}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        return id;
    }

    private static async Task<Guid> ZapisAsync(Stan s, Guid dokument) =>
        Id((await s.Api.GetJsonAsync($"{Zapisy}?limit=100", s.Owner)).GetProperty("items").EnumerateArray().Single(z => z.GetProperty("dokumentId").GetGuid() == dokument));

    private static async Task<JsonElement> ZatwierdzAsync(Stan s, string okres, object? dane = null) =>
        await BodyAsync(await s.Api.PostAsync($"/api/v1/vat/rozliczenia/{okres}/zatwierdz", dane ?? new { }, s.Owner), HttpStatusCode.OK);

    private static Task<HttpResponseMessage> GenerujAsync(Stan s, string miesiac, int cel = 1, string? czesc = null) =>
        s.Api.PostAsync(V7, new { miesiac, celZlozenia = cel, czesc }, s.Owner);

    private static async Task<(Guid Id, XElement Jpk)> PlikAsync(Stan s, string miesiac, int cel = 1, string? czesc = null)
    {
        var id = Id((await BodyAsync(await GenerujAsync(s, miesiac, cel, czesc), HttpStatusCode.Created)).GetProperty("plik"));
        using var r = await s.Api.SendAsync(HttpMethod.Get, $"{Pliki}/{id}/plik", null, s.Owner);
        return (id, XDocument.Parse(await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Root!);
    }

    private static async Task WyslijAsync(Stan s, Guid plik)
    {
        await BodyAsync(await s.Api.PostAsync($"{Pliki}/{plik}/zatwierdz", null, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"{Pliki}/{plik}/oznacz-wyslany", new { numerReferencyjny = "REF-1", dataWyslania = "2026-12-20" }, s.Owner), HttpStatusCode.OK);
    }

    private static List<XElement> Elementy(XElement e, string nazwa) => [.. e.Descendants(e.Name.Namespace + nazwa)];

    private static string? Pole(XElement e, string nazwa) => Elementy(e, nazwa).SingleOrDefault()?.Value;

    private static decimal Kwota(XElement e, string nazwa) => Elementy(e, nazwa).Sum(x => decimal.Parse(x.Value, CultureInfo.InvariantCulture));

    [Fact]
    public async Task Miesieczny_ma_deklaracje_i_ewidencje_zgodne_z_rozliczeniem()
    {
        var s = await SetupAsync();
        var usluga = await FakturaAsync(s, "2026-10-05", "1000.40", sprzedaz: "2026-10-03");
        await FakturaAsync(s, "2026-10-06", "200", "8");
        await FakturaAsync(s, "2026-10-07", "50", "0");
        await ZakupAsync(s, "Z/1", "2026-10-06", "300");
        await ZakupAsync(s, "ST/1", "2026-10-08", "2000.40", "srodek_trwaly");
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Zapisy}/{usluga}/oznaczenia", new { dowod = "OFF", kody = new Dictionary<string, bool> { ["GTU_12"] = true, ["TP"] = true, ["GTU_01"] = false } }, s.Owner), HttpStatusCode.OK);

        await KodAsync(await GenerujAsync(s, "2026-10"), HttpStatusCode.UnprocessableEntity, "vat.jpk_rozliczenie_niezatwierdzone");
        var r = await ZatwierdzAsync(s, "2026-10", new { doZwrotu = "200", terminZwrotu = "40_dni" });
        r.GetProperty("zakupy").GetProperty("vatSrodkiTrwale").GetString().ShouldBe("460");
        var (id, jpk) = await PlikAsync(s, "2026-10");

        jpk.Name.NamespaceName.ShouldBe("http://crd.gov.pl/wzor/2025/12/19/14090/");
        (Pole(jpk, "Miesiac"), Pole(jpk, "CelZlozenia"), Pole(jpk, "Kwartal"), Pole(jpk, "Email")).ShouldBe(("10", "1", null, "podatnik@example.com"));
        PolaDeklaracji.Select(p => Pole(jpk, p))
            .ShouldBe(["50", "200", "16", "1000", "230", "1250", "246", "2000", "460", "300", "69", "529", "0", "283", "200", "1", "83", null]);

        var pierwszy = Elementy(jpk, "SprzedazWiersz")[0];
        pierwszy.Elements().Select(e => e.Name.LocalName).ShouldBe(
            ["LpSprzedazy", "KodKrajuNadaniaTIN", "NrKontrahenta", "NazwaKontrahenta", "DowodSprzedazy", "DataWystawienia", "DataSprzedazy", "OFF", "GTU_12", "TP", "K_19", "K_20"]);
        (Pole(pierwszy, "NazwaKontrahenta"), Pole(pierwszy, "K_19"), Pole(pierwszy, "K_20")).ShouldBe(("Klient & Syn <SA>", "1000.40", "230.09"));
        Elementy(jpk, "BFK").Count.ShouldBe(4);
        (Pole(jpk, "LiczbaWierszySprzedazy"), Pole(jpk, "PodatekNalezny"), Pole(jpk, "LiczbaWierszyZakupow"), Pole(jpk, "PodatekNaliczony")).ShouldBe(("3", "246.09", "2", "529.09"));
        (Kwota(jpk, "K_18") + Kwota(jpk, "K_20")).ShouldBe(246.09m);
        (Kwota(jpk, "K_41"), Kwota(jpk, "K_43")).ShouldBe((460.09m, 69m));

        (await s.Api.GetJsonAsync($"{Pliki}/{id}/walidacja", s.Owner)).GetProperty("poprawny").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Korekta_wymaga_wyslanego_pliku_i_moze_objac_sama_ewidencje()
    {
        var s = await SetupAsync();
        var zapis = await FakturaAsync(s, "2026-10-05", "1000");
        var anulowany = await ZakupAsync(s, "Z/1", "2026-10-06", "100");
        await ZatwierdzAsync(s, "2026-10");
        await KodAsync(await GenerujAsync(s, "2026-10", 2), HttpStatusCode.UnprocessableEntity, "vat.jpk_brak_zlozenia");
        await PoleAsync(await GenerujAsync(s, "2026-10", 1, "ewidencja"), "czesc");
        var (id, _) = await PlikAsync(s, "2026-10");

        // Rozliczenie zmienione po wygenerowaniu: starego pliku nie da się zatwierdzić.
        await BodyAsync(await s.Api.PostAsync($"/api/v1/zakupy/{anulowany}/anuluj", new { powod = "Pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        await KodAsync(await s.Api.PostAsync($"{Pliki}/{id}/zatwierdz", null, s.Owner), HttpStatusCode.UnprocessableEntity, "vat.jpk_rozliczenie_niezatwierdzone");
        factory.TimeProvider.Advance(TimeSpan.FromMinutes(1));
        await ZatwierdzAsync(s, "2026-10", new { uzasadnienie = "Anulowany zakup" });
        await KodAsync(await s.Api.PostAsync($"{Pliki}/{id}/zatwierdz", null, s.Owner), HttpStatusCode.UnprocessableEntity, "vat.jpk_nieaktualny");

        var (nowy, jpk) = await PlikAsync(s, "2026-10");
        (Pole(jpk, "LiczbaWierszyZakupow"), Pole(jpk, "P_51"), Pole(jpk, "P_ORDZU")).ShouldBe(("0", "230", null)); // zapis i storno znoszą się
        await WyslijAsync(s, nowy);
        await KodAsync(await GenerujAsync(s, "2026-10"), HttpStatusCode.UnprocessableEntity, "vat.jpk_juz_zlozony");

        // Zmiana oznaczeń nie rusza rozliczenia, więc wystarczy korekta ewidencji.
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Zapisy}/{zapis}/oznaczenia", new { kody = new Dictionary<string, bool> { ["GTU_12"] = true } }, s.Owner), HttpStatusCode.OK);
        (await s.Api.GetJsonAsync("/api/v1/vat/rozliczenia/2026-10", s.Owner)).GetProperty("status").GetString().ShouldBe("Zatwierdzone");
        var (_, ewidencja) = await PlikAsync(s, "2026-10", 2, "ewidencja");
        (Pole(ewidencja, "CelZlozenia"), Elementy(ewidencja, "Deklaracja").Count, Pole(ewidencja, "GTU_12")).ShouldBe(("2", 0, "1"));
        var (_, deklaracja) = await PlikAsync(s, "2026-10", 2, "deklaracja");
        (Elementy(deklaracja, "Ewidencja").Count, Pole(deklaracja, "P_ORDZU")).ShouldBe((0, "Anulowany zakup"));
    }

    [Fact]
    public async Task Kwartalny_ma_deklaracje_tylko_w_ostatnim_miesiacu()
    {
        var s = await SetupAsync("Kwartalny");
        await FakturaAsync(s, "2026-07-10", "1000");
        await FakturaAsync(s, "2026-09-10", "500");
        var (_, lipiec) = await PlikAsync(s, "2026-07"); // bez zatwierdzonego kwartału
        lipiec.Name.NamespaceName.ShouldBe("http://crd.gov.pl/wzor/2025/12/19/14089/");
        (Elementy(lipiec, "Deklaracja").Count, Pole(lipiec, "K_19"), Pole(lipiec, "Miesiac")).ShouldBe((0, "1000.00", "7"));
        var (_, sierpien) = await PlikAsync(s, "2026-08");
        (Pole(sierpien, "LiczbaWierszySprzedazy"), Pole(sierpien, "PodatekNalezny")).ShouldBe(("0", "0.00"));
        await KodAsync(await GenerujAsync(s, "2026-09"), HttpStatusCode.UnprocessableEntity, "vat.jpk_rozliczenie_niezatwierdzone");
        await ZatwierdzAsync(s, "2026-07");
        var (_, wrzesien) = await PlikAsync(s, "2026-09");
        (Pole(wrzesien, "Kwartal"), Pole(wrzesien, "P_38"), Pole(wrzesien, "PodatekNalezny")).ShouldBe(("3", "345", "115.00"));
    }

    [Fact]
    public async Task Brak_danych_i_zle_zlecenie_daja_czytelna_przyczyne()
    {
        var s = await SetupAsync(email: null);
        await FakturaAsync(s, "2026-10-05", "1000");
        await ZatwierdzAsync(s, "2026-10");
        await KodAsync(await GenerujAsync(s, "2026-10"), HttpStatusCode.UnprocessableEntity, "vat.jpk_brak_email");
        await KodAsync(await GenerujAsync(s, "2026-01"), HttpStatusCode.UnprocessableEntity, "vat.jpk_brak_struktury");
        await KodAsync(await GenerujAsync(s, "2026-12"), HttpStatusCode.UnprocessableEntity, "vat.okres_trwa");
        foreach (var body in new object[] { new { miesiac = "2026-13", celZlozenia = 1 }, new { miesiac = "2026-10", celZlozenia = 0 }, new { miesiac = "2026-10", celZlozenia = 1, czesc = "x" } })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Post, V7, s.Owner, body)).ShouldBe(HttpStatusCode.BadRequest);
        }

        await KodAsync(await s.Api.PostAsync(V7, new { miesiac = "2026-10", celZlozenia = 1 }, s.Other), HttpStatusCode.UnprocessableEntity, "vat.brak_okresu");
    }

    [Fact]
    public async Task Kod_gtu_z_katalogu_trafia_do_zapisu_i_pliku_a_zmiana_w_katalogu_go_nie_rusza()
    {
        const string katalog = "/api/v1/katalog";
        var s = await SetupAsync();
        object Pozycja(string kod, string? kodGtu) => new { kod, nazwa = kod, rodzaj = "usluga", jednostka = "szt", cenaNetto = "100.00", waluta = "PLN", stawkaVat = "23", kodGtu };
        await PoleAsync(await s.Api.PostAsync(katalog, Pozycja("ZLY", "GTU_99"), s.Owner), "kodGtu");
        var doradztwo = await BodyAsync(await s.Api.PostAsync(katalog, Pozycja("DORADZTWO", " gtu_12 "), s.Owner), HttpStatusCode.Created);
        doradztwo.GetProperty("kodGtu").GetString().ShouldBe("GTU_12");
        var zwykla = Id(await BodyAsync(await s.Api.PostAsync(katalog, Pozycja("ZWYKLA", null), s.Owner), HttpStatusCode.Created));
        await PoleAsync(await s.Api.SendAsync(HttpMethod.Put, $"{katalog}/{zwykla}", Pozycja("ZWYKLA", "GTU_0"), s.Owner), "kodGtu");
        (await s.Api.GetJsonAsync($"{katalog}/metadane-formularza", s.Owner)).GetProperty("pola").EnumerateArray().Single(p => p.GetProperty("name").GetString() == "kodGtu")
            .GetProperty("options").EnumerateArray().Select(o => o.GetProperty("label").GetString()).ShouldContain(e => e!.StartsWith("GTU_12 — "));

        async Task<Guid> Wystaw(params Guid?[] pozycje)
        {
            var id = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", new
            {
                dataWystawienia = "2026-10-05", dataSprzedazy = "2026-10-05", kontrahentId = s.Kontrahent,
                pozycje = pozycje.Select(p => new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = "100.00", stawkaVat = "23", pozycjaKataloguId = p }).ToArray(),
            }, s.Owner), HttpStatusCode.Created));
            await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
            await factory.DrainOutboxAsync();
            return await ZapisAsync(s, id);
        }

        async Task<List<string>> Kody(Guid zapis) =>
            [.. (await s.Api.GetJsonAsync($"{Zapisy}/{zapis}", s.Owner)).GetProperty("data").GetProperty("oznaczenia").GetProperty("kody").EnumerateObject().Select(k => k.Name)];

        var zKodem = await Wystaw(Id(doradztwo), zwykla, null);
        var bezKodu = await Wystaw(zwykla);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{katalog}/{Id(doradztwo)}", Pozycja("DORADZTWO", "GTU_13"), s.Owner), HttpStatusCode.OK);
        (await Kody(zKodem)).ShouldBe(["GTU_12"]);
        (await Kody(bezKodu)).ShouldBeEmpty();

        await ZatwierdzAsync(s, "2026-10");
        var (_, jpk) = await PlikAsync(s, "2026-10");
        Elementy(jpk, "GTU_12").Count.ShouldBe(1);
        Elementy(jpk, "GTU_13").ShouldBeEmpty();
    }

    private static readonly string[] TypyFvk = ["FVK"];

    [Fact]
    public async Task Korekta_dziedziczy_kody_poprawione_na_zapisie_i_dodaje_kod_nowej_pozycji()
    {
        var s = await SetupAsync();
        await BodyAsync(
            await s.Api.PostAsync("/api/v1/serie-numeracji", new { kod = "KOR", nazwa = "Korekty", typyDokumentow = TypyFvk, wzorzec = "KOR/{NR}/{RRRR}", reset = "roczny" }, s.Owner), HttpStatusCode.Created);
        async Task<Guid> Pozycja(string kod, string kodGtu) => Id(await BodyAsync(
            await s.Api.PostAsync("/api/v1/katalog", new { kod, nazwa = kod, rodzaj = "usluga", jednostka = "szt", cenaNetto = "100.00", waluta = "PLN", stawkaVat = "23", kodGtu }, s.Owner), HttpStatusCode.Created));
        var (stara, nowa) = (await Pozycja("STARA", "GTU_13"), await Pozycja("NOWA", "GTU_05"));
        object Dane(string cena, string? przyczyna, params Guid[] pozycje) => new
        {
            dataWystawienia = "2026-10-05", dataSprzedazy = "2026-10-05", kontrahentId = s.Kontrahent, przyczynaKorektyKod = przyczyna,
            pozycje = pozycje.Select(p => new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = cena, stawkaVat = "23", pozycjaKataloguId = p }).ToArray(),
        };
        async Task WystawAsync(Guid id)
        {
            await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{id}/wystaw", null, s.Owner), HttpStatusCode.OK);
            await factory.DrainOutboxAsync();
        }

        var faktura = Id(await BodyAsync(await s.Api.PostAsync("/api/v1/faktury", Dane("100", null, stara), s.Owner), HttpStatusCode.Created));
        await WystawAsync(faktura);
        await BodyAsync(
            await s.Api.SendAsync(
                HttpMethod.Put, $"{Zapisy}/{await ZapisAsync(s, faktura)}/oznaczenia", new { kody = new Dictionary<string, bool> { ["GTU_12"] = true, ["GTU_13"] = false, ["TP"] = true } }, s.Owner),
            HttpStatusCode.OK);

        var korekta = Id(await BodyAsync(await s.Api.PostAsync($"/api/v1/faktury/{faktura}/korekty", null, s.Owner), HttpStatusCode.Created));
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"/api/v1/faktury/{korekta}", Dane("90", "opust", stara, nowa), s.Owner), HttpStatusCode.OK);
        await WystawAsync(korekta);
        (await s.Api.GetJsonAsync($"{Zapisy}/{await ZapisAsync(s, korekta)}", s.Owner)).GetProperty("data").GetProperty("oznaczenia").GetProperty("kody").EnumerateObject()
            .Select(k => k.Name).ShouldBe(["GTU_05", "GTU_12"], ignoreOrder: true);
    }

    [Fact]
    public async Task Jeden_kod_na_wielu_zapisach_wszystko_albo_nic()
    {
        const string oznaczenia = "/api/v1/vat/oznaczenia";
        var s = await SetupAsync();
        var (a, b, wew) = (await FakturaAsync(s, "2026-10-05", "1000"), await FakturaAsync(s, "2026-10-06", "200"), await FakturaAsync(s, "2026-10-07", "300"));
        await ZakupAsync(s, "Z/1", "2026-10-08", "100");
        foreach (var (id, dane) in new (Guid, object)[] { (a, new { kody = new Dictionary<string, bool> { ["TP"] = true } }), (wew, new { typDokumentu = "WEW" }) })
        {
            await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Zapisy}/{id}/oznaczenia", dane, s.Owner), HttpStatusCode.OK);
        }

        async Task<Dictionary<Guid, string>> Stan() => (await s.Api.GetJsonAsync($"{oznaczenia}/2026-10", s.Owner)).GetProperty("zapisy").EnumerateArray()
            .ToDictionary(Id, z => string.Join(',', z.GetProperty("kody").EnumerateArray().Select(k => k.GetString())));
        Task<HttpResponseMessage> Oznacz(object dane, string? token = null) => s.Api.PostAsync(oznaczenia, dane, token ?? s.Owner);

        (await s.Api.GetJsonAsync($"{oznaczenia}/2026-10", s.Viewer)).GetProperty("kody").EnumerateArray().Single(k => k.GetProperty("kod").GetString() == "GTU_12")
            .GetProperty("etykieta").GetString()!.ShouldStartWith("GTU_12 — ");
        var odrzucone = await BodyAsync(await Oznacz(new { zapisy = new[] { a, b, wew }, kod = "GTU_12", zaznacz = true }), HttpStatusCode.BadRequest);
        odrzucone.GetProperty("errors").GetProperty("zapisy").EnumerateArray().ShouldHaveSingleItem().GetString()!.ShouldStartWith("FV/3/2026: ");
        (await Stan()).ShouldBe(new Dictionary<Guid, string> { [a] = "TP", [b] = string.Empty, [wew] = string.Empty }, ignoreOrder: true);

        (await BodyAsync(await Oznacz(new { zapisy = new[] { a, b }, kod = "GTU_12", zaznacz = true }), HttpStatusCode.OK)).GetProperty("zmieniono").GetInt32().ShouldBe(2);
        (await BodyAsync(await Oznacz(new { zapisy = new[] { a, b }, kod = "GTU_12", zaznacz = true }), HttpStatusCode.OK)).GetProperty("zmieniono").GetInt32().ShouldBe(0);
        (await BodyAsync(await Oznacz(new { zapisy = new[] { b }, kod = "GTU_12", zaznacz = false }), HttpStatusCode.OK)).GetProperty("zmieniono").GetInt32().ShouldBe(1);
        (await Stan())[a].ShouldBe("GTU_12,TP");
        (await Stan())[b].ShouldBeEmpty();

        await PoleAsync(await Oznacz(new { zapisy = new[] { a }, kod = "GTU_99", zaznacz = true }), "zapisy");
        await PoleAsync(await Oznacz(new { zapisy = Array.Empty<Guid>(), kod = "GTU_12", zaznacz = true }), "zapisy");
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{oznaczenia}/2026-1", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Get, $"{oznaczenia}/2025-10", null, s.Owner), HttpStatusCode.UnprocessableEntity, "vat.jpk_brak_struktury");
        var poprawne = new { zapisy = new[] { a }, kod = "GTU_12", zaznacz = false };
        (await s.Api.GetJsonAsync($"{oznaczenia}/2026-10", s.Other)).GetProperty("zapisy").GetArrayLength().ShouldBe(0);
        (await Oznacz(poprawne, s.Other)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Oznacz(poprawne, s.Viewer)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await s.Api.StatusOfAsync(HttpMethod.Post, oznaczenia, string.Empty, poprawne)).ShouldBe(HttpStatusCode.Unauthorized);
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{oznaczenia}/2026-10", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Oznaczenia_sa_sprawdzane_ze_slownikiem_i_maja_metadane_rejestru()
    {
        var s = await SetupAsync();
        var sprzedaz = await FakturaAsync(s, "2026-10-05", "1000");
        var zakup = await ZapisAsync(s, await ZakupAsync(s, "Z/1", "2026-10-06", "100"));
        Task<HttpResponseMessage> Oznacz(Guid id, object dane) => s.Api.SendAsync(HttpMethod.Put, $"{Zapisy}/{id}/oznaczenia", dane, s.Owner);
        await PoleAsync(await Oznacz(sprzedaz, new { dowod = "XXX" }), "dowod");
        await PoleAsync(await Oznacz(sprzedaz, new { typDokumentu = "MK" }), "typDokumentu");
        await PoleAsync(await Oznacz(sprzedaz, new { kody = new Dictionary<string, bool> { ["GTU_99"] = true } }), "kody.GTU_99");
        await PoleAsync(await Oznacz(sprzedaz, new { typDokumentu = "WEW", kody = new Dictionary<string, bool> { ["GTU_01"] = true } }), "kody.GTU_01");
        await PoleAsync(await Oznacz(zakup, new { kody = new Dictionary<string, bool> { ["GTU_01"] = true } }), "kody.GTU_01");
        var po = await BodyAsync(await Oznacz(zakup, new { typDokumentu = "MK" }), HttpStatusCode.OK);
        po.GetProperty("oznaczenia").GetProperty("typDokumentu").GetString().ShouldBe("MK");

        async Task<List<string?>> PolaAsync(Guid id) =>
            [.. (await s.Api.GetJsonAsync($"{Zapisy}/{id}/oznaczenia/metadane", s.Owner)).GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString())];
        (await PolaAsync(zakup)).ShouldBe(["dowod", "typDokumentu"]);
        (await PolaAsync(sprzedaz)).ShouldContain("kody.GTU_13");
    }

    [Fact]
    public async Task Authz()
    {
        var s = await SetupAsync();
        var zapis = await FakturaAsync(s, "2026-10-05", "1000");
        var bezFirmy = (await s.Api.RegisterAndLoginAsync()).AccessToken;
        (HttpMethod M, string Sciezka, object? Body, bool Odczyt)[] trasy =
        [
            (HttpMethod.Post, V7, new { miesiac = "2026-10", celZlozenia = 1 }, false), (HttpMethod.Get, $"{V7}/metadane-generowania", null, true),
            (HttpMethod.Put, $"{Zapisy}/{zapis}/oznaczenia", new { }, false), (HttpMethod.Get, $"{Zapisy}/{zapis}/oznaczenia/metadane", null, true),
        ];
        foreach (var (m, sciezka, body, odczyt) in trasy)
        {
            (await s.Api.StatusOfAsync(m, sciezka, string.Empty, body)).ShouldBe(HttpStatusCode.Unauthorized, $"{m} {sciezka}");
            (await s.Api.StatusOfAsync(m, sciezka, bezFirmy, body)).ShouldBe(HttpStatusCode.Forbidden, $"{m} {sciezka}");
            (await s.Api.StatusOfAsync(m, sciezka, s.Viewer, body)).ShouldBe(odczyt ? HttpStatusCode.OK : HttpStatusCode.Forbidden, $"{m} {sciezka}");
            if (sciezka.Contains(zapis.ToString(), StringComparison.Ordinal))
            {
                (await s.Api.StatusOfAsync(m, sciezka, s.Other, body)).ShouldBe(HttpStatusCode.NotFound, $"{m} {sciezka}");
            }
        }
    }

    [Fact]
    public async Task Baza_po_rozliczeniu_pozwala_zmienic_tylko_oznaczenia()
    {
        var s = await SetupAsync();
        await FakturaAsync(s, "2026-10-10", "1000");
        await ZatwierdzAsync(s, "2026-10");
        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Database.ExecuteSqlRawAsync("UPDATE vat_zapisy SET oznaczenia = jsonb_build_object('Dowod', 'DI', 'TypDokumentu', null, 'Kody', jsonb_build_array())", TestContext.Current.CancellationToken)).ShouldBe(1);
        await Should.ThrowAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE vat_zapisy SET oznaczenia = jsonb_build_object(), netto_razem = 1", TestContext.Current.CancellationToken));
    }
}
