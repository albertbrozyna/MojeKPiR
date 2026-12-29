using System.Globalization;
using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Ryczałt od podmiotów powiązanych od 2027 r. (16c, ADR-107); osobna klasa, bo zegar testowy nie cofa się do 2026 r.</summary>
public sealed class RyczaltPowiazaniTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Ewidencja = "/api/v1/ewidencja-przychodow";

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage r, HttpStatusCode expected)
    {
        using (r)
        {
            var body = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.StatusCode.ShouldBe(expected, body);
            return JsonDocument.Parse(body).RootElement.Clone();
        }
    }

    private static object Dane(string data, string stawka, string kwota) =>
        new { dataPrzychodu = data, numerDowodu = $"D/{data}", kwoty = new Dictionary<string, string> { [stawka] = kwota } };

    [Fact]
    public async Task Nadwyzka_ma_15_procent_a_wspolnego_progu_program_nie_dzieli()
    {
        factory.TimeProvider.SetUtcNow(new DateTimeOffset(2027, 2, 20, 10, 0, 0, TimeSpan.Zero));
        var api = new AuthApi(factory);
        var (_, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        await BodyAsync(await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Jan Kowalski", dataRozpoczeciaEwidencji = "2026-10-01", dataRozpoczeciaDzialalnosci = "2026-10-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        }, owner), HttpStatusCode.OK);
        await BodyAsync(await api.PostAsync("/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-10-01", wartosc = "Ryczalt" }, owner), HttpStatusCode.OK);

        async Task<Guid> SzkicAsync(string data, string stawka, string kwota) =>
            (await BodyAsync(await api.PostAsync(Ewidencja, Dane(data, stawka, kwota), owner), HttpStatusCode.Created)).GetProperty("id").GetGuid();
        async Task<JsonElement> KsiegujAsync(Guid id, HttpStatusCode kod) => await BodyAsync(await api.PostAsync($"{Ewidencja}/zaksieguj", new { ids = new[] { id } }, owner), kod);
        static Dictionary<string, decimal> Kolumny(JsonElement wynik) =>
            wynik[0].GetProperty("kolumny").EnumerateObject().ToDictionary(p => p.Name, p => decimal.Parse(p.Value.GetString()!, CultureInfo.InvariantCulture));

        // W 2026 r. tej stawki jeszcze nie ma.
        (await BodyAsync(await api.PostAsync(Ewidencja, Dane("2026-12-10", "8_5_15", "1.00"), owner), HttpStatusCode.BadRequest)).GetProperty("code").GetString().ShouldBe("ryczalt.wpis_niepoprawny");

        Kolumny(await KsiegujAsync(await SzkicAsync("2027-01-10", "8_5_15", "90000.00"), HttpStatusCode.OK)).ShouldBe(new Dictionary<string, decimal> { ["8_5"] = 90000m });
        (await KsiegujAsync(await SzkicAsync("2027-01-11", "8_5_12_5", "20000.00"), HttpStatusCode.UnprocessableEntity)).GetProperty("code").GetString().ShouldBe("ryczalt.wspolny_prog");
        Kolumny(await KsiegujAsync(await SzkicAsync("2027-01-12", "8_5_15", "30000.00"), HttpStatusCode.OK))
            .ShouldBe(new Dictionary<string, decimal> { ["8_5"] = 10000m, ["15"] = 20000m }, ignoreOrder: true);
        decimal.Parse((await api.GetJsonAsync("/api/v1/ryczalt/okresy/2027-01", owner)).GetProperty("podatek").GetString()!, CultureInfo.InvariantCulture).ShouldBe(11500m); // 8,5% × 100 000 + 15% × 20 000
    }
}
