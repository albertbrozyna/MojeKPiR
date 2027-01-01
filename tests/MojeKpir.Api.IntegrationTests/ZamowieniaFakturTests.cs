using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Backup;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Zaliczki, faktura końcowa i proforma (05b-3, ADR-077): authz, łańcuch zamówienia, KPiR, korekta zaliczki, kopia zapasowa.</summary>
public sealed class ZamowieniaFakturTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Url = "/api/v1/faktury";
    private const string Haslo = "bardzo-dlugie-haslo-testowe-1";
    private static readonly string[] Typy = ["FV", "FVK", "FZAL", "FROZ", "PRO"];

    private static decimal Dec(JsonElement e, string pole) => decimal.Parse(e.GetProperty(pole).GetString()!, CultureInfo.InvariantCulture);

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static object Dane(Guid kontrahent, string? kwota = null, string? przyczyna = null, string dataSprzedazy = "2026-12-15", string cena = "1000") => new
    {
        dataWystawienia = "2026-12-20", dataSprzedazy, kontrahentId = kontrahent, kwotaZaliczki = kwota, przyczynaKorektyKod = przyczyna,
        pozycje = new[] { new { nazwa = "Usługa", jednostka = "szt.", ilosc = "1", cenaJednostkowa = cena, stawkaVat = "23" } },
    };

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static async Task KodAsync(HttpResponseMessage r, HttpStatusCode expected, string kod) =>
        (await BodyAsync(r, expected)).GetProperty("code").GetString().ShouldBe(kod);

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other, Guid Kontrahent)> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        var other = await api.RegisterAndLoginAsync();
        var (_, otherToken) = await api.CreateFirmAsync(other.AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, token), HttpStatusCode.OK);
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, token), HttpStatusCode.Created));
        foreach (var typ in Typy)
        {
            var typyDokumentow = new[] { typ };
            await BodyAsync(await api.PostAsync("/api/v1/serie-numeracji", new { kod = typ, nazwa = typ, typyDokumentow, wzorzec = typ + "/{NR}/{RRRR}", reset = "roczny" }, token), HttpStatusCode.Created);
        }

        return (api, token, viewer.AccessToken, otherToken, kontrahent);
    }

    private static async Task<JsonElement> WystawAsync(AuthApi api, string token, Guid id) =>
        await BodyAsync(await api.PostAsync($"{Url}/{id}/wystaw", null, token), HttpStatusCode.OK);

    private static async Task<Guid> ZaliczkaAsync(AuthApi api, string token, Guid kontrahent, string kwota)
    {
        var id = Id(await BodyAsync(await api.PostAsync($"{Url}?typ=FZAL", Dane(kontrahent, kwota), token), HttpStatusCode.Created));
        await WystawAsync(api, token, id);
        return id;
    }

    [Fact]
    public async Task Authz_i_obca_firma()
    {
        var (api, owner, viewer, other, kontrahent) = await SetupAsync();
        var id = await ZaliczkaAsync(api, owner, kontrahent, "300");
        foreach (var trasa in new[] { "zaliczki", "rozliczenie", "faktura" })
        {
            (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/{trasa}", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/{trasa}", viewer)).ShouldBe(HttpStatusCode.Forbidden);
            (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{id}/{trasa}", other)).ShouldBe(HttpStatusCode.NotFound);
        }

        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/zamowienie", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/zamowienie", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/{id}/zamowienie", other)).ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Zaliczki_i_faktura_koncowa_a_do_ksiegi_trafia_tylko_cala_sprzedaz()
    {
        var (api, owner, _, _, kontrahent) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}?typ=FROZ", owner, Dane(kontrahent))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}?typ=FZAL", owner, Dane(kontrahent, "1230.01"))).ShouldBe(HttpStatusCode.BadRequest);
        Dec(await BodyAsync(await api.PostAsync($"{Url}/przelicz?typ=FZAL", Dane(kontrahent, "300"), owner), HttpStatusCode.OK), "vatRazem").ShouldBe(56.10m);

        var z1 = await ZaliczkaAsync(api, owner, kontrahent, "300");
        var druga = await BodyAsync(await api.PostAsync($"{Url}/{z1}/zaliczki", null, owner), HttpStatusCode.Created);
        var z2 = Id(druga);
        Dec(druga, "bruttoRazem").ShouldBe(930m);
        await KodAsync(await api.PostAsync($"{Url}/{z1}/rozliczenie", null, owner), HttpStatusCode.Conflict, "faktura.zamowienie_w_toku");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{z2}", Dane(kontrahent, "200"), owner), HttpStatusCode.OK);
        await WystawAsync(api, owner, z2);

        var szkic = await BodyAsync(await api.PostAsync($"{Url}/{z1}/rozliczenie", null, owner), HttpStatusCode.Created);
        var koncowa = Id(szkic);
        szkic.GetProperty("typDokumentu").GetString().ShouldBe("FROZ");
        szkic.GetProperty("zamowienie").GetProperty("zaliczki").EnumerateArray().Select(z => z.GetProperty("numer").GetString()).ShouldBe(["FZAL/1/2026", "FZAL/2/2026"]);

        // Korekta zaliczki po utworzeniu szkicu końcowej: wystawienie wymaga ponownego przeliczenia.
        var korekta = Id(await BodyAsync(await api.PostAsync($"{Url}/{z2}/korekty", null, owner), HttpStatusCode.Created));
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{korekta}", Dane(kontrahent, "100", "zwrot_zaplaty"), owner), HttpStatusCode.OK);
        Dec(await WystawAsync(api, owner, korekta), "bruttoRazem").ShouldBe(-100m);
        await KodAsync(await api.PostAsync($"{Url}/{koncowa}/wystaw", null, owner), HttpStatusCode.Conflict, "faktura.zaliczki_zmienione");
        Dec(await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{koncowa}", Dane(kontrahent, dataSprzedazy: "2026-12-19"), owner), HttpStatusCode.OK), "bruttoRazem").ShouldBe(830m);
        await WystawAsync(api, owner, koncowa);
        await KodAsync(await api.PostAsync($"{Url}/{z2}/zaliczki", null, owner), HttpStatusCode.UnprocessableEntity, "faktura.zamowienie_rozliczone");
        (await api.GetJsonAsync($"{Url}/{z2}/zamowienie", owner)).EnumerateArray().Select(d => d.GetProperty("rodzaj").GetString()).ShouldBe(["Zaliczkowa", "Zaliczkowa", "Koncowa"]);

        await factory.DrainOutboxAsync();
        var wpis = (await api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026&miesiac=12", owner)).GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        wpis.GetProperty("dokumentZrodlowyId").GetGuid().ShouldBe(koncowa);
        (Dec(wpis.GetProperty("kwoty"), "przychod_sprzedaz"), wpis.GetProperty("dataZdarzenia").GetString()).ShouldBe((1000m, "2026-12-19"));
    }

    [Fact]
    public async Task Metoda_kasowa_zaliczka_jest_przychodem_w_dniu_wplaty()
    {
        var (api, owner, _, _, kontrahent) = await SetupAsync();
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/kpir/metoda-kasowa/2026", new { przychodPoprzedniegoRoku = "1000", kontynuacja = true }, owner), HttpStatusCode.OK);
        var zaliczka = await ZaliczkaAsync(api, owner, kontrahent, "492");
        var koncowa = Id(await BodyAsync(await api.PostAsync($"{Url}/{zaliczka}/rozliczenie", null, owner), HttpStatusCode.Created));
        await WystawAsync(api, owner, koncowa);
        await factory.DrainOutboxAsync();
        var r = (await api.GetJsonAsync($"/api/v1/rozrachunki?dokumentId={koncowa}", owner)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var alokacje = new[] { new { rozrachunekId = r, kwota = "738" } };
        await BodyAsync(await api.PostAsync("/api/v1/platnosci", new { kierunek = "Wplyw", data = "2026-12-18", kwota = "738", forma = "przelew", alokacje }, owner), HttpStatusCode.Created);
        await factory.DrainOutboxAsync();

        // 400 zł netto z zaliczki i 600 zł z reszty faktury końcowej — razem cała sprzedaż.
        (await api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026&miesiac=12", owner)).GetProperty("items").EnumerateArray()
            .Select(w => (w.GetProperty("dataZdarzenia").GetString(), Dec(w.GetProperty("kwoty"), "przychod_sprzedaz"))).Order().ShouldBe([("2026-12-15", 400m), ("2026-12-18", 600m)]);

        var rekord = (await api.GetJsonAsync("/api/v1/kpir/autoksiegowanie", owner)).EnumerateArray().Single(x => x.GetProperty("dokumentId").GetGuid() == koncowa);
        await KodAsync(
            await api.SendAsync(HttpMethod.Put, $"/api/v1/kpir/autoksiegowanie/{rekord.GetProperty("id").GetGuid()}/metoda-kasowa", new { stosuj = false }, owner),
            HttpStatusCode.UnprocessableEntity, "kpir.metoda_kasowa_zaliczki");
    }

    [Fact]
    public async Task Zaliczka_na_calosc_ostrzega_i_zamyka_zamowienie()
    {
        var (api, owner, _, _, kontrahent) = await SetupAsync();
        var id = await ZaliczkaAsync(api, owner, kontrahent, "1230");
        var odczyt = await api.GetJsonAsync($"{Url}/{id}", owner);
        odczyt.GetProperty("data").GetProperty("ostrzezenia").EnumerateArray().Select(o => o.GetString()).ShouldContain("faktura.ostrzezenie.zaliczka_calosc");
        odczyt.GetProperty("_actions").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "rozlicz").GetProperty("enabled").GetBoolean().ShouldBeFalse();
        await KodAsync(await api.PostAsync($"{Url}/{id}/rozliczenie", null, owner), HttpStatusCode.UnprocessableEntity, "faktura.zaliczki_calosc");
    }

    [Fact]
    public async Task Proforma_staje_sie_faktura_raz_i_nie_jest_ksiegowana()
    {
        var (api, owner, _, _, kontrahent) = await SetupAsync();
        var pro = Id(await BodyAsync(await api.PostAsync($"{Url}?typ=PRO", Dane(kontrahent), owner), HttpStatusCode.Created));
        await KodAsync(await api.PostAsync($"{Url}/{pro}/faktura", null, owner), HttpStatusCode.UnprocessableEntity, "faktura.nie_proforma");
        (await WystawAsync(api, owner, pro)).GetProperty("numer").GetString().ShouldBe("PRO/1/2026");
        await KodAsync(await api.PostAsync($"{Url}/{pro}/korekty", null, owner), HttpStatusCode.UnprocessableEntity, "faktura.korekta_proformy");
        await KodAsync(await api.PostAsync($"{Url}/{pro}/zaliczki", null, owner), HttpStatusCode.UnprocessableEntity, "faktura.nie_zaliczkowa");
        (await api.StatusOfAsync(HttpMethod.Post, $"{Url}/{pro}/faktura?typ=PRO", owner)).ShouldBe(HttpStatusCode.BadRequest);

        var zaliczka = await BodyAsync(await api.PostAsync($"{Url}/{pro}/faktura?typ=FZAL", null, owner), HttpStatusCode.Created);
        Dec(zaliczka.GetProperty("zamowienie"), "kwotaZaliczki").ShouldBe(1230m);
        await KodAsync(await api.PostAsync($"{Url}/{pro}/faktura", null, owner), HttpStatusCode.Conflict, "faktura.proforma_wykorzystana");
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Url}/{Id(zaliczka)}", owner)).ShouldBe(HttpStatusCode.NoContent);

        var fv = await BodyAsync(await api.PostAsync($"{Url}/{pro}/faktura", null, owner), HttpStatusCode.Created);
        (fv.GetProperty("typDokumentu").GetString(), fv.GetProperty("proformaId").GetGuid()).ShouldBe(("FV", pro));
        await WystawAsync(api, owner, Id(fv));
        await factory.DrainOutboxAsync();
        (await api.GetJsonAsync("/api/v1/kpir/wpisy?rok=2026&miesiac=12", owner)).GetProperty("items").EnumerateArray()
            .ShouldHaveSingleItem().GetProperty("dokumentZrodlowyId").GetGuid().ShouldBe(Id(fv));
    }

    [Fact]
    public async Task Pole_zaplaty_tylko_na_formularzu_zaliczki()
    {
        var (api, owner, _, _, _) = await SetupAsync();
        static IEnumerable<string?> Pola(JsonElement m) => m.GetProperty("pola").EnumerateArray().Select(p => p.GetProperty("name").GetString());
        Pola(await api.GetJsonAsync($"{Url}/metadane-formularza?typ=FZAL", owner)).ShouldContain("kwotaZaliczki");
        Pola(await api.GetJsonAsync($"{Url}/metadane-formularza?typ=PRO", owner)).ShouldNotContain("kwotaZaliczki");
        Pola(await api.GetJsonAsync($"{Url}/metadane-formularza", owner)).ShouldNotContain("kwotaZaliczki");
        (await api.StatusOfAsync(HttpMethod.Get, $"{Url}/metadane-formularza?typ=XYZ", owner)).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Kopia_zapasowa_odtwarza_powiazania_zamowienia_i_proformy()
    {
        var (api, owner, _, _, kontrahent) = await SetupAsync();
        var pro = Id(await BodyAsync(await api.PostAsync($"{Url}?typ=PRO", Dane(kontrahent), owner), HttpStatusCode.Created));
        await WystawAsync(api, owner, pro);
        var z1 = Id(await BodyAsync(await api.PostAsync($"{Url}/{pro}/faktura?typ=FZAL", null, owner), HttpStatusCode.Created));
        await BodyAsync(await api.SendAsync(HttpMethod.Put, $"{Url}/{z1}", Dane(kontrahent, "300"), owner), HttpStatusCode.OK);
        await WystawAsync(api, owner, z1);
        await WystawAsync(api, owner, Id(await BodyAsync(await api.PostAsync($"{Url}/{z1}/rozliczenie", null, owner), HttpStatusCode.Created)));

        var backup = Id(await BodyAsync(await api.PostAsync("/api/v1/kopie-zapasowe", new { haslo = Haslo }, owner), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        using var plik = await api.SendAsync(HttpMethod.Get, $"/api/v1/kopie-zapasowe/{backup}/plik", null, owner);
        plik.StatusCode.ShouldBe(HttpStatusCode.OK);
        var (_, docelowy) = await api.CreateFirmAsync(owner, "Firma docelowa");
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(Haslo), "haslo");
        form.Add(new ByteArrayContent(await plik.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken)), "plik", "kopia.mkbk");
        var restore = Id(await BodyAsync(await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, "/api/v1/kopie-zapasowe/przywroc", form, docelowy), HttpStatusCode.Accepted));
        await factory.Services.GetRequiredService<BackupJobRunner>().RunOnceAsync(TestContext.Current.CancellationToken);
        var stan = await api.GetJsonAsync($"/api/v1/kopie-zapasowe/przywrocenia/{restore}", docelowy);
        stan.GetProperty("status").GetString().ShouldBe("Gotowy", stan.ToString());

        var faktury = (await api.GetJsonAsync($"{Url}?limit=100", docelowy)).GetProperty("items").EnumerateArray().ToDictionary(f => f.GetProperty("typDokumentu").GetString()!);
        var zaliczka = Id(faktury["FZAL"]);
        zaliczka.ShouldNotBe(z1);
        faktury["FZAL"].GetProperty("proformaId").GetGuid().ShouldBe(Id(faktury["PRO"]));
        (await api.GetJsonAsync($"{Url}/{zaliczka}/zamowienie", docelowy)).EnumerateArray().Select(Id).ShouldBe([zaliczka, Id(faktury["FROZ"])]);
    }
}
