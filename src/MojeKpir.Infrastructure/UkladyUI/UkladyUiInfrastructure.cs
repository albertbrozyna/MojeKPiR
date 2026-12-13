using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.UkladyUI;

namespace MojeKpir.Infrastructure.UkladyUI;

public static class UkladyUiInfrastructureExtensions
{
    public static IServiceCollection AddUkladyUiInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IUkladInterfejsuRepository, UkladInterfejsuRepository>();
        services.AddSingleton<IUkladSerializer, UkladSerializer>();
        return services;
    }
}

/// <summary>Serializacja treści układu (camelCase, limit głębokości, nieznane pola ignorowane — zgodność wstecz/wprzód).</summary>
internal sealed class UkladSerializer : IUkladSerializer
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 8,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Skip,
    };

    public string Serialize(UkladModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        return JsonSerializer.Serialize(model, Options);
    }

    public UkladModel? Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.Length > ReguliUkladow.MaksRozmiarJson)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<UkladModel>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

internal sealed class UkladInterfejsuConfiguration : IEntityTypeConfiguration<UkladInterfejsu>
{
    public void Configure(EntityTypeBuilder<UkladInterfejsu> builder)
    {
        builder.ToTable("uklady_ui");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Zasob).HasMaxLength(ReguliUkladow.MaksKlucz);
        builder.Property(x => x.Nazwa).HasMaxLength(ReguliUkladow.MaksNazwa);
        builder.Property(x => x.Tresc).HasColumnType("text");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Zasob, x.UzytkownikId }).HasDatabaseName("ix_uklady_ui_zasob");
    }
}

internal sealed class UkladInterfejsuWersjaConfiguration : IEntityTypeConfiguration<UkladInterfejsuWersja>
{
    public void Configure(EntityTypeBuilder<UkladInterfejsuWersja> builder)
    {
        builder.ToTable("uklady_ui_wersje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(ReguliUkladow.MaksNazwa);
        builder.Property(x => x.Powod).HasMaxLength(100);
        builder.Property(x => x.Tresc).HasColumnType("text");
        builder.HasIndex(x => new { x.TenantId, x.UkladId, x.Numer }).IsUnique().HasDatabaseName("ux_uklady_ui_wersje");
    }
}

internal sealed class UkladInterfejsuRepository(Persistence.AppDbContext db) : IUkladInterfejsuRepository
{
    public void Add(UkladInterfejsu uklad) => db.Set<UkladInterfejsu>().Add(uklad);

    public void AddWersja(UkladInterfejsuWersja wersja) => db.Set<UkladInterfejsuWersja>().Add(wersja);

    public void Remove(UkladInterfejsu uklad) => db.Set<UkladInterfejsu>().Remove(uklad);

    public void RemoveWersje(IEnumerable<UkladInterfejsuWersja> wersje) => db.Set<UkladInterfejsuWersja>().RemoveRange(wersje);

    public async Task<UkladInterfejsu?> GetAsync(UkladInterfejsuId id, CancellationToken cancellationToken) =>
        await db.Set<UkladInterfejsu>().FirstOrDefaultAsync(u => u.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UkladInterfejsu>> ListAsync(Guid? uzytkownikId, string? zasob, CancellationToken cancellationToken) =>
        await db.Set<UkladInterfejsu>()
            .Where(u => u.UzytkownikId == null || (uzytkownikId != null && u.UzytkownikId == uzytkownikId))
            .Where(u => zasob == null || u.Zasob == zasob)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UkladInterfejsu>> ListZakresAsync(Guid? uzytkownikId, string zasob, CancellationToken cancellationToken) =>
        await db.Set<UkladInterfejsu>().Where(u => u.Zasob == zasob && u.UzytkownikId == uzytkownikId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UkladInterfejsu>> ListAktywneAsync(Guid? uzytkownikId, string zasob, CancellationToken cancellationToken) =>
        await db.Set<UkladInterfejsu>()
            .Where(u => u.Zasob == zasob && u.Aktywny && (u.UzytkownikId == null || (uzytkownikId != null && u.UzytkownikId == uzytkownikId)))
            .OrderByDescending(u => u.ZmienionoO)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UkladInterfejsuWersja>> ListWersjeAsync(UkladInterfejsuId id, CancellationToken cancellationToken) =>
        await db.Set<UkladInterfejsuWersja>().Where(w => w.UkladId == id).ToListAsync(cancellationToken).ConfigureAwait(false);
}
