using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 09b: wpłaty i odliczenia PIT firmy B są dla firmy A nieodróżnialne od nieistniejących.</summary>
internal sealed class PitWplatyIsolation : ITenantIsolationScenario
{
    public string Name => "pit-wplaty";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}pit/wplaty/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/pit/wplaty"];

    public Task<Guid> SeedAsync(IsolationContext context) =>
        ZusSeed.UtworzAsync(context, "/api/v1/pit/wplaty", new { data = "2020-01-19", okres = "2019-12", kwota = "10.00" });

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/pit/wplaty/{id}")];
}

internal sealed class PitOdliczeniaIsolation : ITenantIsolationScenario
{
    public string Name => "pit-odliczenia";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}pit/odliczenia/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/pit/odliczenia"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        // Odliczenie zależy od formy opodatkowania firmy.
        using var firma = await context.Api.SendAsync(
            HttpMethod.Put, "/api/v1/firma", new { nip = "5260250274", nazwaPelna = "Firma B", dataRozpoczeciaEwidencji = "2026-01-01", dataRozpoczeciaDzialalnosci = "2026-01-01" }, context.TokenB);
        using var forma = await context.Api.SendAsync(
            HttpMethod.Post, "/api/v1/firma/ustawienia-podatkowe/forma-opodatkowania", new { odDnia = "2026-01-01", wartosc = "Skala" }, context.TokenB);
        return await ZusSeed.UtworzAsync(context, "/api/v1/pit/odliczenia", new { rok = 2026, rodzaj = "Ikze", kwota = "10.00" });
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/pit/odliczenia/{id}")];
}

internal sealed class PitScenariuszeIsolation : ITenantIsolationScenario
{
    public string Name => "pit-scenariusze";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}pit/symulacja/scenariusze/{{id:guid}}"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/pit/symulacja/scenariusze"];

    public Task<Guid> SeedAsync(IsolationContext context) =>
        ZusSeed.UtworzAsync(context, "/api/v1/pit/symulacja/scenariusze", new { nazwa = "Cudzy scenariusz", zalozenia = new { rok = 2026, przychod = "1000.00", koszty = "0.00" } });

    public IReadOnlyList<IsolationRequest> Requests(Guid id) => [new(HttpMethod.Delete, $"/api/v1/pit/symulacja/scenariusze/{id}")];
}
