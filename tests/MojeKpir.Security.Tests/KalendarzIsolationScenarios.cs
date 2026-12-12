using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

internal sealed class KalendarzTerminIsolation : ITenantIsolationScenario
{
    public string Name => "kalendarz-terminy";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}kalendarz/terminy/{{id:guid}}",
        $"{Routes.Prefix}kalendarz/terminy/{{id:guid}}/ukoncz",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kalendarz/terminy"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        using var response = await context.Api.PostAsync("/api/v1/kalendarz/terminy", Dane, context.TokenB);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Get, $"/api/v1/kalendarz/terminy/{id}"),
        new(HttpMethod.Put, $"/api/v1/kalendarz/terminy/{id}", Dane),
        new(HttpMethod.Delete, $"/api/v1/kalendarz/terminy/{id}"),
        new(HttpMethod.Post, $"/api/v1/kalendarz/terminy/{id}/ukoncz"),
    ];

    private static readonly int[] Dni1 = [1];

    private static object Dane => new { tytul = "Cudzy termin", data = "2026-03-10", czestotliwosc = "Brak", interwal = 1, przesuniecie = "Brak", przypomnijDniWczesniej = Dni1, aktywny = true };
}

internal sealed class PowiadomieniaIsolation : ITenantIsolationScenario
{
    private static readonly int[] Dni0 = [0];

    public string Name => "powiadomienia";

    public IReadOnlyCollection<string> CoveredRoutes =>
    [
        $"{Routes.Prefix}powiadomienia/{{id:guid}}",
        $"{Routes.Prefix}powiadomienia/{{id:guid}}/przeczytane",
    ];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/powiadomienia"];

    /// <summary>Powiadomienie powstaje z przypomnienia o terminie przypadającym „dziś” (czas testowy), tworzonego przez właściciela firmy B.</summary>
    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        var dane = new { tytul = "Termin do przypomnienia", data = "2026-01-01", czestotliwosc = "Brak", interwal = 1, przesuniecie = "Brak", przypomnijDniWczesniej = Dni0, aktywny = true };
        using var termin = await context.Api.PostAsync("/api/v1/kalendarz/terminy", dane, context.TokenB);
        termin.StatusCode.ShouldBe(HttpStatusCode.Created);
        using (var scope = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateScope(context.Factory.Services))
        {
            await Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<MojeKpir.Application.Kalendarz.KalendarzJobRunner>(scope.ServiceProvider)
                .RunRemindersOnceAsync(TestContext.Current.CancellationToken);
        }

        var lista = await context.Api.GetJsonAsync("/api/v1/powiadomienia", context.TokenB);
        return lista.EnumerateArray().First().GetProperty("id").GetGuid();
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Post, $"/api/v1/powiadomienia/{id}/przeczytane"),
        new(HttpMethod.Delete, $"/api/v1/powiadomienia/{id}"),
    ];
}
