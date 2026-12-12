using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Domain.KursyWalut;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.KursyWalut;

public static class KursyWalutInfrastructureExtensions
{
    public static IServiceCollection AddKursyWalutInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<CircuitBreakerState>();
        services.AddTransient<NbpResilienceHandler>();
        services.AddHttpClient<IExchangeRateSource, NbpExchangeRateSource>((sp, client) =>
            {
                var ustawienia = sp.GetRequiredService<IOptions<KursyWalutOptions>>().Value;
                client.BaseAddress = new Uri(ustawienia.BaseUrl);
                // Limit całego wywołania ponad sumę prób; pojedynczą próbę ogranicza NbpResilienceHandler.
                client.Timeout = TimeSpan.FromSeconds((ustawienia.TimeoutSeconds + 1) * (ustawienia.MaksPonowien + 1) + 5);
                client.MaxResponseContentBufferSize = 4 * 1024 * 1024;
            })
            .AddHttpMessageHandler<NbpResilienceHandler>();
        services.AddScoped<IExchangeRateStore, ExchangeRateStore>();
        return services;
    }
}

/// <summary>
/// Cache kursów — tabela GLOBALNA (dane referencyjne publikowane przez NBP, jak <c>reguly_wartosci</c>): bez <c>tenant_id</c> i bez RLS, bo nie zawiera danych żadnej firmy.
/// Rola aplikacyjna ma SELECT + INSERT (bez UPDATE/DELETE: opublikowany kurs jest niezmienny). Zob. ADR-059.
/// </summary>
internal sealed class KursWalutyRecord
{
    public string Tabela { get; set; } = string.Empty;

    public string Waluta { get; set; } = string.Empty;

    public DateOnly DataObowiazywania { get; set; }

    public string NumerTabeli { get; set; } = string.Empty;

    public decimal Kurs { get; set; }

    public string Zrodlo { get; set; } = string.Empty;

    public DateTimeOffset PobranoO { get; set; }
}

internal sealed class KursWalutyPokrycieRecord
{
    public string Tabela { get; set; } = string.Empty;

    public string Waluta { get; set; } = string.Empty;

    public DateOnly DataOd { get; set; }

    public DateOnly DataDo { get; set; }

    public DateTimeOffset PobranoO { get; set; }
}

internal sealed class KursWalutyConfiguration : IEntityTypeConfiguration<KursWalutyRecord>
{
    public void Configure(EntityTypeBuilder<KursWalutyRecord> builder)
    {
        builder.ToTable("kursy_walut");
        builder.HasKey(x => new { x.Tabela, x.Waluta, x.DataObowiazywania });
        builder.Property(x => x.Tabela).HasMaxLength(1);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.NumerTabeli).HasMaxLength(32);
        builder.Property(x => x.Kurs).HasPrecision(18, 8);
        builder.Property(x => x.Zrodlo).HasMaxLength(32);
    }
}

internal sealed class KursWalutyPokrycieConfiguration : IEntityTypeConfiguration<KursWalutyPokrycieRecord>
{
    public void Configure(EntityTypeBuilder<KursWalutyPokrycieRecord> builder)
    {
        builder.ToTable("kursy_walut_pokrycie");
        builder.HasKey(x => new { x.Tabela, x.Waluta, x.DataOd, x.DataDo });
        builder.Property(x => x.Tabela).HasMaxLength(1);
        builder.Property(x => x.Waluta).HasMaxLength(3);
    }
}

public sealed class ExchangeRateStore(AppDbContext db) : IExchangeRateStore
{
    public async Task<IReadOnlyList<KursWaluty>> ListAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        var t = tabela.ToString();
        var rekordy = await db.Set<KursWalutyRecord>().AsNoTracking()
            .Where(r => r.Tabela == t && r.Waluta == waluta && r.DataObowiazywania >= od && r.DataObowiazywania <= doDnia)
            .OrderBy(r => r.DataObowiazywania)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rekordy.Select(r => new KursWaluty(r.Waluta, tabela, r.DataObowiazywania, r.NumerTabeli, r.Kurs))];
    }

    public async Task<bool> CoversAsync(string waluta, TabelaKursow tabela, DateOnly od, DateOnly doDnia, CancellationToken cancellationToken)
    {
        var t = tabela.ToString();
        return await db.Set<KursWalutyPokrycieRecord>().AsNoTracking()
            .AnyAsync(p => p.Tabela == t && p.Waluta == waluta && p.DataOd <= od && p.DataDo >= doDnia, cancellationToken).ConfigureAwait(false);
    }

    public async Task SaveAsync(
        IReadOnlyCollection<KursWaluty> kursy, string zrodlo, (string Waluta, TabelaKursow Tabela, DateOnly Od, DateOnly Do)? pokrycie, DateTimeOffset teraz, CancellationToken cancellationToken)
    {
        // Idempotentnie i współbieżnie bezpiecznie: ON CONFLICT DO NOTHING (opublikowany kurs się nie zmienia).
        foreach (var k in kursy)
        {
            var tabela = k.Tabela.ToString();
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO kursy_walut (tabela, waluta, data_obowiazywania, numer_tabeli, kurs, zrodlo, pobrano_o)
                VALUES ({tabela}, {k.Waluta}, {k.DataObowiazywania}, {k.NumerTabeli}, {k.Kurs}, {zrodlo}, {teraz})
                ON CONFLICT DO NOTHING
                """, cancellationToken).ConfigureAwait(false);
        }

        if (pokrycie is { } p)
        {
            var tabela = p.Tabela.ToString();
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO kursy_walut_pokrycie (tabela, waluta, data_od, data_do, pobrano_o)
                VALUES ({tabela}, {p.Waluta}, {p.Od}, {p.Do}, {teraz})
                ON CONFLICT DO NOTHING
                """, cancellationToken).ConfigureAwait(false);
        }
    }
}
