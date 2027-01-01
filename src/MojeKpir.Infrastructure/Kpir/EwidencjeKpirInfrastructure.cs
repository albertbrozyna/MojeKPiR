using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kpir;
using MojeKpir.Domain.Kpir;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kpir;

public static class EwidencjeKpirInfrastructureExtensions
{
    public static IServiceCollection AddEwidencjeKpirInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IEwidencjaSprzedazyRepository, EwidencjaSprzedazyRepository>();
        services.AddScoped<IFakturaKasowaRepository, FakturaKasowaRepository>();
        services.AddScoped<IMetodaKasowaRepository, MetodaKasowaRepository>();
        services.AddScoped<IFakturyZPlatnosciamiQueries, FakturyZPlatnosciamiQueries>();
        return services;
    }
}

internal static class JsonbLista
{
    public static ValueConverter<List<T>, string> Konwerter<T>() => new(
        p => JsonSerializer.Serialize(p, (JsonSerializerOptions?)null),
        s => JsonSerializer.Deserialize<List<T>>(s, (JsonSerializerOptions?)null) ?? new List<T>());

    public static ValueComparer<List<T>> Porownywacz<T>() => new(
        (a, b) => JsonSerializer.Serialize(a, (JsonSerializerOptions?)null) == JsonSerializer.Serialize(b, (JsonSerializerOptions?)null),
        l => l.Aggregate(0, (h, p) => HashCode.Combine(h, p)),
        l => l.ToList());
}

internal sealed class EwidencjaSprzedazyConfiguration : IEntityTypeConfiguration<EwidencjaSprzedazyKpir>
{
    public void Configure(EntityTypeBuilder<EwidencjaSprzedazyKpir> builder)
    {
        builder.ToTable("kpir_ewidencje_sprzedazy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(32);
        builder.Property(x => x.Suma).HasPrecision(15, 2);
        builder.Property(x => x.Uwagi).HasMaxLength(EwidencjaSprzedazyKpir.MaksymalnaDlugoscUwag);
        builder.Property<List<PozycjaEwidencjiSprzedazy>>("_pozycje").HasColumnName("pozycje").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<PozycjaEwidencjiSprzedazy>(), JsonbLista.Porownywacz<PozycjaEwidencjiSprzedazy>()).IsRequired();
        builder.Property<List<Guid>>("_wpisyKpir").HasColumnName("wpisy_kpir").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<Guid>(), JsonbLista.Porownywacz<Guid>()).IsRequired();
        builder.Ignore(x => x.Pozycje);
        builder.Ignore(x => x.WpisyKpir);
        builder.Ignore(x => x.Wpisana);
        builder.Ignore(x => x.KoniecMiesiaca);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rodzaj, x.Rok, x.Miesiac }).IsUnique();
    }
}

internal sealed class FakturaKasowaConfiguration : IEntityTypeConfiguration<FakturaKasowaKpir>
{
    public void Configure(EntityTypeBuilder<FakturaKasowaKpir> builder)
    {
        builder.ToTable("kpir_faktury_kasowe");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Numer).HasMaxLength(FakturaKasowaKpir.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.Kontrahent).HasMaxLength(FakturaKasowaKpir.MaksymalnaDlugoscKontrahenta);
        builder.Property(x => x.KwotaNaleznosci).HasPrecision(15, 2);
        builder.Property(x => x.Uregulowano).HasPrecision(15, 2);
        builder.Property(x => x.Uwagi).HasMaxLength(MetodaKasowaKpir.MaksymalnaDlugoscUwag);
        builder.Property<List<UregulowanieFakturyKasowej>>("_uregulowania").HasColumnName("uregulowania").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<UregulowanieFakturyKasowej>(), JsonbLista.Porownywacz<UregulowanieFakturyKasowej>()).IsRequired();
        builder.Ignore(x => x.Uregulowania);
        builder.Ignore(x => x.Pozostalo);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Numer }).IsUnique();
    }
}

internal sealed class MetodaKasowaConfiguration : IEntityTypeConfiguration<MetodaKasowaKpir>
{
    public void Configure(EntityTypeBuilder<MetodaKasowaKpir> builder)
    {
        builder.ToTable("kpir_metoda_kasowa");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.PrzychodPoprzedniegoRoku).HasPrecision(15, 2);
        builder.Property(x => x.Uwagi).HasMaxLength(MetodaKasowaKpir.MaksymalnaDlugoscUwag);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok }).IsUnique();
    }
}

internal sealed class EwidencjaSprzedazyRepository(AppDbContext db) : IEwidencjaSprzedazyRepository
{
    public void Add(EwidencjaSprzedazyKpir ewidencja) => db.Set<EwidencjaSprzedazyKpir>().Add(ewidencja);

    public void Remove(EwidencjaSprzedazyKpir ewidencja) => db.Set<EwidencjaSprzedazyKpir>().Remove(ewidencja);

    public async Task<EwidencjaSprzedazyKpir?> GetAsync(EwidencjaSprzedazyId id, CancellationToken cancellationToken) =>
        await db.Set<EwidencjaSprzedazyKpir>().FirstOrDefaultAsync(e => e.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<bool> IstniejeAsync(RodzajEwidencjiSprzedazy rodzaj, int rok, int miesiac, CancellationToken cancellationToken) =>
        await db.Set<EwidencjaSprzedazyKpir>().AnyAsync(e => e.Rodzaj == rodzaj && e.Rok == rok && e.Miesiac == miesiac, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<EwidencjaSprzedazyKpir>> ListAsync(int rok, RodzajEwidencjiSprzedazy? rodzaj, CancellationToken cancellationToken) =>
        await db.Set<EwidencjaSprzedazyKpir>().AsNoTracking().Where(e => e.Rok == rok && (rodzaj == null || e.Rodzaj == rodzaj))
            .OrderBy(e => e.Miesiac).ThenBy(e => e.Rodzaj).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class FakturaKasowaRepository(AppDbContext db) : IFakturaKasowaRepository
{
    public void Add(FakturaKasowaKpir faktura) => db.Set<FakturaKasowaKpir>().Add(faktura);

    public void Remove(FakturaKasowaKpir faktura) => db.Set<FakturaKasowaKpir>().Remove(faktura);

    public async Task<FakturaKasowaKpir?> GetAsync(FakturaKasowaId id, CancellationToken cancellationToken) =>
        await db.Set<FakturaKasowaKpir>().FirstOrDefaultAsync(f => f.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FakturaKasowaKpir>> ListAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<FakturaKasowaKpir>().AsNoTracking().Where(f => f.Rok == rok).OrderBy(f => f.DataWystawienia).ThenBy(f => f.Numer).Take(2000)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<bool> NumerZajetyAsync(int rok, string numer, FakturaKasowaId? pomin, CancellationToken cancellationToken) =>
        await db.Set<FakturaKasowaKpir>().AnyAsync(f => f.Rok == rok && f.Numer == numer && (pomin == null || f.Id != pomin), cancellationToken).ConfigureAwait(false);
}

internal sealed class MetodaKasowaRepository(AppDbContext db) : IMetodaKasowaRepository
{
    public void Add(MetodaKasowaKpir metoda) => db.Set<MetodaKasowaKpir>().Add(metoda);

    public void Remove(MetodaKasowaKpir metoda) => db.Set<MetodaKasowaKpir>().Remove(metoda);

    public async Task<MetodaKasowaKpir?> GetAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<MetodaKasowaKpir>().FirstOrDefaultAsync(m => m.Rok == rok, cancellationToken).ConfigureAwait(false);
}
