#pragma warning disable CA1861 // testy: jednorazowe tablice w treściach żądań
using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Etap 13a-3: załączniki faktur i zakupów oraz kontrola zakupów bez skanu.</summary>
public sealed class ZalacznikiDokumentowTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Zalaczniki = "/api/v1/zalaczniki";
    private const string Zakupy = "/api/v1/zakupy";

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return body.Length == 0 ? default : JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Kod(JsonElement e) => e.GetProperty("code").GetString();

    private static async Task<JsonElement> WgrajAsync(AuthApi api, string token, string typ, Guid id, HttpStatusCode oczekiwany = HttpStatusCode.Created) =>
        await BodyAsync(await ZalacznikiTestData.SendFormAsync(api, HttpMethod.Post, Zalaczniki, ZalacznikiTestData.Form(typ, id, ZalacznikiTestData.Pdf(), "skan.pdf"), token), oczekiwany);

    private static async Task<Guid> ZakupAsync(AuthApi api, string token, string numer, string netto = "100.00", string? ksef = null) => Id(await BodyAsync(await api.PostAsync($"{Zakupy}?typ=FZ", new
    {
        numerObcy = numer, dataWystawienia = "2026-12-10", numerKsef = ksef,
        dostawca = new { nazwa = "Dostawca SA", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2" },
        pozycje = new[] { new { opis = "Hosting " + numer, kategoria = "uslugi_obce", netto, stawkaVat = "23" } },
    }, token), HttpStatusCode.Created));

    private async Task<(AuthApi Api, string Owner, string Viewer, string Other)> SetupAsync()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = await api.AddMemberAsync(factory, owner, tenant, "Viewer");
        var (_, other) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "ACME sp. z o.o.", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner));
        await BodyAsync(await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" }, owner));
        return (api, owner, viewer.AccessToken, other);
    }

    [Fact]
    public async Task Skan_zakupu_uprawnienia_szkic_i_kontrola_zdrowia()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var zakup = await ZakupAsync(api, owner, "A/1");

        await WgrajAsync(api, viewer, "dokument-zakupu", zakup, HttpStatusCode.Forbidden);
        Kod(await WgrajAsync(api, other, "dokument-zakupu", zakup, HttpStatusCode.NotFound)).ShouldBe("zalaczniki.wlasciciel_nie_istnieje");
        var skan = await WgrajAsync(api, owner, "dokument-zakupu", zakup);

        var karta = await api.GetJsonAsync($"{Zakupy}/{zakup}", owner);
        karta.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("dodaj-zalacznik");
        var lista = karta.GetProperty("_actions").EnumerateArray().Single(a => a.GetProperty("id").GetString() == "zalaczniki").GetProperty("href").GetString()!;
        Id((await api.GetJsonAsync(lista, viewer)).GetProperty("items").EnumerateArray().ShouldHaveSingleItem()).ShouldBe(Id(skan));
        (await api.GetJsonAsync($"{Zalaczniki}?fraza=Dostawca", owner)).GetProperty("items").GetArrayLength().ShouldBe(1);

        // Szkicu z plikiem nie da się usunąć; po usunięciu pliku już tak.
        Kod(await BodyAsync(await api.SendAsync(HttpMethod.Delete, $"{Zakupy}/{zakup}", null, owner), HttpStatusCode.UnprocessableEntity)).ShouldBe("zalaczniki.dokument_ma_pliki");
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Zalaczniki}/{Id(skan)}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Zakupy}/{zakup}", owner)).ShouldBe(HttpStatusCode.NoContent);

        // Kontrola: najpierw firma nie trzyma plików w programie, potem zgłaszamy tylko zakup bez pliku i bez numeru KSeF.
        var bez = await ZakupAsync(api, owner, "B/1");
        var zPlikiem = await ZakupAsync(api, owner, "B/2", "200.00");
        foreach (var id in new[] { bez, zPlikiem, await ZakupAsync(api, owner, "B/3", "300.00", "1234563218-20261210-0A1B2C3D4E5F-7A") })
        {
            await BodyAsync(await api.PostAsync($"{Zakupy}/{id}/zatwierdz", null, owner));
        }

        async Task<JsonElement> KontrolaAsync() =>
            (await api.GetJsonAsync("/api/v1/zdrowie-ksiegi?okres=2026-12", owner)).GetProperty("kontrole").EnumerateArray().Single(k => k.GetProperty("kod").GetString() == "zalaczniki");

        var przed = await KontrolaAsync();
        przed.GetProperty("ustalenia").GetArrayLength().ShouldBe(0);
        przed.GetProperty("uwaga").GetString()!.ShouldContain("poza programem");
        await WgrajAsync(api, owner, "dokument-zakupu", zPlikiem);
        var brak = (await KontrolaAsync()).GetProperty("ustalenia").EnumerateArray().ShouldHaveSingleItem();
        (brak.GetProperty("poziom").GetString(), brak.GetProperty("link").GetString()).ShouldBe(("Ostrzezenie", $"/zakupy/{bez}"));
    }

    [Fact]
    public async Task Plik_faktury_blokuje_usuniecie_szkicu()
    {
        var (api, owner, viewer, other) = await SetupAsync();
        var kontrahent = Id(await BodyAsync(await api.PostAsync("/api/v1/kontrahenci", new
        {
            rodzaj = "firma", rodzajIdentyfikatora = "nip", identyfikator = "1234563218", nazwa = "Klient SA", kraj = "PL", dostawca = false, odbiorca = true,
            adres = new { ulica = "Krzywa", nrBudynku = "2", kodPocztowy = "30-001", miejscowosc = "Kraków", kraj = "PL" },
        }, owner), HttpStatusCode.Created));
        var faktura = Id(await BodyAsync(await api.PostAsync("/api/v1/faktury", new
        {
            dataWystawienia = "2026-12-10", dataSprzedazy = "2026-12-10", kontrahentId = kontrahent,
            pozycje = new[] { new { nazwa = "Usługa", jednostka = "h", ilosc = "1", cenaJednostkowa = "100", stawkaVat = "23" } },
        }, owner), HttpStatusCode.Created));

        await WgrajAsync(api, viewer, "faktura", faktura, HttpStatusCode.Forbidden);
        await WgrajAsync(api, other, "faktura", faktura, HttpStatusCode.NotFound);
        var plik = await WgrajAsync(api, owner, "faktura", faktura);
        (await api.GetJsonAsync($"/api/v1/faktury/{faktura}", viewer)).GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("zalaczniki");
        Kod(await BodyAsync(await api.SendAsync(HttpMethod.Delete, $"/api/v1/faktury/{faktura}", null, owner), HttpStatusCode.UnprocessableEntity)).ShouldBe("zalaczniki.dokument_ma_pliki");
        (await api.StatusOfAsync(HttpMethod.Delete, $"{Zalaczniki}/{Id(plik)}", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/faktury/{faktura}", owner)).ShouldBe(HttpStatusCode.NoContent);
    }
}
