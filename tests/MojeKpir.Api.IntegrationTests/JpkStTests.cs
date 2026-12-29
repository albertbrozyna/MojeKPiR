using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 10c: JPK_ST z ewidencji środków trwałych — uprawnienia, okres, złożenie i korekta oraz dane opisowe karty (ADR-096).</summary>
public sealed class JpkStTests : IClassFixture<ApiFactory>
{
    private const string Jpk = "/api/v1/jpk/st";
    private const string Metadane = "/api/v1/jpk/st/metadane-generowania";
    private const string Pliki = "/api/v1/kpir/jpk";
    private const string Srodki = "/api/v1/srodki-trwale";
    private static readonly XNamespace Ns = "http://jpk.mf.gov.pl/wzor/2024/11/26/11262/";
    private readonly ApiFactory _factory;

    public JpkStTests(ApiFactory factory)
    {
        _factory = factory;
        _factory.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero));
    }

    private static object Zlecenie(int cel, int? rok = 2026, string? od = null, string? @do = null) => new
    {
        celZlozenia = cel, rok, dataOd = od, dataDo = @do,
        podatnik = new { imiePierwsze = "Jan", nazwisko = "Kowalski", dataUrodzenia = "1980-05-10", kodUrzedu = "1471", kasowyPit = false },
    };

    private static object Karta(string numer = "ST/1") => new
    {
        rodzaj = "SrodekTrwaly", numerInwentarzowy = numer, nazwa = "Laptop", symbolKst = "487", dataNabycia = "2026-03-01", dataPrzyjecia = "2026-03-10", dataWprowadzenia = "2026-03-15",
        wartoscPoczatkowa = "4000.00", dowodNabycia = "FV 1/2026", metoda = "jednorazowa_niskocenna",
    };

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync(bool zNip = true)
    {
        var api = new AuthApi(_factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        if (zNip)
        {
            using var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nazwaPelna = "Jan Kowalski", nip = "5260250274" }, token);
            await JsonAsync(firma, HttpStatusCode.OK);
        }

        var viewer = await api.AddMemberAsync(_factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        return (api, token, viewer.AccessToken, otherToken);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        response.StatusCode.ShouldBe(expected, body);
        return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task<JsonElement> WyslijAsync(AuthApi api, HttpMethod metoda, string sciezka, object? body, string token, HttpStatusCode status)
    {
        using var response = await api.SendAsync(metoda, sciezka, body, token);
        return await JsonAsync(response, status);
    }

    private static async Task<Guid> PrzyjmijAsync(AuthApi api, string token, string numer = "ST/1") =>
        (await WyslijAsync(api, HttpMethod.Post, Srodki, Karta(numer), token, HttpStatusCode.Created)).GetProperty("id").GetGuid();

    private static Task<JsonElement> GenerujAsync(AuthApi api, string token, object zlecenie, HttpStatusCode status = HttpStatusCode.Created) =>
        WyslijAsync(api, HttpMethod.Post, Jpk, zlecenie, token, status);

    private static async Task<XElement> WierszAsync(AuthApi api, string token, JsonElement wynik)
    {
        using var plik = await api.SendAsync(HttpMethod.Get, $"{Pliki}/{wynik.GetProperty("plik").GetProperty("id").GetGuid()}/plik", null, token);
        plik.StatusCode.ShouldBe(HttpStatusCode.OK);
        return XDocument.Parse(await plik.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Descendants(Ns + "Wiersz").Single();
    }

    [Fact]
    public async Task Autoryzacja_i_izolacja_firm()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var id = await PrzyjmijAsync(api, owner);
        var dane = new { sposobNabycia = "FakturaVat" };

        (await api.StatusOfAsync(HttpMethod.Post, Jpk, string.Empty, Zlecenie(0))).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, Metadane, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Srodki}/{id}/dane-ewidencji", string.Empty, dane)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Post, Jpk, viewer, Zlecenie(0))).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Get, Metadane, viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Srodki}/{id}/dane-ewidencji", viewer, dane)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, $"{Srodki}/{id}/dane-ewidencji", other, dane)).ShouldBe(HttpStatusCode.NotFound);

        // Obca firma ma własną (pustą) ewidencję i nie widzi cudzego środka.
        await WyslijAsync(api, HttpMethod.Put, "/api/v1/firma", new { nazwaPelna = "Inna", nip = "5261040828" }, other, HttpStatusCode.OK);
        (await GenerujAsync(api, other, Zlecenie(0), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.jpk_pusta_ewidencja");
        var plik = (await GenerujAsync(api, owner, Zlecenie(0))).GetProperty("plik").GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Get, $"{Pliki}/{plik}/plik", other)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Walidacja_zlecenia_i_danych()
    {
        var (api, owner, _, _) = await SetupAsync(zNip: false);
        var id = await PrzyjmijAsync(api, owner);
        foreach (var zle in new[] { Zlecenie(5), Zlecenie(1, null, "2026-01-01", "2026-12-31"), Zlecenie(0, null, "2025-12-01", "2026-01-31"), Zlecenie(0, null), Zlecenie(0, 2026, "2026-01-01", "2026-01-31") })
        {
            await GenerujAsync(api, owner, zle, HttpStatusCode.BadRequest);
        }

        (await GenerujAsync(api, owner, Zlecenie(0), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.jpk_brak_nip");
        (await GenerujAsync(api, owner, Zlecenie(1, 2027), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.jpk_rok_trwa");
        (await GenerujAsync(api, owner, Zlecenie(2), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.jpk_brak_zlozenia");

        var sciezka = $"{Srodki}/{id}/dane-ewidencji";
        await WyslijAsync(api, HttpMethod.Put, sciezka, new { sposobNabycia = 99 }, owner, HttpStatusCode.BadRequest);
        await WyslijAsync(api, HttpMethod.Put, sciezka, new { przyczyna = "Kradziez" }, owner, HttpStatusCode.BadRequest);
        await WyslijAsync(api, HttpMethod.Post, $"{Srodki}/{id}/likwidacja", new { data = "2026-06-01", opis = "x", przyczyna = "Sprzedaz" }, owner, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Zlozenie_po_uzupelnieniu_danych_a_potem_tylko_korekta()
    {
        var (api, owner, _, _) = await SetupAsync();
        var id = await PrzyjmijAsync(api, owner);

        // Bez naliczenia i sposobu nabycia plik powstaje, ale z ostrzeżeniami.
        var pierwszy = await GenerujAsync(api, owner, Zlecenie(0, null, "2026-01-01", "2026-06-30"));
        pierwszy.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()!).ShouldContain(o => o.Contains("ST/1", StringComparison.Ordinal) && o.Contains("odpisy", StringComparison.Ordinal));
        (await WierszAsync(api, owner, pierwszy)).Element(Ns + "G_6")!.Value.ShouldBe("I");

        await WyslijAsync(api, HttpMethod.Post, $"{Srodki}/odpisy", new { rok = 2026, miesiac = 3 }, owner, HttpStatusCode.OK);
        await WyslijAsync(api, HttpMethod.Post, $"{Srodki}/{id}/likwidacja", new { data = "2026-11-05", opis = "Protokół 1", przyczyna = "Kradziez" }, owner, HttpStatusCode.OK);
        var karta = await WyslijAsync(api, HttpMethod.Put, $"{Srodki}/{id}/dane-ewidencji", new { sposobNabycia = "FakturaVat", przyczyna = "Kradziez" }, owner, HttpStatusCode.OK);
        (karta.GetProperty("sposobNabycia").GetString(), karta.GetProperty("przyczynaWykreslenia").GetString()).ShouldBe(("FakturaVat", "Kradziez"));

        var roczny = await GenerujAsync(api, owner, Zlecenie(1));
        roczny.GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()!).ShouldHaveSingleItem().ShouldContain("Dz.U. 2026 poz. 1695");
        roczny.GetProperty("plik").GetProperty("kodSystemowy").GetString().ShouldBe("JPK_ST (1)");
        var w = await WierszAsync(api, owner, roczny);
        string? P(string pole) => w.Element(Ns + pole)?.Value;
        (P("G_6"), P("G_9"), P("G_14"), P("G_18"), P("G_19"), P("G_20")).ShouldBe(("F", "J", "4000.00", "2026-11-05", "K", "Protokół 1"));

        // Wspólne operacje na pliku: walidacja, zatwierdzenie i oznaczenie wysłania; potem możliwa tylko korekta.
        var plik = $"{Pliki}/{roczny.GetProperty("plik").GetProperty("id").GetGuid()}";
        (await api.GetJsonAsync($"{plik}/walidacja", owner)).GetProperty("poprawny").GetBoolean().ShouldBeTrue();
        await WyslijAsync(api, HttpMethod.Post, $"{plik}/zatwierdz", null, owner, HttpStatusCode.OK);
        await WyslijAsync(api, HttpMethod.Post, $"{plik}/oznacz-wyslany", new { dataWyslania = "2027-01-10", numerReferencyjny = "ref-1" }, owner, HttpStatusCode.OK);
        (await GenerujAsync(api, owner, Zlecenie(1), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("st.jpk_juz_zlozony");
        (await GenerujAsync(api, owner, Zlecenie(2))).GetProperty("plik").GetProperty("celZlozenia").GetInt32().ShouldBe(2);
    }

    [Fact]
    public async Task Metadane_formularzy_maja_uklady_i_etykiety()
    {
        var (api, owner, _, _) = await SetupAsync();

        var generowanie = await api.GetJsonAsync(Metadane, owner);
        generowanie.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("celZlozenia");
        var karta = await api.GetJsonAsync($"{Srodki}/metadane", owner);
        karta.GetProperty("polaDanychEwidencji").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldBe(["sposobNabycia", "przyczyna", "numerKsef"]);
        karta.GetProperty("polaDanychEwidencji")[0].GetProperty("label").GetString().ShouldBe("Sposób nabycia");
        karta.GetProperty("polaZbycia").EnumerateArray().Select(p => p.GetProperty("name").GetString()).ShouldContain("przyczyna");
    }
}
