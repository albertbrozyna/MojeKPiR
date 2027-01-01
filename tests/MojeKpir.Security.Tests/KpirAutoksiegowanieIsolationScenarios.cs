using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Testing;

namespace MojeKpir.Security.Tests;

/// <summary>Etap 07a-2: rekord auto-księgowania firmy B jest dla firmy A nieodróżnialny od nieistniejącego (ponowienie), a lista nie wycieka.</summary>
internal sealed class KpirAutoksiegowanieIsolation : ITenantIsolationScenario
{
    public string Name => "kpir-autoksiegowanie";

    public IReadOnlyCollection<string> CoveredRoutes => [$"{Routes.Prefix}kpir/autoksiegowanie/{{id:guid}}/ponow", $"{Routes.Prefix}kpir/autoksiegowanie/{{id:guid}}/metoda-kasowa"];

    public IReadOnlyList<string> ListPathsForLeakCheck => ["/api/v1/kpir/autoksiegowanie"];

    public async Task<Guid> SeedAsync(IsolationContext context)
    {
        await using var scope = context.Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ITenantContext>().SwitchAsync(new TenantId(context.TenantB), TestContext.Current.CancellationToken);
        var rekord = AutoksiegowanieDokumentu.Rozpocznij(
            new AutoksiegowanieId(Guid.CreateVersion7()), new TenantId(context.TenantB), Guid.CreateVersion7(), "faktura.sprzedaz", new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero));
        rekord.Odrzuc("kpir.okres_zamkniety", new DateOnly(2026, 12, 15), new DateTimeOffset(2026, 12, 20, 0, 0, 0, TimeSpan.Zero));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Set<AutoksiegowanieDokumentu>().Add(rekord);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return rekord.Id.Value;
    }

    public IReadOnlyList<IsolationRequest> Requests(Guid id) =>
    [
        new(HttpMethod.Post, $"/api/v1/kpir/autoksiegowanie/{id}/ponow"),
        new(HttpMethod.Put, $"/api/v1/kpir/autoksiegowanie/{id}/metoda-kasowa", new { stosuj = false }),
    ];
}
