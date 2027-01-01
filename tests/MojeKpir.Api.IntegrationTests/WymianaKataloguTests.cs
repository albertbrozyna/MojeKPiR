using System.Net;
using System.Text;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 13c-2: import i eksport katalogu towarów i usług przez wymianę danych.</summary>
public sealed class WymianaKataloguTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Katalog = "/api/v1/katalog";
    private const string Wymiana = "/api/v1/wymiana";

    private static readonly string[] Porownywane = ["kod", "nazwa", "rodzaj", "jednostka", "cenaNetto", "waluta", "stawkaVat", "kodGtu"];

    private const string Csv = """
        Symbol;Nazwa towaru;Typ;J.m.;Cena;VAT;GTU
        lap-1;Laptop;towar;szt.;3500,50;23%;
        DOR-1;Doradztwo;usługa;godzina;200,00;23,00;GTU_12
        LEK-1;Szkolenie;Usluga;usł.;150;zw;
        """;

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
        var (tenantId, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        return (api, owner, (await api.AddMemberAsync(factory, owner, tenantId, "Viewer")).AccessToken);
    }

    private static async Task<JsonElement> PlikAsync(AuthApi api, string token, string krok, byte[] plik, HttpStatusCode oczekiwany, string? mapowanie = null, string? tryb = null)
    {
        using var form = new MultipartFormDataContent();
        foreach (var (k, v) in new Dictionary<string, string?> { ["encja"] = "katalog", ["mapowanie"] = mapowanie, ["tryb"] = tryb })
        {
            if (v is not null)
            {
                form.Add(new StringContent(v), k);
            }
        }

        form.Add(new ByteArrayContent(plik), "plik", "katalog.csv");
        return await BodyAsync(await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, $"{Wymiana}/{krok}", form, token), oczekiwany);
    }

    private static Task<JsonElement> PlikAsync(AuthApi api, string token, string krok, string tresc, HttpStatusCode oczekiwany, string? mapowanie = null, string? tryb = null) =>
        PlikAsync(api, token, krok, Encoding.UTF8.GetBytes(tresc), oczekiwany, mapowanie, tryb);

    private static async Task<List<string>> PozycjeAsync(AuthApi api, string token) =>
        [.. (await api.GetJsonAsync($"{Katalog}?sort=kod", token)).GetProperty("items").EnumerateArray().Select(p => string.Join('|', Porownywane
            .Select(k => p.TryGetProperty(k, out var w) ? w.ToString() : string.Empty)))];

    [Fact]
    public async Task Import_rozpoznaje_zapisy_innych_programow_a_eksport_przenosi_katalog_do_innej_firmy()
    {
        var (api, owner, viewer) = await SetupAsync();
        var mapowanie = (await PlikAsync(api, owner, "import/rozpoznaj", Csv, HttpStatusCode.OK)).GetProperty("sugerowaneMapowanie").GetRawText();
        var podglad = await PlikAsync(api, owner, "import/podglad", Csv, HttpStatusCode.OK, mapowanie);
        podglad.GetProperty("nowe").GetInt32().ShouldBe(3, podglad.GetRawText());
        (await PozycjeAsync(api, owner)).ShouldBeEmpty();
        await PlikAsync(api, viewer, "import", Csv, HttpStatusCode.Forbidden, mapowanie);

        await PlikAsync(api, owner, "import", Csv, HttpStatusCode.Created, mapowanie);
        var katalog = await PozycjeAsync(api, owner);
        katalog.Count.ShouldBe(3);
        katalog[0].ShouldStartWith("DOR-1|Doradztwo|Usluga|godz|200");
        katalog[0].ShouldEndWith("|PLN|23|GTU_12");
        katalog[1].ShouldStartWith("LAP-1|Laptop|Towar|szt|3500.5");
        katalog[2].ShouldEndWith("|PLN|zw|");

        using var r = await api.PostAsync($"{Wymiana}/eksport", new { encja = "katalog", format = "csv" }, owner);
        r.StatusCode.ShouldBe(HttpStatusCode.OK);
        var plik = await r.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        var (_, nowa) = await api.CreateFirmAsync(owner, "Druga firma");
        var mapa = (await PlikAsync(api, nowa, "import/rozpoznaj", plik, HttpStatusCode.OK)).GetProperty("sugerowaneMapowanie").GetRawText();
        await PlikAsync(api, nowa, "import", plik, HttpStatusCode.Created, mapa);
        (await PozycjeAsync(api, nowa)).ShouldBe(katalog);
    }

    [Fact]
    public async Task Import_zglasza_bledy_aktualizuje_bez_kasowania_i_omija_zarchiwizowane()
    {
        var (api, owner, _) = await SetupAsync();
        const string bledny = "kod;nazwa;rodzaj;jednostka;cenaNetto;stawkaVat;kodGtu\nA;Pierwsza;rzecz;szt;abc;23;\nB;Druga;towar;wiadro;1;23;\nC;Trzecia;towar;szt;1;99;\nD;Czwarta;towar;szt;1;23;GTU_99\nE;Piąta;;szt;1;23;\n";
        (await PlikAsync(api, owner, "import/podglad", bledny, HttpStatusCode.OK)).GetProperty("bledy").EnumerateArray().Select(b => b.GetProperty("pole").GetString())
            .ShouldBe(["rodzaj", "cenaNetto", "jednostka", "stawkaVat", "kodGtu", "rodzaj"], ignoreOrder: true);

        await PlikAsync(api, owner, "import", "kod;nazwa;rodzaj;jednostka;cenaNetto;stawkaVat;kodGtu\nX;Stara;usluga;godz;100;23;GTU_12\n", HttpStatusCode.Created);
        const string zmiana = "kod;cenaNetto\nx;120\n";
        (await PlikAsync(api, owner, "import/podglad", zmiana, HttpStatusCode.OK, tryb: "pomin")).GetProperty("duplikatyWBazie").GetInt32().ShouldBe(1);
        await PlikAsync(api, owner, "import", zmiana, HttpStatusCode.Created, tryb: "aktualizuj");
        var po = (await PozycjeAsync(api, owner)).ShouldHaveSingleItem();
        po.ShouldStartWith("X|Stara|Usluga|godz|120");
        po.ShouldEndWith("|PLN|23|GTU_12");

        var id = (await api.GetJsonAsync(Katalog, owner)).GetProperty("items")[0].GetProperty("id").GetGuid();
        (await api.PostAsync($"{Katalog}/{id}/archiwizuj", null, owner)).IsSuccessStatusCode.ShouldBeTrue();
        (await PlikAsync(api, owner, "import/podglad", zmiana, HttpStatusCode.OK, tryb: "aktualizuj")).GetProperty("bledy")[0].GetProperty("kod").GetString().ShouldBe("katalog.zarchiwizowana");
    }
}
