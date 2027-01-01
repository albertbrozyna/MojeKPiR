using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 08a: zapis ewidencji VAT firmy B jest dla firmy A nieodróżnialny od nieistniejącego.</summary>
internal sealed class VatIsolation : ITenantIsolationScenario
{
    private static readonly object Zakup = new
    {
        numerObcy = "VAT-OBCY/1",
        dataWystawienia = "2026-12-18",
        dostawca = new { nazwa = "Dostawca", nip = "1234563218", kodKraju = "PL", adresL1 = "Krzywa 2", adresL2 = "30-001 Kraków" },
        pozycje = new object[] { new { opis = "Usługa", kategoria = "uslugi_obce", netto = "100.00", stawkaVat = "23" } },
    };

    public string Name => "vat";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}vat/zapisy/{{id:guid}}", $"{Routes.Prefix}vat/zapisy/{{id:guid}}/ujecie",
        $"{Routes.Prefix}vat/zapisy/{{id:guid}}/oznaczenia", $"{Routes.Prefix}vat/zapisy/{{id:guid}}/oznaczenia/metadane"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/vat/zapisy"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        async Task<JsonElement> WyslijAsync(HttpMethod metoda, string url, object? body)
        {
            using var r = await context.Api.SendAsync(metoda, url, body, context.TokenB);
            var tekst = await r.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            r.IsSuccessStatusCode.ShouldBeTrue($"{url}: {tekst}");
            return tekst.Length == 0 ? default : JsonDocument.Parse(tekst).RootElement.Clone();
        }

        await WyslijAsync(HttpMethod.Put, "/api/v1/firma", new
        {
            nip = "5260250274", nazwaPelna = "Firma B", dataRozpoczeciaEwidencji = "2026-01-01",
            adresSiedziby = new { ulica = "Prosta", nrBudynku = "1", kodPocztowy = "00-001", miejscowosc = "Warszawa", kraj = "PL" },
        });
        await WyslijAsync(HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/status-vat", new { odDnia = "2026-01-01", wartosc = "CzynnyPodatnik" });
        var id = (await WyslijAsync(HttpMethod.Post, "/api/v1/zakupy", Zakup)).GetProperty("id").GetGuid();
        await WyslijAsync(HttpMethod.Post, $"/api/v1/zakupy/{id}/zatwierdz", null);
        await WyslijAsync(HttpMethod.Post, "/api/v1/vat/zapisy/uzupelnij", new { od = "2026-12-01", @do = "2026-12-31" });
        return (await WyslijAsync(HttpMethod.Get, "/api/v1/vat/zapisy", null)).GetProperty("items")[0].GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/vat/zapisy/{id}"),
        new(HttpMethod.Post, $"/api/v1/vat/zapisy/{id}/ujecie", new { data = "2026-12-18" }),
        new(HttpMethod.Put, $"/api/v1/vat/zapisy/{id}/oznaczenia", new { dowod = "DI" }),
        new(HttpMethod.Get, $"/api/v1/vat/zapisy/{id}/oznaczenia/metadane"),
        new(HttpMethod.Post, "/api/v1/vat/oznaczenia", new { zapisy = new[] { id }, kod = "GTU_12", zaznacz = true }),
    ];
}
