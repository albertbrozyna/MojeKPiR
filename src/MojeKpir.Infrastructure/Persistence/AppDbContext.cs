using System.Reflection;
using Microsoft.EntityFrameworkCore;

namespace MojeKpir.Infrastructure.Persistence;

/// <summary>Assembly z konfiguracjami <c>IEntityTypeConfiguration&lt;&gt;</c> (rdzeń + włączone moduły). Nowy moduł nie edytuje DbContext.</summary>
public sealed record ModelAssemblies(IReadOnlyList<Assembly> Assemblies);

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ModelAssemblies modelAssemblies) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        foreach (var assembly in modelAssemblies.Assemblies.Distinct())
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
