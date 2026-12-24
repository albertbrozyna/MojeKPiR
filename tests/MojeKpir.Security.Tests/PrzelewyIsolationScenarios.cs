using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 11c: cudzej paczki przelewów nie można obejrzeć, zmienić, sprawdzić, wygenerować, pobrać ani rozliczyć.</summary>
internal sealed class PrzelewyIsolation : ITenantIsolationScenario
{
    private const string Trasa = "paczki-przelewow/{id:guid}";

    public string Name => "przelewy";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}{Trasa}", $"{Routes.Prefix}{Trasa}/weryfikuj", $"{Routes.Prefix}{Trasa}/pozycje/{{pozycjaId:guid}}/akceptuj-ryzyko", $"{Routes.Prefix}{Trasa}/generuj",
        $"{Routes.Prefix}{Trasa}/plik", $"{Routes.Prefix}{Trasa}/zrealizowana", $"{Routes.Prefix}{Trasa}/anuluj",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/paczki-przelewow"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var api = context.Api;
        using var firma = await api.SendAsync(HttpMethod.Put, "/api/v1/firma", new { nip = "5260250274", nazwaPelna = "Firma B", dataRozpoczeciaEwidencji = "2026-01-01" }, context.TokenB);
        firma.EnsureSuccessStatusCode();
        using var rachunek = await api.PostAsync("/api/v1/firma/rachunki", new { iban = "PL61109010140000071219812874" }, context.TokenB);
        rachunek.EnsureSuccessStatusCode();
        using var paczka = await api.PostAsync(
            "/api/v1/paczki-przelewow", new { nazwa = "Paczka B", pozycje = new[] { new { rodzaj = "podatek", symbol = "PIT", okres = "2026-01", kwota = "10" } } }, context.TokenB);
        paczka.EnsureSuccessStatusCode();
        return (await api.GetJsonAsync("/api/v1/paczki-przelewow", context.TokenB)).GetProperty("items").EnumerateArray().First().GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/paczki-przelewow/{id}"),
        new(HttpMethod.Put, $"/api/v1/paczki-przelewow/{id}", new { pozycje = new[] { new { rodzaj = "podatek", symbol = "PIT", okres = "2026-01", kwota = "10" } } }),
        new(HttpMethod.Post, $"/api/v1/paczki-przelewow/{id}/weryfikuj"),
        new(HttpMethod.Post, $"/api/v1/paczki-przelewow/{id}/pozycje/{id}/akceptuj-ryzyko", new { uzasadnienie = "sprawdzone telefonicznie" }),
        new(HttpMethod.Post, $"/api/v1/paczki-przelewow/{id}/generuj"),
        new(HttpMethod.Get, $"/api/v1/paczki-przelewow/{id}/plik"),
        new(HttpMethod.Post, $"/api/v1/paczki-przelewow/{id}/zrealizowana", new { }),
        new(HttpMethod.Post, $"/api/v1/paczki-przelewow/{id}/anuluj", new { powod = "x" }),
    ];
}
