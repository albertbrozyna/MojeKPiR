using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;

namespace MojeKpir.Infrastructure.Persistence;

/// <summary>Assembly z konfiguracjami <c>IEntityTypeConfiguration&lt;&gt;</c> (rdzeń + włączone moduły). Nowy moduł nie edytuje DbContext.</summary>
public sealed record ModelAssemblies(IReadOnlyList<Assembly> Assemblies);

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, ModelAssemblies modelAssemblies, ITenantContext? tenantContext = null) : DbContext(options)
{
    /// <summary>Bieżący tenant dla globalnego filtra EF (<see cref="Guid.Empty"/> = brak → filtr nie zwraca niczego).</summary>
    internal TenantId CurrentTenant => tenantContext?.Current ?? default;

    /// <summary>Wyłącza wyłącznie filtr EF (np. joby systemowe); RLS w bazie nadal obowiązuje.</summary>
    internal bool TenantFilterIgnored => tenantContext?.FilterIgnored ?? false;

    private static readonly MethodInfo ApplyFilterMethod =
        typeof(AppDbContext).GetMethod(nameof(ApplyTenantFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;

    private void ApplyTenantFilter<T>(ModelBuilder modelBuilder)
        where T : class, ITenantOwned =>
        modelBuilder.Entity<T>().HasQueryFilter(e => TenantFilterIgnored || e.TenantId == CurrentTenant);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        foreach (var assembly in modelAssemblies.Assemblies.Distinct())
        {
            modelBuilder.ApplyConfigurationsFromAssembly(assembly);
        }

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            if (entityType.IsOwned() || entityType.FindPrimaryKey() is null)
            {
                continue;
            }

            // Filtr tenanta dla każdej encji ITenantOwned — nowe encje dostają go automatycznie.
            if (typeof(ITenantOwned).IsAssignableFrom(entityType.ClrType) && entityType.BaseType is null)
            {
                ApplyFilterMethod.MakeGenericMethod(entityType.ClrType).Invoke(this, [modelBuilder]);
            }

            // Silnie typowane ID (readonly record struct : IStronglyTypedId) konwertowane automatycznie na Guid.
            foreach (var property in entityType.GetProperties())
            {
                if (typeof(IStronglyTypedId).IsAssignableFrom(property.ClrType) && property.GetValueConverter() is null)
                {
                    property.SetValueConverter(CreateIdConverter(property.ClrType));
                }
            }

            // xmin jako token współbieżności (ADR-007): konflikt zapisu → DbUpdateConcurrencyException.
            modelBuilder.Entity(entityType.ClrType).Property<uint>("xmin").IsRowVersion();
        }
    }

    private static ValueConverter CreateIdConverter(Type idType)
    {
        var valueProperty = idType.GetProperty(nameof(IStronglyTypedId.Value))!;
        var idParam = Expression.Parameter(idType, "id");
        var toGuid = Expression.Lambda(Expression.Property(idParam, valueProperty), idParam);

        var guidParam = Expression.Parameter(typeof(Guid), "value");
        var ctor = idType.GetConstructor([typeof(Guid)])!;
        var toId = Expression.Lambda(Expression.New(ctor, guidParam), guidParam);

        var converterType = typeof(ValueConverter<,>).MakeGenericType(idType, typeof(Guid));
        return (ValueConverter)Activator.CreateInstance(converterType, toGuid, toId, null)!;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }
}
