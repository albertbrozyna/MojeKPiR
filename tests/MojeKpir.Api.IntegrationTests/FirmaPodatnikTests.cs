using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class FirmaPodatnikTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Trasa = "/api/v1/firma/podatnik";
    private static readonly XNamespace Ns = "http://jpk.mf.gov.pl/wzor/2024/10/30/10302/";

    private static readonly object Dane = new { imie = "Jan", nazwisko = "Kowalski", dataUrodzenia = "1980-05-10", kodUrzedu = "1471" };

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync(bool zProfilem = true)
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 1, 10, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        if (zProfilem)
        {
            (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/firma", token, new { nazwaPelna = "Jan Kowalski", nip = "5260250274" })).ShouldBe(HttpStatusCode.OK);
        }

        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = (await api.RegisterAndLoginAsync()).AccessToken;
        var (_, otherToken) = await api.CreateFirmAsync(other);
        return (api, token, viewer.AccessToken, otherToken);
    }

    [Fact]
    public async Task Authz_brak_tokena_zla_rola_i_obca_firma()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var bezFirmy = (await api.RegisterAndLoginAsync()).AccessToken;

        (await api.StatusOfAsync(HttpMethod.Get, Trasa, string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Put, Trasa, string.Empty, Dane)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, Trasa, bezFirmy)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, Trasa, viewer, Dane)).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Put, Trasa, owner, Dane)).ShouldBe(HttpStatusCode.OK);

        (await api.StatusOfAsync(HttpMethod.Get, Trasa, viewer)).ShouldBe(HttpStatusCode.OK);
        var obca = await api.GetJsonAsync(Trasa, other);
        obca.GetProperty("kompletne").GetBoolean().ShouldBeFalse();
        obca.GetProperty("nazwisko").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Walidacja_i_brak_profilu()
    {
        var (api, owner, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Put, Trasa, owner, new { imie = "", nazwisko = "K", dataUrodzenia = "1980-05-10", kodUrzedu = "1471" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, Trasa, owner, new { imie = "J", nazwisko = "K", dataUrodzenia = "1800-05-10", kodUrzedu = "1471" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, Trasa, owner, new { imie = "J", nazwisko = "K", dataUrodzenia = "1980-05-10", kodUrzedu = "14A1" })).ShouldBe(HttpStatusCode.BadRequest);

        var (api2, owner2, _, _) = await SetupAsync(zProfilem: false);
        (await api2.StatusOfAsync(HttpMethod.Put, Trasa, owner2, Dane)).ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Happy_path_zapis_odczyt_i_jpk_z_profilu_oraz_metoda_kasowa()
    {
        var (api, owner, _, _) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Put, Trasa, owner, Dane)).ShouldBe(HttpStatusCode.OK);
        var odczyt = await api.GetJsonAsync(Trasa, owner);
        odczyt.GetProperty("imie").GetString().ShouldBe("Jan");
        odczyt.GetProperty("kodUrzedu").GetString().ShouldBe("1471");
        odczyt.GetProperty("kompletne").GetBoolean().ShouldBeTrue();

        using var wpis = await api.PostAsync(
            "/api/v1/kpir/wpisy",
            new
            {
                dataZdarzenia = "2026-03-05",
                zbiorczy = false,
                teksty = new Dictionary<string, string> { ["numer_dowodu"] = "FV 1/2026", ["kontrahent_nazwa"] = "Klient SA", ["kontrahent_adres"] = "ul. Prosta 5, Warszawa", ["opis_zdarzenia"] = "Sprzedaż usług" },
                kwoty = new Dictionary<string, string> { ["przychod_sprzedaz"] = "100" },
            },
            owner);
        wpis.StatusCode.ShouldBe(HttpStatusCode.Created);
        var wpisId = JsonDocument.Parse(await wpis.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("id").GetGuid();
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/kpir/wpisy/zaksieguj", owner, new { ids = new[] { wpisId } })).ShouldBe(HttpStatusCode.OK);

        async Task<XDocument> GenerujAsync()
        {
            using var response = await api.PostAsync("/api/v1/kpir/jpk/pkpir", new { celZlozenia = 0, dataOd = "2026-03-01", dataDo = "2026-03-31" }, owner);
            var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            response.StatusCode.ShouldBe(HttpStatusCode.Created, body);
            var id = JsonDocument.Parse(body).RootElement.GetProperty("plik").GetProperty("id").GetGuid();
            using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kpir/jpk/{id}/plik", null, owner);
            return XDocument.Parse(await plik.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        }

        var bez = await GenerujAsync();
        bez.Descendants().Single(e => e.Name.LocalName == "Nazwisko").Value.ShouldBe("Kowalski");
        bez.Descendants(Ns + "Kasowy_PIT").ShouldBeEmpty();

        (await api.StatusOfAsync(HttpMethod.Put, "/api/v1/kpir/metoda-kasowa/2026", owner, new { przychodPoprzedniegoRoku = "1", kontynuacja = true })).ShouldBe(HttpStatusCode.OK);
        var z = await GenerujAsync();
        z.Descendants(Ns + "Kasowy_PIT").Single().Value.ShouldBe("1");
    }

    [Fact]
    public async Task Jpk_bez_danych_podatnika_zwraca_blad_z_kodem()
    {
        var (api, owner, _, _) = await SetupAsync();
        using var response = await api.PostAsync("/api/v1/kpir/jpk/pkpir", new { celZlozenia = 0, dataOd = "2026-03-01", dataDo = "2026-03-31" }, owner);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("code").GetString().ShouldBe("kpir.jpk_podatnik");
    }
}
