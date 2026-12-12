using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Zalaczniki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Raporty;

public static class RaportyInfrastructureExtensions
{
    public static IServiceCollection AddRaportyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IZalacznikiCounter, ZalacznikiCounter>();
        return services;
    }
}

/// <summary>Zliczanie załączników jednym zapytaniem grupującym; filtr tenanta EF + RLS obowiązują (brak SQL ręcznego).</summary>
internal sealed class ZalacznikiCounter(AppDbContext db) : IZalacznikiCounter
{
    public async Task<IReadOnlyDictionary<Guid, int>> CountAsync(string wlascicielTyp, IReadOnlyCollection<Guid> wlascicielIds, CancellationToken cancellationToken)
    {
        if (wlascicielIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        var ids = wlascicielIds.ToArray();
        var wiersze = await db.Set<Zalacznik>()
            .Where(z => z.WlascicielTyp == wlascicielTyp && !z.Usuniety && ids.Contains(z.WlascicielId))
            .GroupBy(z => z.WlascicielId)
            .Select(g => new { Id = g.Key, Liczba = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return wiersze.ToDictionary(x => x.Id, x => x.Liczba);
    }
}
