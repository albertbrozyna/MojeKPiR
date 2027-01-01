using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 10a-4 (ADR-114): stan otwarcia środka trwałego oraz import i eksport kart przez wymianę danych.</summary>
public sealed class ImportSrodkowTrwalychTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Srodki = "/api/v1/srodki-trwale";
    private const string Wymiana = "/api/v1/wymiana";

    private const string Csv = """
        Numer;Nazwa;KST;Data zakupu;Wartość;Metoda amortyzacji;Stawka;Umorzenie na dzień;Umorzenie;Odpisy w roku
        ST/1;Dostawczy;742;2024-01-10;60000,00;liniowa;20%;2026-10;33000,00;10000,00
        ST/2;Serwer;487;2026-10-05;12000,00;Liniowa;30;;;
        """;

    private static object Karta(string? koniec = "2026-10-31", string? umorzenie = "33000.00", string numer = "ST/9") => new
    {
        rodzaj = "SrodekTrwaly", numerInwentarzowy = numer, nazwa = "Dostawczy", symbolKst = "742", dataNabycia = "2024-01-10", dataPrzyjecia = "2024-01-10", dataWprowadzenia = "2024-01-10",
        wartoscPoczatkowa = "60000.00", metoda = "liniowa", stawkaWykazuProc = "20", otwarcieDo = koniec, otwarcieUmorzenie = umorzenie, otwarcieWTymRoku = umorzenie is null ? null : "10000.00",
    };

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private async Task<(AuthApi Api, string Owner, string Viewer)> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var konto = await api.RegisterAndLoginAsync();
        var (tenantId, owner) = await api.CreateFirmAsync(konto.AccessToken);
        return (api, owner, (await api.AddMemberAsync(factory, owner, tenantId, "Viewer")).AccessToken);
    }

    private static async Task<JsonElement> PlikAsync(AuthApi api, string token, string krok, string tresc, HttpStatusCode oczekiwany, string? mapowanie = null, string? tryb = null, byte[]? bajty = null)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (k, v) in new Dictionary<string, string?> { ["encja"] = "srodki-trwale", ["mapowanie"] = mapowanie, ["tryb"] = tryb })
        {
            if (v is not null)
            {
                form.Add(new StringContent(v), k);
            }
        }

        form.Add(new ByteArrayContent(bajty ?? Encoding.UTF8.GetBytes(tresc)), "plik", "srodki.csv");
        return await BodyAsync(await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Wymiana}/{krok}", form, token), oczekiwany);
    }

    private static async Task<JsonElement> KartaAsync(AuthApi api, string token, string numer)
    {
        var id = (await api.GetJsonAsync(Srodki, token)).EnumerateArray().Single(s => s.GetProperty("numerInwentarzowy").GetString() == numer).GetProperty("id").GetGuid();
        return (await api.GetJsonAsync($"{Srodki}/{id}", token)).GetProperty("data");
    }

    [Fact]
    public async Task Srodek_sprzed_programu_amortyzuje_sie_dalej()
    {
        var (api, owner, _) = await SetupAsync();
        await BodyAsync(await api.PostAsync(Srodki, Karta(koniec: "2026-12-01"), owner), HttpStatusCode.BadRequest);
        var karta = await BodyAsync(await api.PostAsync(Srodki, Karta(), owner), HttpStatusCode.Created);
        (Dec(karta, "umorzenie"), karta.GetProperty("plan")[0].GetProperty("miesiac").GetInt32()).ShouldBe((33_000m, 11));
        var odpis = await BodyAsync(await api.PostAsync($"{Srodki}/odpisy", new { rok = 2026, miesiac = 11 }, owner), HttpStatusCode.OK);
        Dec(odpis, "suma").ShouldBe(1000m);

        var raport = await BodyAsync(await api.PostAsync("/api/v1/raporty/srodki-trwale.ewidencja/wykonaj", new { parametry = new Dictionary<string, string> { ["rok"] = "2026" } }, owner), HttpStatusCode.OK);
        raport.GetRawText().ShouldContain("11000");
        raport.GetRawText().ShouldContain("34000");
    }

    [Fact]
    public async Task Import_dodaje_karty_eksport_przenosi_je_do_innej_firmy()
    {
        var (api, owner, viewer) = await SetupAsync();
        var mapowanie = (await PlikAsync(api, owner, "import/rozpoznaj", Csv, HttpStatusCode.OK)).GetProperty("sugerowaneMapowanie").GetRawText();
        var podglad = await PlikAsync(api, owner, "import/podglad", Csv, HttpStatusCode.OK, mapowanie);
        podglad.GetProperty("nowe").GetInt32().ShouldBe(2, podglad.GetRawText());
        (await api.GetJsonAsync(Srodki, owner)).GetArrayLength().ShouldBe(0);
        await PlikAsync(api, viewer, "import", Csv, HttpStatusCode.Forbidden, mapowanie);

        await PlikAsync(api, owner, "import", Csv, HttpStatusCode.Created, mapowanie);
        var karta = await KartaAsync(api, owner, "ST/1");
        (Dec(karta, "umorzenie"), karta.GetProperty("otwarcieDo").GetString()).ShouldBe((33_000m, "2026-10-01"));
        await BodyAsync(await api.PostAsync($"{Srodki}/odpisy", new { rok = 2026, miesiac = 11 }, owner), HttpStatusCode.OK);

        using var r = await api.PostAsync($"{Wymiana}/eksport", new { encja = "srodki-trwale", format = "csv" }, owner);
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        var plik = await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        var (_, nowa) = await api.CreateFirmAsync(owner, "Druga firma");
        var mapa = (await PlikAsync(api, nowa, "import/rozpoznaj", string.Empty, HttpStatusCode.OK, bajty: plik)).GetProperty("sugerowaneMapowanie").GetRawText();
        await PlikAsync(api, nowa, "import", string.Empty, HttpStatusCode.Created, mapa, bajty: plik);
        foreach (var numer in new[] { "ST/1", "ST/2" })
        {
            var (stara, przeniesiona) = (await KartaAsync(api, owner, numer), await KartaAsync(api, nowa, numer));
            Dec(przeniesiona, "umorzenie").ShouldBe(Dec(stara, "umorzenie"));
            string Dalej(JsonElement k) => string.Join(';', k.GetProperty("plan").EnumerateArray().Where(p => !p.GetProperty("zaksiegowano").GetBoolean()).Select(p => p.GetProperty("kwota").GetString()));
            Dalej(przeniesiona).ShouldBe(Dalej(stara));
        }
    }

    [Fact]
    public async Task Import_zglasza_bledy_i_aktualizuje_tylko_karty_bez_odpisow()
    {
        var (api, owner, _) = await SetupAsync();
        const string bledny = "numerInwentarzowy;nazwa;symbolKst;dataNabycia;wartoscPoczatkowa;metoda;stawkaWykazuProc\nA;Serwer;487;31/12/2025;abc;magiczna;30\nB;Serwer;487;2026-10-05;100;liniowa;77\n";
        var bledy = (await PlikAsync(api, owner, "import/podglad", bledny, HttpStatusCode.OK)).GetProperty("bledy").EnumerateArray().Select(b => b.GetProperty("pole").GetString()).ToList();
        bledy.Order(StringComparer.Ordinal).ShouldBe(["dataNabycia", "metoda", "stawkaWykazuProc", "wartoscPoczatkowa"]);

        await BodyAsync(await api.PostAsync(Srodki, Karta(), owner), HttpStatusCode.Created);
        const string zmiana = "numerInwentarzowy;nazwa;symbolKst;dataNabycia;wartoscPoczatkowa;metoda\nST/9;Nowa nazwa;742;2024-01-10;60000;liniowa\n";
        await PlikAsync(api, owner, "import", zmiana, HttpStatusCode.Created, tryb: "aktualizuj");
        var karta = await KartaAsync(api, owner, "ST/9");
        (karta.GetProperty("nazwa").GetString(), Dec(karta, "umorzenie")).ShouldBe(("Nowa nazwa", 33_000m));

        await BodyAsync(await api.PostAsync($"{Srodki}/odpisy", new { rok = 2026, miesiac = 11 }, owner), HttpStatusCode.OK);
        var po = await PlikAsync(api, owner, "import/podglad", zmiana, HttpStatusCode.OK, tryb: "aktualizuj");
        po.GetProperty("bledy")[0].GetProperty("kod").GetString().ShouldBe("st.po_pierwszym_odpisie");
    }
}
