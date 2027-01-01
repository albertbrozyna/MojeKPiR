using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Parowanie transakcji z wyciągu (11b-2, ADR-092): propozycje, przyjęcie, ręczne dopasowanie, ZUS i podatki, cofanie, auto-akceptacja, kopia.</summary>
public sealed class ParowanieTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/wyciagi";
    private const string Transakcje = $"{Url}/transakcje";
    private const string Rozrachunki = "/api/v1/rozrachunki";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";
    private const string IbanKlienta = "PL27114020040000300201355387";
    private const string IbanZus = "PL20600000020260005260250274";
    private const string IbanUrzedu = "PL49101000712222526025027400";
    private static readonly string[] DwieFaktury = ["FV/21/2026", "FV/22/2026"];

    private sealed record Stan(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Other, Guid Rachunek, Guid Kontrahent);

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

    private async Task<Stan> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenantId, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01" }, owner), HttpStatusCode.OK);
        var rachunek = Id(await BodyAsync(await api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874" }, owner), HttpStatusCode.Created));
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = true, odbiorca = true,
        }, owner), HttpStatusCode.Created));
        return new Stan(api, tenantId, owner, viewer.AccessToken, other, rachunek, kontrahent);
    }

    private static async Task<Guid> RozrachunekAsync(Stan s, string numer, string kwota, string rodzaj = "Naleznosc", string termin = "2026-12-10") => Id(await BodyAsync(
        await s.Api.PostAsync(Rozrachunki, new { rodzaj, numer, kontrahentId = s.Kontrahent, dataDokumentu = "2026-12-01", termin, kwota }, s.Owner), HttpStatusCode.Created));

    private static async Task<decimal> SaldoAsync(Stan s, Guid rozrachunek) => Dec((await s.Api.GetJsonAsync($"{Rozrachunki}/{rozrachunek}", s.Owner)).GetProperty("data"), "saldo");

    /// <summary>Importuje przelewy (kwota ze znakiem, tytuł, nazwa i rachunek drugiej strony); zwraca import i transakcje w kolejności z argumentów.</summary>
    private static async Task<(Guid Import, List<Guid> Transakcje)> ImportAsync(Stan s, params (decimal Kwota, string Tytul, string Nazwa, string? Iban)[] przelewy)
    {
        var znacznik = Guid.CreateVersion7().ToString("N")[^8..];
        var tekst = new StringBuilder(":20:X\n:25:PL61109010140000071219812874\n:60F:C261201PLN10000,00\n");
        for (var i = 0; i < przelewy.Length; i++)
        {
            var (kwota, tytul, nazwa, iban) = przelewy[i];
            tekst.Append(CultureInfo.InvariantCulture, $":61:261214{(kwota > 0 ? 'C' : 'D')}{Math.Abs(kwota).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',')}NTRF{znacznik}{i}\n:86:020?20{tytul}?32{nazwa}{(iban is null ? "" : "?38" + iban)}\n");
        }

        tekst.Append(CultureInfo.InvariantCulture, $":62F:C261214PLN{(10000m + przelewy.Sum(p => p.Kwota)).ToString("0.00", CultureInfo.InvariantCulture).Replace('.', ',')}\n-");
        using var form = new MultipartFormDataContent("granica-" + znacznik);
        form.Add(new StringContent(s.Rachunek.ToString()), "rachunekId");
        form.Add(new StringContent("true"), "potwierdzOstrzezenia");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(tekst.ToString())), "plik", "wyciag.sta");
        var import = Id((await BodyAsync(await ZalacznikiTestData.SendFormAsync(s.Api, HttpMethod.Post, Url, form, s.Owner), HttpStatusCode.Created)).GetProperty("import"));
        var lista = (await s.Api.GetJsonAsync($"{Url}/{import}/transakcje", s.Owner)).GetProperty("items").EnumerateArray().OrderBy(t => t.GetProperty("lp").GetInt32()).Select(Id).ToList();
        lista.Count.ShouldBe(przelewy.Length);
        return (import, lista);
    }

    private static async Task<List<JsonElement>> PropozycjeAsync(Stan s, Guid transakcja, string? token = null) =>
        [.. (await s.Api.GetJsonAsync($"{Transakcje}/{transakcja}/propozycje", token ?? s.Owner)).EnumerateArray()];

    private static Task<HttpResponseMessage> AkceptujAsync(Stan s, Guid t, JsonElement propozycja) => s.Api.PostAsync($"{Transakcje}/{t}/akceptuj", new { klucz = Tekst(propozycja, "klucz") }, s.Owner);

    private static async Task<JsonElement> TransakcjaAsync(Stan s, Guid t) => (await s.Api.GetJsonAsync($"{Transakcje}/{t}", s.Owner)).GetProperty("data");

    private static async Task<string?> StanAsync(Stan s, Guid t) => Tekst((await TransakcjaAsync(s, t)).GetProperty("transakcja"), "stan");

    private static List<string?> Powody(JsonElement propozycja) => [.. propozycja.GetProperty("uzasadnienia").EnumerateArray().Select(u => Tekst(u, "kod"))];

    [Fact]
    public async Task Authz_walidacja_i_obca_firma()
    {
        var s = await SetupAsync();
        var (_, t) = await ImportAsync(s, (100m, "cokolwiek", "Jan", null));
        var id = t[0];
        foreach (var url in new[] { $"{Transakcje}/{id}", $"{Transakcje}/metadane-listy", $"{Url}/parowanie/metadane-formularza", $"{Url}/parowanie/ustawienia", $"{Url}/parowanie/ustawienia/metadane-formularza" })
        {
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(HttpMethod.Get, url, s.Viewer)).ShouldBe(HttpStatusCode.OK, url);
        }

        var zapisy = new (HttpMethod Metoda, string Url, object? Dane)[]
        {
            (HttpMethod.Post, $"{Transakcje}/{id}/akceptuj", new { klucz = "x" }), (HttpMethod.Post, $"{Transakcje}/{id}/dopasuj", new { cel = "rozrachunki" }),
            (HttpMethod.Post, $"{Transakcje}/{id}/ignoruj", new { powod = "x" }), (HttpMethod.Delete, $"{Transakcje}/{id}/dopasowanie", null), (HttpMethod.Get, $"{Transakcje}/{id}/propozycje", null),
        };
        foreach (var (metoda, url, dane) in zapisy)
        {
            (await s.Api.StatusOfAsync(metoda, url, string.Empty, dane)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(metoda, url, s.Viewer, dane)).ShouldBe(HttpStatusCode.Forbidden, url);
            (await s.Api.StatusOfAsync(metoda, url, s.Other, dane)).ShouldBe(HttpStatusCode.NotFound, url);
        }

        foreach (var (metoda, url, dane) in new[] { (HttpMethod.Post, $"{Url}/parowanie/jednoznaczne", (object)new { }), (HttpMethod.Put, $"{Url}/parowanie/ustawienia", new { }) })
        {
            (await s.Api.StatusOfAsync(metoda, url, string.Empty, dane)).ShouldBe(HttpStatusCode.Unauthorized, url);
            (await s.Api.StatusOfAsync(metoda, url, s.Viewer, dane)).ShouldBe(HttpStatusCode.Forbidden, url);
        }

        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Transakcje}/{id}/akceptuj", s.Owner, new { })).ShouldBe(HttpStatusCode.BadRequest);
        await KodAsync(await s.Api.PostAsync($"{Transakcje}/{id}/akceptuj", new { klucz = "nieznany" }, s.Owner), HttpStatusCode.Conflict, "wyciagi.propozycja_nieaktualna");
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Transakcje}/{id}/ignoruj", s.Owner, new { powod = " " })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Transakcje}/{id}/dopasuj", s.Owner, new { cel = "nieznany" })).ShouldBe(HttpStatusCode.BadRequest);
        await KodAsync(await s.Api.PostAsync($"{Transakcje}/{id}/dopasuj", new { cel = "zus", okres = "2026-11" }, s.Owner), HttpStatusCode.UnprocessableEntity, "wyciagi.tylko_wydatek");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Transakcje}/{id}/dopasowanie", null, s.Owner), HttpStatusCode.UnprocessableEntity, "wyciagi.niedopasowana");
        (await s.Api.StatusOfAsync(HttpMethod.Get, $"{Transakcje}?stan=Zly", s.Owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Put, $"{Url}/parowanie/ustawienia", s.Owner, new { prog = "0.2" })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Url}/parowanie/jednoznaczne", s.Other, new { importId = Guid.CreateVersion7() })).ShouldBe(HttpStatusCode.NotFound);
        (await StanAsync(s, id)).ShouldBe("Nowa");
    }

    [Fact]
    public async Task Propozycja_przyjecie_i_cofniecie()
    {
        var s = await SetupAsync();
        var fv = await RozrachunekAsync(s, "FV/12/2026", "1230");
        await RozrachunekAsync(s, "FV/2/2026", "500");
        await BodyAsync(await s.Api.PostAsync(Rozrachunki, new { rodzaj = "Naleznosc", numer = "FV/12/2026", dataDokumentu = "2026-12-01", kwota = "1230" }, s.Other), HttpStatusCode.Created);
        var (import, t) = await ImportAsync(s, (1230m, "Zaplata za fv 12 2026", "KLIENT S.A.", IbanKlienta), (1230m, "Zaplata za FV/12/2026", "Klient SA", IbanKlienta));

        var p = await PropozycjeAsync(s, t[0]);
        var pierwsza = p[0];
        pierwsza.GetProperty("rozrachunki").EnumerateArray().Select(Id).ShouldBe([fv]);
        Powody(pierwsza).ShouldBe(["kwota_dokladna", "nazwa_kontrahenta", "numer_dokumentu", "termin_zblizony"], ignoreOrder: true);
        pierwsza.GetProperty("pewna").GetBoolean().ShouldBeTrue();
        Dec(pierwsza, "pewnosc").ShouldBe(0.9496m); // 1 − 0,4·0,2·0,7·0,9
        p.Count(x => x.GetProperty("pewna").GetBoolean()).ShouldBe(1);

        var wynik = await BodyAsync(await AkceptujAsync(s, t[0], pierwsza), HttpStatusCode.OK);
        (Tekst(wynik.GetProperty("transakcja"), "stan"), Tekst(wynik.GetProperty("dopasowanie"), "sposob")).ShouldBe(("Dopasowana", "Propozycja"));
        (await SaldoAsync(s, fv)).ShouldBe(0m);
        var platnosc = (await s.Api.GetJsonAsync("/api/v1/platnosci", s.Owner)).GetProperty("items").EnumerateArray().Single();
        (Tekst(platnosc, "zrodlo"), Tekst(platnosc, "data"), Dec(platnosc, "kwota")).ShouldBe(("Wyciag", "2026-12-14", 1230m));

        // Rachunek nadawcy jest już znany z pierwszego dopasowania, a zapłaconej faktury nie da się zapłacić drugi raz.
        await KodAsync(await AkceptujAsync(s, t[1], pierwsza), HttpStatusCode.Conflict, "wyciagi.propozycja_nieaktualna");
        Powody((await PropozycjeAsync(s, t[1])).Single()).ShouldContain("rachunek_kontrahenta");
        await KodAsync(await s.Api.PostAsync($"{Transakcje}/{t[0]}/ignoruj", new { powod = "x" }, s.Owner), HttpStatusCode.UnprocessableEntity, "wyciagi.juz_dopasowana");
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"{Url}/{import}", null, s.Owner), HttpStatusCode.UnprocessableEntity, "wyciagi.sa_dopasowania");
        (await s.Api.GetJsonAsync($"{Url}/{import}/transakcje", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(2);
        await KodAsync(await s.Api.SendAsync(HttpMethod.Delete, $"/api/v1/firma/rachunki/{s.Rachunek}", null, s.Owner), HttpStatusCode.UnprocessableEntity, "firma.rachunek_ma_wyciagi");

        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Transakcje}/{t[0]}/dopasowanie", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await StanAsync(s, t[0]), await SaldoAsync(s, fv)).ShouldBe(("Nowa", 1230m));

        // Druga droga: płatność anulowana w rozrachunkach zwalnia transakcję.
        await BodyAsync(await AkceptujAsync(s, t[0], (await PropozycjeAsync(s, t[0]))[0]), HttpStatusCode.OK);
        var nowa = (await TransakcjaAsync(s, t[0])).GetProperty("dopasowanie").GetProperty("zapisId").GetGuid();
        await BodyAsync(await s.Api.PostAsync($"/api/v1/platnosci/{nowa}/anuluj", new { powod = "pomyłka" }, s.Owner), HttpStatusCode.OK);
        await factory.DrainOutboxAsync();
        (await StanAsync(s, t[0])).ShouldBe("Nowa");
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{import}", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Jeden_przelew_za_dwie_faktury_reczny_podzial_i_istniejaca_platnosc()
    {
        var s = await SetupAsync();
        var a = await RozrachunekAsync(s, DwieFaktury[0], "300");
        var b = await RozrachunekAsync(s, DwieFaktury[1], "200");
        var c = await RozrachunekAsync(s, "KOSZT/7", "1000", "Zobowiazanie");
        await BodyAsync(await s.Api.PostAsync("/api/v1/platnosci", new { kierunek = "Wplyw", data = "2026-12-12", kwota = "77", forma = "przelew" }, s.Owner), HttpStatusCode.Created);
        var (_, t) = await ImportAsync(s, (500m, "FV/21/2026, FV/22/2026", "Ktos inny", null), (-400m, "zaliczka", "Dostawca", null), (77m, "wplata", "Jan", null), (-12.5m, "Oplata za prowadzenie", "Bank", null));

        var grupa = (await PropozycjeAsync(s, t[0]))[0];
        grupa.GetProperty("rozrachunki").EnumerateArray().Select(r => Tekst(r, "numer")).ShouldBe(DwieFaktury, ignoreOrder: true);
        await BodyAsync(await AkceptujAsync(s, t[0], grupa), HttpStatusCode.OK);
        (await SaldoAsync(s, a), await SaldoAsync(s, b)).ShouldBe((0m, 0m));

        // Ręcznie: część zobowiązania; więcej niż kwota przelewu i obcy rozrachunek są odrzucane w całości.
        var url = $"{Transakcje}/{t[1]}/dopasuj";
        (await s.Api.StatusOfAsync(HttpMethod.Post, url, s.Owner, new { cel = "rozrachunki", alokacje = new[] { new { rozrachunekId = c, kwota = "401" } } })).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await s.Api.StatusOfAsync(HttpMethod.Post, url, s.Owner, new { cel = "rozrachunki", alokacje = new[] { new { rozrachunekId = Guid.CreateVersion7() } } })).ShouldBe(HttpStatusCode.NotFound);
        (await StanAsync(s, t[1])).ShouldBe("Nowa");
        var reczne = await BodyAsync(await s.Api.PostAsync(url, new { cel = "rozrachunki", alokacje = new[] { new { rozrachunekId = c, kwota = "400" } } }, s.Owner), HttpStatusCode.OK);
        Tekst(reczne.GetProperty("dopasowanie"), "sposob").ShouldBe("Reczne");
        (await SaldoAsync(s, c)).ShouldBe(600m);
        await KodAsync(await s.Api.PostAsync(url, new { cel = "rozrachunki" }, s.Owner), HttpStatusCode.UnprocessableEntity, "wyciagi.juz_dopasowana");

        // Płatność wpisana wcześniej: powiązanie nie tworzy drugiej, a cofnięcie jej nie usuwa.
        var wpisana = (await PropozycjeAsync(s, t[2])).Single(p => Tekst(p, "cel") == "platnosc");
        await BodyAsync(await AkceptujAsync(s, t[2], wpisana), HttpStatusCode.OK);
        async Task<int> LiczbaAsync() => (await s.Api.GetJsonAsync("/api/v1/platnosci?q=&limit=100", s.Owner)).GetProperty("items").EnumerateArray().Count(p => Dec(p, "kwota") == 77m && !p.GetProperty("anulowana").GetBoolean());
        (await LiczbaAsync()).ShouldBe(1);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Transakcje}/{t[2]}/dopasowanie", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await LiczbaAsync()).ShouldBe(1);

        await BodyAsync(await s.Api.PostAsync($"{Transakcje}/{t[3]}/ignoruj", new { powod = "opłata bankowa" }, s.Owner), HttpStatusCode.OK);
        (await s.Api.GetJsonAsync($"{Transakcje}?stan=Zignorowana", s.Owner)).GetProperty("items").EnumerateArray().Select(Id).ShouldBe([t[3]]);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Transakcje}/{t[3]}/dopasowanie", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        (await StanAsync(s, t[3])).ShouldBe("Nowa");
    }

    [Fact]
    public async Task Zus_i_podatki_rozpoznane_po_rachunku_i_tytule()
    {
        var s = await SetupAsync();
        var (_, t) = await ImportAsync(
            s, (-1926.76m, "Skladki", "ZUS", IbanZus), (-350m, "/TI/N5260250274/OKR/26M11/SFP/PIT5L", "Urzad Skarbowy", IbanUrzedu), (-800m, "/TI/N5260250274/OKR/26M11/SFP/VAT-7", "Urzad Skarbowy", IbanUrzedu));

        var zus = (await PropozycjeAsync(s, t[0])).Single();
        (Tekst(zus, "cel"), Tekst(zus, "okres")).ShouldBe(("zus", "2026-11"));

        // Bez wyliczonych składek program nie wie, ile z wpłaty jest na co — podział podaje użytkownik.
        (await BodyAsync(await AkceptujAsync(s, t[0], zus), HttpStatusCode.BadRequest)).GetProperty("errors").TryGetProperty("spoleczne", out _).ShouldBeTrue();
        await BodyAsync(
            await s.Api.PostAsync($"{Transakcje}/{t[0]}/dopasuj", new { cel = "zus", okres = "2026-11", spoleczne = "1500", zdrowotna = "426.76" }, s.Owner), HttpStatusCode.OK);
        var wplata = (await s.Api.GetJsonAsync("/api/v1/zus/platnosci", s.Owner)).ToString();
        wplata.ShouldContain("1926.76");

        var pit = (await PropozycjeAsync(s, t[1])).Single();
        (Tekst(pit, "cel"), Tekst(pit, "okres")).ShouldBe(("pit", "2026-11"));
        Powody(pit).ShouldContain("okres_w_tytule");
        await BodyAsync(await AkceptujAsync(s, t[1], pit), HttpStatusCode.OK);
        (await s.Api.GetJsonAsync("/api/v1/pit/wplaty", s.Owner)).ToString().ShouldContain("2026-11");

        var vat = (await PropozycjeAsync(s, t[2])).Single();
        (Tekst(vat, "cel"), Tekst(vat, "okres")).ShouldBe(("vat", "2026-11"));
        await BodyAsync(await AkceptujAsync(s, t[2], vat), HttpStatusCode.OK);
        (await s.Api.GetJsonAsync("/api/v1/vat/wplaty", s.Owner)).GetProperty("items").EnumerateArray().Select(w => (Tekst(w, "okres"), Tekst(w, "kwota"))).ShouldBe([("2026-11", "800.00")]);

        foreach (var id in t)
        {
            (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Transakcje}/{id}/dopasowanie", s.Owner)).ShouldBe(HttpStatusCode.NoContent);
        }

        (await s.Api.GetJsonAsync("/api/v1/zus/platnosci", s.Owner)).ToString().ShouldNotContain("1926.76");
        (await s.Api.GetJsonAsync("/api/v1/vat/wplaty", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(0);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Transakcje}/{t[1]}/dopasuj", s.Owner, new { cel = "pit", okres = "bzdura" })).ShouldBe(HttpStatusCode.BadRequest);
        (await s.Api.StatusOfAsync(HttpMethod.Post, $"{Transakcje}/{t[2]}/dopasuj", s.Owner, new { cel = "vat" })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Jednoznaczne_naraz_i_automatycznie_po_imporcie()
    {
        var s = await SetupAsync();
        var a = await RozrachunekAsync(s, "FV/31/2026", "100");
        var b = await RozrachunekAsync(s, "FV/32/2026", "100");
        var (import, t) = await ImportAsync(s, (100m, "FV/31/2026", "Klient SA", null), (100m, "przelew", "Nieznany", null), (150m, "FV/32/2026", "Klient SA", null));

        // Domyślnie nic się nie dzieje samo.
        await factory.DrainOutboxAsync();
        (await StanAsync(s, t[0])).ShouldBe("Nowa");
        var wynik = await BodyAsync(await s.Api.PostAsync($"{Url}/parowanie/jednoznaczne", new { importId = import }, s.Owner), HttpStatusCode.OK);
        (wynik.GetProperty("sprawdzono").GetInt32(), wynik.GetProperty("dopasowano").GetInt32()).ShouldBe((3, 1));

        // 100 zł bez tytułu i nadpłata 150 zł za fakturę na 100 zł zostają dla człowieka.
        (await StanAsync(s, t[0]), await StanAsync(s, t[1]), await StanAsync(s, t[2])).ShouldBe(("Dopasowana", "Nowa", "Nowa"));
        (await SaldoAsync(s, a), await SaldoAsync(s, b)).ShouldBe((0m, 100m));

        var ustawienia = await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/parowanie/ustawienia", new { autoAkceptacja = true, prog = "0.8", wagi = new { nazwa_kontrahenta = "0" } }, s.Owner), HttpStatusCode.OK);
        (Dec(ustawienia, "prog"), Dec(ustawienia.GetProperty("wagi"), "nazwa_kontrahenta"), Dec(ustawienia.GetProperty("wagi"), "kwota_dokladna")).ShouldBe((0.8m, 0m, 0.6m));
        (await s.Api.GetJsonAsync($"{Url}/parowanie/ustawienia", s.Owner)).GetProperty("autoAkceptacja").GetBoolean().ShouldBeTrue();
        (await s.Api.GetJsonAsync($"{Url}/parowanie/ustawienia", s.Other)).GetProperty("autoAkceptacja").GetBoolean().ShouldBeFalse();
        var (_, kolejne) = await ImportAsync(s, (100m, "faktura FV/32/2026", "Klient SA", null));
        await factory.DrainOutboxAsync();
        var d = (await TransakcjaAsync(s, kolejne[0])).GetProperty("dopasowanie");
        Tekst(d, "sposob").ShouldBe("Automatyczne");
        (await SaldoAsync(s, b)).ShouldBe(0m);
        (await s.Api.GetJsonAsync("/api/v1/audyt?limit=100", s.Owner)).ToString().ShouldContain("AutomatyczneDopasowanie");
    }

    [Fact]
    public async Task Rownolegle_dopasowanie_tworzy_jedna_platnosc_a_dopasowania_nie_da_sie_przerobic()
    {
        var s = await SetupAsync();
        var fv = await RozrachunekAsync(s, "FV/41/2026", "100");
        var (_, t) = await ImportAsync(s, (100m, "FV/41/2026", "Klient SA", null));
        var dane = new { cel = "rozrachunki", alokacje = new[] { new { rozrachunekId = fv } } };
        var kody = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => s.Api.StatusOfAsync(HttpMethod.Post, $"{Transakcje}/{t[0]}/dopasuj", s.Owner, dane)));
        kody.Count(k => k == HttpStatusCode.OK).ShouldBe(1, string.Join(",", kody));
        kody.Count(k => k == HttpStatusCode.UnprocessableEntity).ShouldBe(4, string.Join(",", kody)); // wyciagi.juz_dopasowana
        (await s.Api.GetJsonAsync("/api/v1/platnosci", s.Owner)).GetProperty("items").GetArrayLength().ShouldBe(1);

        using var scope = factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(s.Tenant), TestContext.Current.CancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var blad = await Should.ThrowAsync<Exception>(() => db.Database.ExecuteSqlRawAsync("UPDATE dopasowania_transakcji SET cel = 'vat'", TestContext.Current.CancellationToken));
        blad.Message.ShouldContain("niezmienne");
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_dopasowania_i_ustawienia()
    {
        var s = await SetupAsync();
        await RozrachunekAsync(s, "FV/51/2026", "100");
        var (_, t) = await ImportAsync(s, (100m, "FV/51/2026", "Klient SA", null), (5m, "odsetki", "Bank", null));
        await BodyAsync(await AkceptujAsync(s, t[0], (await PropozycjeAsync(s, t[0]))[0]), HttpStatusCode.OK);
        await BodyAsync(await s.Api.PostAsync($"{Transakcje}/{t[1]}/ignoruj", new { powod = "odsetki bankowe" }, s.Owner), HttpStatusCode.OK);
        await BodyAsync(await s.Api.SendAsync(HttpMethod.Put, $"{Url}/parowanie/ustawienia", new { tolerancjaDni = 3 }, s.Owner), HttpStatusCode.OK);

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

        var cel = s with { Owner = docelowy };
        (await s.Api.GetJsonAsync($"{Url}/parowanie/ustawienia", docelowy)).GetProperty("tolerancjaDni").GetInt32().ShouldBe(3);
        var dopasowana = Id((await s.Api.GetJsonAsync($"{Transakcje}?stan=Dopasowana", docelowy)).GetProperty("items").EnumerateArray().Single());
        var platnosc = Id((await s.Api.GetJsonAsync("/api/v1/platnosci", docelowy)).GetProperty("items").EnumerateArray().Single());
        (await TransakcjaAsync(cel, dopasowana)).GetProperty("dopasowanie").GetProperty("zapisId").GetGuid().ShouldBe(platnosc);
        (await s.Api.StatusOfAsync(HttpMethod.Delete, $"{Transakcje}/{dopasowana}/dopasowanie", docelowy)).ShouldBe(HttpStatusCode.NoContent);
    }
}
