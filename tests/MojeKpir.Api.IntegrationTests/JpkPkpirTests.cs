using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;
using Npgsql;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07c: JPK_PKPIR (3) — generacja roczna i na żądanie, walidacja XSD, archiwum, zatwierdzenie, oznaczenie wysłania i blokada księgi (ADR-067).</summary>
public sealed class JpkPkpirTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Jpk = "/api/v1/kpir/jpk";
    private const string Wpisy = "/api/v1/kpir/wpisy";
    private const string Spisy = "/api/v1/kpir/spisy";
    private static readonly XNamespace Ns = "http://jpk.mf.gov.pl/wzor/2024/10/30/10302/";

    private static readonly object Podatnik = new { imiePierwsze = "Jan", nazwisko = "Kowalski", dataUrodzenia = "1980-05-10", kodUrzedu = "1471", kasowyPit = false };

    private static object Zlecenie(int cel, int? rok = null, string? od = null, string? @do = null) =>
        new { celZlozenia = cel, rok, dataOd = od, dataDo = @do, podatnik = Podatnik };

    private static object Sprzedaz(string data, string numer, decimal kwota) => new
    {
        dataZdarzenia = data,
        zbiorczy = false,
        teksty = new Dictionary<string, string> { ["numer_dowodu"] = numer, ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5, Warszawa", ["opis_zdarzenia"] = "Sprzedaż usług" },
        kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = Kwota(kwota) },
    };

    private static object Koszt(string data, string numer, string kolumna, decimal kwota, string? kolumna2 = null, decimal kwota2 = 0m) => new
    {
        dataZdarzenia = data,
        zbiorczy = false,
        teksty = new Dictionary<string, string> { ["numer_dowodu"] = numer, ["opis_zdarzenia"] = "Zakup" },
        kwoty = kolumna2 is null
            ? new Dictionary<string, string> { [kolumna] = Kwota(kwota) }
            : new Dictionary<string, string> { [kolumna] = Kwota(kwota), [kolumna2] = Kwota(kwota2) },
    };

    private static string Kwota(decimal kwota) => kwota.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static decimal Dec(JsonElement e) => e.ValueKind == JsonValueKind.String ? decimal.Parse(e.GetString()!, System.Globalization.CultureInfo.InvariantCulture) : e.GetDecimal();

    private async Task<(AuthApi Api, Guid Tenant, string Owner, string Viewer, string Accountant, string Other, string BezFirmy)> SetupAsync(bool zNip = true)
    {
        // Wspólny, stały „dziś” testów tej klasy (rok 2026 zakończony); ustawiany przed logowaniem, by tokeny nie wygasły.
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        if (zNip)
        {
            using var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nazwaPelna = "Jan Kowalski", nip = "5260250274", email = "jan@example.test", telefon = "123456789" }, token);
            await JsonAsync(firma, HttpStatusCode.OK);
        }

        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var accountant = await api.AddMemberAsync(factory, token, tenantId, "Accountant");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var bezFirmy = await api.RegisterAndLoginAsync();
        return (api, tenantId, token, viewer.AccessToken, accountant.AccessToken, otherToken, bezFirmy.AccessToken);
    }

    private static async Task ZapiszAsync(AuthApi api, string token, object dane)
    {
        using var response = await api.PostAsync(Wpisy, dane, token);
        var wpis = await JsonAsync(response, HttpStatusCode.Created);
        using var ksieguj = await api.PostAsync($"{Wpisy}/zaksieguj", new { ids = new[] { wpis.GetProperty("id").GetGuid() } }, token);
        await JsonAsync(ksieguj, HttpStatusCode.OK);
    }

    private static async Task SpisAsync(AuthApi api, string token, string przyczyna, string data, decimal ilosc, decimal cena, string zakonczenie, string wycena)
    {
        using var utworz = await api.PostAsync(
            Spisy,
            new
            {
                przyczyna, dataSpisu = data, wlasciciel = "Jan Kowalski",
                pozycje = new object[] { new { opis = "Towar", jednostkaMiary = "szt.", ilosc = Kwota(ilosc), cena = Kwota(cena), metodaWyceny = "cena_zakupu_lub_nabycia" } },
            },
            token);
        var id = (await JsonAsync(utworz, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var zatwierdz = await api.PostAsync($"{Spisy}/{id}/zatwierdz", new { dataZakonczenia = zakonczenie, dataWyceny = wycena }, token);
        await JsonAsync(zatwierdz, HttpStatusCode.OK);
    }

    private static async Task<JsonElement> GenerujAsync(AuthApi api, string token, object zlecenie, HttpStatusCode oczekiwany = HttpStatusCode.Created)
    {
        using var response = await api.PostAsync($"{Jpk}/pkpir", zlecenie, token);
        return await JsonAsync(response, oczekiwany);
    }

    private static async Task<string> KodBleduAsync(AuthApi api, string token, object zlecenie, HttpStatusCode status)
    {
        using var response = await api.PostAsync($"{Jpk}/pkpir", zlecenie, token);
        return (await JsonAsync(response, status)).GetProperty("code").GetString()!;
    }

    private static async Task<(XDocument Xml, byte[] Bajty, string Naglowek)> PobierzXmlAsync(AuthApi api, string token, Guid id)
    {
        using var response = await api.SendAsync(HttpMethod.Get, $"{Jpk}/{id}/plik", null, token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/xml");
        response.Content.Headers.ContentDisposition!.DispositionType.ShouldBe("attachment");
        response.Headers.GetValues("X-Content-Type-Options").ShouldContain("nosniff");
        var bajty = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        return (XDocument.Parse(System.Text.Encoding.UTF8.GetString(bajty)), bajty, response.Headers.GetValues("X-Content-SHA256").Single());
    }

    private static decimal P(XDocument xml, string nazwa) =>
        decimal.Parse(xml.Root!.Element(Ns + "PKPIRInfo")!.Element(Ns + nazwa)!.Value, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public async Task Authz_brak_tokena_brak_firmy_rola_i_obca_firma()
    {
        var (api, _, owner, viewer, accountant, other, bezFirmy) = await SetupAsync();
        await ZapiszAsync(api, owner, Sprzedaz("2026-03-05", "FV 1/2026", 100m));
        var id = (await GenerujAsync(api, owner, Zlecenie(0, od: "2026-03-01", @do: "2026-03-31"))).GetProperty("plik").GetProperty("id").GetGuid();

        var odczyt = new[] { Jpk, $"{Jpk}/{id}", $"{Jpk}/{id}/plik", $"{Jpk}/{id}/walidacja" };
        foreach (var sciezka in odczyt)
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden, sciezka);
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, viewer)).ShouldBe(HttpStatusCode.OK, sciezka);
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/pkpir", string.Empty, Zlecenie(0, 2026))).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/zatwierdz", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/oznacz-wyslany", string.Empty, new { numerReferencyjny = "R", dataWyslania = "2027-01-10" })).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/pkpir", bezFirmy, Zlecenie(0, 2026))).ShouldBe(HttpStatusCode.Forbidden);

        // Podgląd: tylko odczyt.
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/pkpir", viewer, Zlecenie(0, 2026))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/zatwierdz", viewer)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/oznacz-wyslany", viewer, new { numerReferencyjny = "R", dataWyslania = "2027-01-10" })).ShouldBe(HttpStatusCode.Forbidden);

        // Księgowy generuje i zatwierdza.
        var drugi = (await GenerujAsync(api, accountant, Zlecenie(0, od: "2026-03-01", @do: "2026-03-31"))).GetProperty("plik").GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{drugi}/zatwierdz", accountant)).ShouldBe(HttpStatusCode.OK);

        // Obca firma nie widzi pliku (404 jak dla nieistniejącego) i nie może na nim działać.
        foreach (var sciezka in odczyt.Skip(1))
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, other)).ShouldBe(HttpStatusCode.NotFound, sciezka);
        }

        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{drugi}/zatwierdz", other)).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{drugi}/oznacz-wyslany", other, new { numerReferencyjny = "R", dataWyslania = "2027-01-10" })).ShouldBe(HttpStatusCode.NotFound);
        (await api.GetJsonAsync(Jpk, other)).GetArrayLength().ShouldBe(0);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/pkpir", other, Zlecenie(0, od: "2026-03-01", @do: "2026-03-31"))).ShouldBe(HttpStatusCode.UnprocessableEntity); // brak NIP i zapisów u obcej firmy
    }

    [Fact]
    public async Task Walidacja_wejscia_i_bledy_biznesowe()
    {
        var (api, _, owner, _, _, _, _) = await SetupAsync();
        await ZapiszAsync(api, owner, Sprzedaz("2026-03-05", "FV 1/2026", 100m));

        foreach (var zle in new object[]
        {
            Zlecenie(7, 2026),
            Zlecenie(1),
            Zlecenie(1, 2026, "2026-01-01", "2026-12-31"),
            Zlecenie(0),
            Zlecenie(0, od: "2026-03-01"),
            Zlecenie(0, od: "2026-12-01", @do: "2027-01-31"),
            Zlecenie(0, od: "2026-03-31", @do: "2026-03-01"),
            Zlecenie(0, 1999),
            new { celZlozenia = 0, rok = 2026 },
            new { celZlozenia = 0, rok = 2026, podatnik = new { imiePierwsze = "", nazwisko = "K", dataUrodzenia = "1980-05-10", kodUrzedu = "1471", kasowyPit = false } },
            new { celZlozenia = 0, rok = 2026, podatnik = new { imiePierwsze = "Jan", nazwisko = "K", dataUrodzenia = "1980-05-10", kodUrzedu = "14", kasowyPit = false } },
            new { celZlozenia = 0, rok = 2026, wynagrodzeniaWNaturze = "-5", podatnik = Podatnik },
        })
        {
            (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/pkpir", owner, zle)).ShouldBe(HttpStatusCode.BadRequest, JsonSerializer.Serialize(zle));
        }

        // Rok pełny z kodem urzędu spoza słownika MF: plik niezgodny z XSD nie jest zapisywany.
        var xsd = await KodBleduAsync(api, owner, new { celZlozenia = 0, rok = 2026, podatnik = new { imiePierwsze = "Jan", nazwisko = "Kowalski", dataUrodzenia = "1980-05-10", kodUrzedu = "9999", kasowyPit = false } }, HttpStatusCode.BadRequest);
        xsd.ShouldBe("kpir.jpk_niezgodny_z_xsd");
        (await api.GetJsonAsync(Jpk, owner)).GetArrayLength().ShouldBe(0);

        (await KodBleduAsync(api, owner, Zlecenie(0, od: "2026-04-01", @do: "2026-04-30"), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_pusta_ksiega");
        (await KodBleduAsync(api, owner, Zlecenie(0, 2025), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_brak_mapowania");
        (await KodBleduAsync(api, owner, Zlecenie(2, 2026), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_brak_zlozenia");
        (await KodBleduAsync(api, owner, Zlecenie(1, 2026), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_okres_otwarty");

        var (api2, _, bezNip, _, _, _, _) = await SetupAsync(zNip: false);
        (await KodBleduAsync(api2, bezNip, Zlecenie(0, 2026), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_brak_nip");

        foreach (var sciezka in new[] { $"{Jpk}?rodzaj=pkpir", $"{Jpk}?rodzaj=PKPIR&rok=1999" })
        {
            (await api.StatusOfAsync(HttpMethod.Get, sciezka, owner)).ShouldBe(HttpStatusCode.BadRequest, sciezka);
        }

        (await api.StatusOfAsync(HttpMethod.Get, $"{Jpk}/{Guid.CreateVersion7()}", owner)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Na_zadanie_generuje_poprawny_XML_zgodny_z_XSD_z_archiwum_i_sumami()
    {
        var (api, _, owner, viewer, _, _, _) = await SetupAsync();
        await ZapiszAsync(api, owner, Sprzedaz("2026-03-05", "FV 1/2026", 1230m));
        await ZapiszAsync(api, owner, Koszt("2026-03-10", "FZ 7", "zakup_towarow", 200m, "koszty_uboczne", 15.5m));
        await ZapiszAsync(api, owner, Sprzedaz("2026-04-02", "FV 2/2026", 999m));

        var wynik = await GenerujAsync(api, owner, Zlecenie(0, od: "2026-03-01", @do: "2026-03-31"));

        var plik = wynik.GetProperty("plik");
        plik.GetProperty("status").GetString().ShouldBe("Wygenerowany");
        plik.GetProperty("liczbaWierszy").GetInt32().ShouldBe(2);
        Dec(plik.GetProperty("sumaPrzychodow")).ShouldBe(1230m);
        plik.GetProperty("celZlozenia").GetInt32().ShouldBe(0);
        plik.GetProperty("kodSystemowy").GetString().ShouldBe("JPK_PKPIR (3)");
        wynik.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldContain(o => o!.Contains("03", StringComparison.Ordinal) && o.Contains("nie są zamknięte", StringComparison.Ordinal));

        var id = plik.GetProperty("id").GetGuid();
        var (xml, bajty, naglowek) = await PobierzXmlAsync(api, viewer, id);
        Convert.ToHexString(SHA256.HashData(bajty)).ToLowerInvariant().ShouldBe(naglowek);
        naglowek.ShouldBe(plik.GetProperty("sha256").GetString());
        var jpk = xml.Root!;
        jpk.Name.ShouldBe(Ns + "JPK");
        jpk.Element(Ns + "Naglowek")!.Element(Ns + "CelZlozenia")!.Value.ShouldBe("0");
        jpk.Element(Ns + "Naglowek")!.Element(Ns + "DataOd")!.Value.ShouldBe("2026-03-01");
        jpk.Element(Ns + "Podmiot1")!.Descendants().First(e => e.Name.LocalName == "NIP").Value.ShouldBe("5260250274");
        jpk.Elements(Ns + "PKPIRWiersz").Count().ShouldBe(2);
        jpk.Element(Ns + "PKPIRCtrl")!.Element(Ns + "LiczbaWierszy")!.Value.ShouldBe("2");
        jpk.Element(Ns + "PKPIRCtrl")!.Element(Ns + "SumaPrzychodow")!.Value.ShouldBe("1230.00");
        P(xml, "P_3").ShouldBe(215.5m);
        P(xml, "P_4").ShouldBe(1014.5m);

        var walidacja = await api.GetJsonAsync($"{Jpk}/{id}/walidacja", viewer);
        walidacja.GetProperty("poprawny").GetBoolean().ShouldBeTrue();
        walidacja.GetProperty("skrotZgodny").GetBoolean().ShouldBeTrue();
        (await api.GetJsonAsync($"{Jpk}?rodzaj=PKPIR&rok=2026", viewer)).GetArrayLength().ShouldBe(1);

        // Ponowne wygenerowanie za ten sam okres zastępuje niewysłany plik; idempotentny klucz zwraca ten sam wynik.
        using var drugi = await api.SendAsync(HttpMethod.Post, $"{Jpk}/pkpir", Zlecenie(0, od: "2026-03-01", @do: "2026-03-31"), owner);
        (await JsonAsync(drugi, HttpStatusCode.Created)).GetProperty("plik").GetProperty("id").GetGuid().ShouldNotBe(id);
        var lista = await api.GetJsonAsync(Jpk, owner);
        lista.EnumerateArray().Count(p => p.GetProperty("status").GetString() == "Zastapiony").ShouldBe(1);
        lista.EnumerateArray().Count(p => p.GetProperty("status").GetString() == "Wygenerowany").ShouldBe(1);

        var klucz = Guid.CreateVersion7().ToString();
        async Task<Guid> ZKluczemAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Jpk}/pkpir", UriKind.Relative)) { Content = JsonContent.Create(Zlecenie(0, od: "2026-04-01", @do: "2026-04-30")) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner);
            request.Headers.Add("Idempotency-Key", klucz);
            using var response = await api.Client.SendAsync(request, TestContext.Current.CancellationToken);
            return (await JsonAsync(response, HttpStatusCode.Created)).GetProperty("plik").GetProperty("id").GetGuid();
        }

        (await ZKluczemAsync()).ShouldBe(await ZKluczemAsync());
        (await api.GetJsonAsync($"{Jpk}?rok=2026", owner)).EnumerateArray().Count(p => p.GetProperty("dataOd").GetString() == "2026-04-01").ShouldBe(1);
    }

    [Fact]
    public async Task Roczny_plik_zgodny_z_dochodem_rocznym_blokuje_ksiege_po_oznaczeniu_wyslania()
    {
        var (api, _, owner, viewer, _, _, _) = await SetupAsync();
        await SpisAsync(api, owner, "koniec_roku", "2025-12-31", 10, 12.5m, "2025-12-31", "2026-01-02");
        await ZapiszAsync(api, owner, Sprzedaz("2026-03-05", "FV 1/2026", 1230m));
        await ZapiszAsync(api, owner, Koszt("2026-04-10", "FZ 1", "zakup_towarow", 300m, "koszty_uboczne", 30m));
        await ZapiszAsync(api, owner, Koszt("2026-05-12", "FZ 2", "pozostale_wydatki", 120m));
        await SpisAsync(api, owner, "spis_miesieczny", "2026-06-30", 1, 50m, "2026-06-30", "2026-07-01");
        await SpisAsync(api, owner, "koniec_roku", "2026-12-31", 2, 50m, "2026-12-31", "2027-01-02");

        // Roczny plik wymaga zamkniętej księgi.
        (await KodBleduAsync(api, owner, Zlecenie(1, 2026), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_okres_otwarty");
        using (var zamkniecie = await api.PostAsync("/api/v1/kpir/lata/2026/zamknij", new { bezSpisu = false }, owner))
        {
            await JsonAsync(zamkniecie, HttpStatusCode.OK);
        }

        var dochod = await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2026", owner);
        var wynik = await GenerujAsync(api, owner, Zlecenie(1, 2026));
        var id = wynik.GetProperty("plik").GetProperty("id").GetGuid();
        var (xml, _, _) = await PobierzXmlAsync(api, viewer, id);

        // Sumy PKPIRInfo i kontrolne zgodne z dochodem rocznym i księgą.
        P(xml, "P_1").ShouldBe(Dec(dochod.GetProperty("remanentPoczatkowy").GetProperty("wartosc")));
        P(xml, "P_2").ShouldBe(Dec(dochod.GetProperty("remanentKoncowy").GetProperty("wartosc")));
        P(xml, "P_3").ShouldBe(Dec(dochod.GetProperty("kosztyUzyskaniaPrzychodu")));
        P(xml, "P_4").ShouldBe(Dec(dochod.GetProperty("dochod")));
        (P(xml, "P_1"), P(xml, "P_2"), P(xml, "P_3"), P(xml, "P_4")).ShouldBe((125m, 100m, 475m, 755m));
        Dec(wynik.GetProperty("plik").GetProperty("sumaPrzychodow")).ShouldBe(Dec(dochod.GetProperty("przychod")));
        var spisy = xml.Root!.Elements(Ns + "PKPIRSpis").ToList();
        spisy.Count.ShouldBe(1);
        spisy[0].Element(Ns + "P_5A")!.Value.ShouldBe("2026-06-30");
        spisy[0].Element(Ns + "P_5B")!.Value.ShouldBe("50.00");
        xml.Root.Element(Ns + "Naglowek")!.Element(Ns + "DataDo")!.Value.ShouldBe("2026-12-31");
        wynik.GetProperty("plik").GetProperty("liczbaWierszy").GetInt32().ShouldBe(3);

        // Cykl: oznaczyć można dopiero zatwierdzony plik; numer i data wymagane.
        (await KodBleduAsync2(api, owner, $"{Jpk}/{id}/oznacz-wyslany", new { numerReferencyjny = "REF-1", dataWyslania = "2027-01-10" }, HttpStatusCode.UnprocessableEntity)).ShouldBe("jpk.plik_nie_zatwierdzony");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/zatwierdz", owner)).ShouldBe(HttpStatusCode.OK);
        (await KodBleduAsync2(api, owner, $"{Jpk}/{id}/zatwierdz", null, HttpStatusCode.UnprocessableEntity)).ShouldBe("jpk.plik_nie_wygenerowany");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/oznacz-wyslany", owner, new { numerReferencyjny = "", dataWyslania = "2027-01-10" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/oznacz-wyslany", owner, new { numerReferencyjny = "REF-1", dataWyslania = "2027-02-01" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/oznacz-wyslany", owner, new { numerReferencyjny = "REF-1", dataWyslania = "2020-01-01" })).ShouldBe(HttpStatusCode.BadRequest);
        using (var wyslany = await api.PostAsync($"{Jpk}/{id}/oznacz-wyslany", new { numerReferencyjny = "REF-1", dataWyslania = "2027-01-10" }, owner))
        {
            var plik = (await JsonAsync(wyslany, HttpStatusCode.OK));
            plik.GetProperty("status").GetString().ShouldBe("Wyslany");
            plik.GetProperty("numerReferencyjny").GetString().ShouldBe("REF-1");
        }

        // Księga zablokowana, drugie złożenie odrzucone, korekta możliwa.
        (await api.GetJsonAsync("/api/v1/kpir/okresy?rok=2026", owner)).EnumerateArray().All(o => o.GetProperty("status").GetString() == "Zablokowany").ShouldBeTrue();
        (await api.StatusOfAsync(HttpMethod.Post, Wpisy, owner, Sprzedaz("2026-06-10", "FV 9/2026", 5m))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await KodBleduAsync(api, owner, Zlecenie(1, 2026), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_juz_zlozony");
        (await KodBleduAsync2(api, owner, $"{Jpk}/{id}/oznacz-wyslany", new { numerReferencyjny = "REF-2", dataWyslania = "2027-01-10" }, HttpStatusCode.UnprocessableEntity)).ShouldBe("jpk.plik_nie_zatwierdzony");
        var korekta = await GenerujAsync(api, owner, Zlecenie(2, 2026));
        korekta.GetProperty("plik").GetProperty("celZlozenia").GetInt32().ShouldBe(2);
        (await api.GetJsonAsync($"{Jpk}/{id}", owner)).GetProperty("status").GetString().ShouldBe("Wyslany");
    }

    private static async Task<string> KodBleduAsync2(AuthApi api, string token, string sciezka, object? body, HttpStatusCode status)
    {
        using var response = await api.PostAsync(sciezka, body, token);
        return (await JsonAsync(response, status)).GetProperty("code").GetString()!;
    }

    [Fact]
    public async Task Korekta_bez_wczesniejszego_zlozenia_jest_odrzucona()
    {
        var (api, _, owner, _, _, _, _) = await SetupAsync();
        await ZapiszAsync(api, owner, Sprzedaz("2026-03-05", "FV 1/2026", 100m));
        for (var m = 1; m <= 12; m++)
        {
            (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/kpir/okresy/2026/{m}/zamknij", owner)).ShouldBe(HttpStatusCode.OK);
        }

        (await KodBleduAsync(api, owner, Zlecenie(2, 2026), HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_brak_zlozenia");
        var zamkniety = await GenerujAsync(api, owner, Zlecenie(1, 2026));
        zamkniety.GetProperty("ostrzezenia").GetArrayLength().ShouldBeGreaterThan(0); // brak spisu początkowego i końcowego → P_1, P_2 = 0

        // Po ponownym otwarciu miesiąca nie wolno zatwierdzić pliku z zamkniętej księgi.
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/okresy/2026/5/odblokuj", owner, new { uzasadnienie = "Korekta zapisu" })).ShouldBe(HttpStatusCode.OK);
        (await KodBleduAsync2(api, owner, $"{Jpk}/{zamkniety.GetProperty("plik").GetProperty("id").GetGuid()}/zatwierdz", null, HttpStatusCode.UnprocessableEntity)).ShouldBe("kpir.jpk_okres_otwarty");
    }

    [Fact]
    public async Task Archiwum_jest_niemutowalne_w_bazie_i_wchodzi_do_kopii_zapasowej()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var login = await api.RegisterAndLoginAsync();
        var (tenant, owner) = await api.CreateFirmAsync(login.AccessToken);
        using (var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nazwaPelna = "Jan Kowalski", nip = "5260250274" }, owner))
        {
            await JsonAsync(firma, HttpStatusCode.OK);
        }

        await ZapiszAsync(api, owner, Sprzedaz("2026-03-05", "FV 1/2026", 100m));
        var id = (await GenerujAsync(api, owner, Zlecenie(0, od: "2026-03-01", @do: "2026-03-31"))).GetProperty("plik").GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/zatwierdz", owner)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Jpk}/{id}/oznacz-wyslany", owner, new { numerReferencyjny = "REF-9", dataWyslania = "2027-01-10" })).ShouldBe(HttpStatusCode.OK);

        await using (var conn = new NpgsqlConnection(factory.OwnerConnectionString))
        {
            await conn.OpenAsync(TestContext.Current.CancellationToken);
            await using (var set = new NpgsqlCommand("SELECT set_config('app.current_tenant', @t, false)", conn))
            {
                set.Parameters.AddWithValue("t", tenant.ToString());
                await set.ExecuteScalarAsync(TestContext.Current.CancellationToken);
            }

            foreach (var sql in new[]
            {
                "UPDATE pliki_jpk SET tresc = '<x/>' WHERE id = @id",
                "UPDATE pliki_jpk SET data_do = '2026-04-30' WHERE id = @id",
                "UPDATE pliki_jpk SET status = 'Wygenerowany', wyslano_o = NULL, numer_referencyjny = NULL, data_wyslania = NULL WHERE id = @id",
                "UPDATE pliki_jpk SET numer_referencyjny = 'INNY' WHERE id = @id",
                "DELETE FROM pliki_jpk WHERE id = @id",
            })
            {
                await using var cmd = new NpgsqlCommand(sql, conn);
                cmd.Parameters.AddWithValue("id", id);
                var blad = await Should.ThrowAsync<PostgresException>(() => cmd.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
                blad.SqlState.ShouldBeOneOf("42501", "23514");
            }
        }

        using var backupResponse = await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = "bardzo-dlugie-haslo-testowe-1" }, owner);
        var backup = (await JsonAsync(backupResponse, HttpStatusCode.Accepted)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/{backup}", owner)).GetProperty("status").GetString().ShouldBe("Gotowy");
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        var archiwum = await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        var (_, oryginal, naglowek) = await PobierzXmlAsync(api, owner, id);

        var (_, docelowy) = await api.CreateFirmAsync(login.AccessToken, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("bardzo-dlugie-haslo-testowe-1"), "haslo");
        form.Add(new ByteArrayContent(archiwum), "plik", "kopia.mkbk");
        using var restore = await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy);
        restore.StatusCode.ShouldBe(HttpStatusCode.Accepted, await restore.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var restoreId = (await restore.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        (await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restoreId}", docelowy)).GetProperty("status").GetString().ShouldBe("Gotowy");

        var odtworzone = await api.GetJsonAsync(Jpk, docelowy);
        odtworzone.GetArrayLength().ShouldBe(1);
        odtworzone[0].GetProperty("status").GetString().ShouldBe("Wyslany");
        odtworzone[0].GetProperty("sha256").GetString().ShouldBe(naglowek);
        var (_, odtworzonyXml, _) = await PobierzXmlAsync(api, docelowy, odtworzone[0].GetProperty("id").GetGuid());
        odtworzonyXml.ShouldBe(oryginal);
    }
}
