using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 07a-1f: metadane UI i układy roku podatkowego księgi (formularz zamknięcia, wynik dochodu) oraz etykiety wartości kolumn enum.</summary>
public sealed class KpirRokMetadataTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Zamkniecie = "/api/v1/kpir/rok/metadane-zamkniecia";
    private const string Dochod = "/api/v1/kpir/rok/metadane-dochodu";
    private const string Uklady = "/api/v1/uklady";

    private static readonly string[] Adresy = [Zamkniecie, Dochod];

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, string BezFirmy)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        var bezFirmy = await api.RegisterAndLoginAsync();
        return (api, token, viewer.AccessToken, otherToken, bezFirmy.AccessToken);
    }

    private static Dictionary<string, JsonElement> WgNazwy(JsonElement tablica) =>
        tablica.EnumerateArray().ToDictionary(p => p.GetProperty("name").GetString()!);

    [Fact]
    public async Task Authz_brak_tokena_brak_firmy_i_odczyt_dla_podgladu()
    {
        var (api, owner, viewer, _, bezFirmy) = await SetupAsync();
        foreach (var adres in Adresy)
        {
            (await api.StatusOfAsync(HttpMethod.Get, adres, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized, adres);
            (await api.StatusOfAsync(HttpMethod.Get, adres, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden, adres);
            (await api.StatusOfAsync(HttpMethod.Get, adres, viewer)).ShouldBe(HttpStatusCode.OK, adres);
            (await api.StatusOfAsync(HttpMethod.Get, adres, owner)).ShouldBe(HttpStatusCode.OK, adres);
        }
    }

    [Fact]
    public async Task Formularz_zamkniecia_z_zakresami_walidatora_i_uprawnieniem_zamkniecia()
    {
        var (api, owner, viewer, _, _) = await SetupAsync();
        var pola = WgNazwy((await api.GetJsonAsync(Zamkniecie, owner)).GetProperty("pola"));
        pola.Keys.ShouldBe(["rok", "wynagrodzeniaWNaturze", "bezSpisu"]);
        pola["rok"].GetProperty("required").GetBoolean().ShouldBeTrue();
        pola["rok"].GetProperty("min").GetString().ShouldBe("2000");
        pola["bezSpisu"].GetProperty("label").GetString().ShouldBe("Zamknij bez spisu z natury");
        pola.Values.All(p => p.GetProperty("editable").GetBoolean()).ShouldBeTrue();

        // Podgląd: obliczenie dochodu dozwolone (kpir.odczyt), zamknięcie nie — pole „bez spisu” nieedytowalne.
        var podglad = WgNazwy((await api.GetJsonAsync(Zamkniecie, viewer)).GetProperty("pola"));
        podglad["rok"].GetProperty("editable").GetBoolean().ShouldBeTrue();
        podglad["bezSpisu"].GetProperty("editable").GetBoolean().ShouldBeFalse();
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/dochod?rok=2026", viewer)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Walidacja_parametrow_roku_zgodna_z_metadanymi()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/dochod?rok=1999", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/kpir/dochod?rok=2026&wynagrodzeniaWNaturze=-1", owner)).ShouldBe(HttpStatusCode.BadRequest);
        using var zly = await api.PostAsync("/api/v1/kpir/lata/2201/zamknij", new { bezSpisu = true }, owner);
        zly.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Wynik_dochodu_tylko_do_odczytu_odpowiada_polom_dto()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var pola = WgNazwy((await api.GetJsonAsync(Dochod, owner)).GetProperty("pola"));
        pola.Values.All(p => !p.GetProperty("editable").GetBoolean()).ShouldBeTrue();
        pola["dochod"].GetProperty("label").GetString().ShouldBe("Dochód");

        var dochod = await api.GetJsonAsync("/api/v1/kpir/dochod?rok=2026", owner);
        foreach (var nazwa in pola.Keys)
        {
            var sciezka = nazwa.Split('.');
            var w = dochod;
            foreach (var s in sciezka)
            {
                w.TryGetProperty(s, out w).ShouldBeTrue(nazwa);
            }
        }
    }

    [Fact]
    public async Task Kolumny_enum_maja_tlumaczone_etykiety_wartosci()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        var jpk = WgNazwy((await api.GetJsonAsync("/api/v1/kpir/jpk/metadane-listy", owner)).GetProperty("columns"));
        jpk["status"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("value").GetString())
            .ShouldBe(["Wygenerowany", "Zatwierdzony", "Wyslany", "Zastapiony"]);
        jpk["celZlozenia"].GetProperty("options").EnumerateArray().First().GetProperty("label").GetString().ShouldBe("Na żądanie organu");
        jpk["rodzaj"].GetProperty("options").ValueKind.ShouldBe(JsonValueKind.Null);

        var spisy = WgNazwy((await api.GetJsonAsync("/api/v1/kpir/spisy/metadane-listy", owner)).GetProperty("columns"));
        spisy["status"].GetProperty("options").EnumerateArray().Select(o => o.GetProperty("label").GetString()).ShouldBe(["Roboczy", "Zatwierdzony"]);
    }

    [Fact]
    public async Task Uklady_roku_sa_dostepne_stosowane_i_odizolowane_miedzy_firmami()
    {
        var (api, owner, _, other, _) = await SetupAsync();
        var klucze = (await api.GetJsonAsync($"{Uklady}/zasoby", owner)).EnumerateArray().Select(z => z.GetProperty("klucz").GetString()).ToList();
        klucze.ShouldContain("kpir.rok.zamkniecie");
        klucze.ShouldContain("kpir.rok.dochod");

        using var utworzony = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.rok.dochod", zakres = "firma", nazwa = "Bez flag spisu", aktywuj = true,
            uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "brakSpisuPoczatkowego", widoczne = false } } },
        }, owner);
        utworzony.StatusCode.ShouldBe(HttpStatusCode.Created, await utworzony.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        (await api.GetJsonAsync(Dochod, owner)).GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Object);
        (await api.GetJsonAsync(Dochod, other)).GetProperty("uklad").ValueKind.ShouldBe(JsonValueKind.Null);

        using var bezRoku = await api.PostAsync(Uklady, new
        {
            zasob = "kpir.rok.zamkniecie", zakres = "ja", nazwa = "Bez roku", aktywuj = true,
            uklad = new { wersjaSchematu = 1, pola = new object[] { new { klucz = "rok", widoczne = false } } },
        }, owner);
        bezRoku.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
