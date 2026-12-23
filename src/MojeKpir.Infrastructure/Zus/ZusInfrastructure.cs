using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Zus;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Zus;

public static class ZusInfrastructureExtensions
{
    public static IServiceCollection AddZusInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IZusRepository, ZusRepository>();
        return services;
    }
}

internal sealed class UstawieniaZusConfiguration : IEntityTypeConfiguration<UstawieniaZus>
{
    public void Configure(EntityTypeBuilder<UstawieniaZus> builder)
    {
        builder.ToTable("zus_ustawienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Dane).HasColumnType("jsonb").HasConversion(ZusJson<DaneUstawienZus>.Konwerter).IsRequired();
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.ObowiazujeOd }).IsUnique().HasDatabaseName("ux_zus_ustawienia_od");
    }
}

internal sealed class SkladkiZusConfiguration : IEntityTypeConfiguration<SkladkiZus>
{
    public void Configure(EntityTypeBuilder<SkladkiZus> builder)
    {
        builder.ToTable("zus_skladki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Razem).HasPrecision(18, 2);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(SkladkiZus.MaksymalnaDlugoscUzasadnienia);
        builder.Property(x => x.Kwoty).HasColumnType("jsonb").HasConversion(ZusJson<KwotySkladekZus>.Konwerter).IsRequired();
        builder.Ignore(x => x.DomainEvents);

        // Równoległe zatwierdzenie tego samego miesiąca: druga próba dostaje konflikt zamiast drugiej wersji.
        builder.HasIndex(x => new { x.TenantId, x.Miesiac, x.Wersja }).IsUnique().HasDatabaseName("ux_zus_skladki_wersja");
    }
}

internal sealed class PlatnoscZusConfiguration : IEntityTypeConfiguration<PlatnoscZus>
{
    public void Configure(EntityTypeBuilder<PlatnoscZus> builder)
    {
        builder.ToTable("zus_platnosci");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(24);
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.Spoleczne).HasPrecision(18, 2);
        builder.Property(x => x.Zdrowotna).HasPrecision(18, 2);
        builder.Property(x => x.Fundusze).HasPrecision(18, 2);
        builder.Property(x => x.Opis).HasMaxLength(PlatnoscZus.MaksymalnaDlugoscOpisu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Data, x.Id });
    }
}

/// <summary>Rekordy niezmienne z porównaniem wartości — domyślny porównywacz EF wystarcza.</summary>
internal static class ZusJson<T>
{
    public static readonly ValueConverter<T, string> Konwerter = new(
        v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        s => JsonSerializer.Deserialize<T>(s, (JsonSerializerOptions?)null)!);
}

internal sealed class ZusRepository(AppDbContext db) : IZusRepository
{
    public void Add(UstawieniaZus ustawienia) => db.Set<UstawieniaZus>().Add(ustawienia);

    public void Remove(UstawieniaZus ustawienia) => db.Set<UstawieniaZus>().Remove(ustawienia);

    public void Add(SkladkiZus skladki) => db.Set<SkladkiZus>().Add(skladki);

    public void Add(PlatnoscZus platnosc) => db.Set<PlatnoscZus>().Add(platnosc);

    public void Remove(PlatnoscZus platnosc) => db.Set<PlatnoscZus>().Remove(platnosc);

    public async Task<IReadOnlyList<UstawieniaZus>> UstawieniaAsync(CancellationToken cancellationToken) =>
        await db.Set<UstawieniaZus>().OrderBy(u => u.ObowiazujeOd).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SkladkiZus>> SkladkiAsync(CancellationToken cancellationToken) =>
        await db.Set<SkladkiZus>().AsNoTracking().OrderBy(s => s.Miesiac).ThenBy(s => s.Wersja).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PlatnoscZus>> PlatnosciAsync(CancellationToken cancellationToken) =>
        await db.Set<PlatnoscZus>().OrderBy(p => p.Data).ThenBy(p => p.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
}
