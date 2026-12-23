using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dokumenty.Wydruki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Dokumenty;

internal static class WydrukiInfrastructureExtensions
{
    public static IServiceCollection AddWydrukiInfrastructure(this IServiceCollection services)
    {
        services.AddScoped<IUstawieniaWydrukowRepository, UstawieniaWydrukowRepository>();
        services.AddScoped<IWysylkaFakturyRepository, WysylkaFakturyRepository>();
        return services;
    }
}

internal sealed class UstawieniaWydrukowConfiguration : IEntityTypeConfiguration<UstawieniaWydrukow>
{
    public void Configure(EntityTypeBuilder<UstawieniaWydrukow> builder)
    {
        builder.ToTable("wydruki_ustawienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property<WygladWydruku>("_wyglad").HasColumnName("wyglad").HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
            s => JsonSerializer.Deserialize<WygladWydruku>(s, (JsonSerializerOptions?)null)!,
            new ValueComparer<WygladWydruku>((a, b) => ReferenceEquals(a, b), v => v.GetHashCode(), v => v));
        builder.Ignore(x => x.Wyglad);
        builder.Ignore(x => x.DomainEvents);

        // Równoległy zapis: druga próba dostaje konflikt zamiast drugiej wersji o tym samym numerze.
        builder.HasIndex(x => new { x.TenantId, x.Wersja }).IsUnique().HasDatabaseName("ux_wydruki_ustawienia_wersja");
    }
}

internal sealed class WysylkaFakturyConfiguration : IEntityTypeConfiguration<WysylkaFaktury>
{
    public void Configure(EntityTypeBuilder<WysylkaFaktury> builder)
    {
        builder.ToTable("faktury_wysylki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Adres).HasMaxLength(WysylkaFaktury.MaksymalnaDlugoscAdresu);
        builder.Property(x => x.Temat).HasMaxLength(WysylkaFaktury.MaksymalnaDlugoscTematu);
        builder.Property(x => x.Tresc).HasMaxLength(WysylkaFaktury.MaksymalnaDlugoscTresci);
        builder.Property(x => x.Jezyk).HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.KodBledu).HasMaxLength(64);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.FakturaId, x.ZleconoO });
    }
}

internal sealed class UstawieniaWydrukowRepository(AppDbContext db) : IUstawieniaWydrukowRepository
{
    public void Add(UstawieniaWydrukow ustawienia) => db.Set<UstawieniaWydrukow>().Add(ustawienia);

    public async Task<UstawieniaWydrukow?> OstatnieAsync(CancellationToken cancellationToken) =>
        await db.Set<UstawieniaWydrukow>().AsNoTracking().OrderByDescending(u => u.Wersja).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UstawieniaWydrukow>> WersjeAsync(int limit, CancellationToken cancellationToken) =>
        await db.Set<UstawieniaWydrukow>().AsNoTracking().OrderByDescending(u => u.Wersja).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<UstawieniaWydrukow?> WersjaAsync(int wersja, CancellationToken cancellationToken) =>
        await db.Set<UstawieniaWydrukow>().AsNoTracking().FirstOrDefaultAsync(u => u.Wersja == wersja, cancellationToken).ConfigureAwait(false);
}

internal sealed class WysylkaFakturyRepository(AppDbContext db) : IWysylkaFakturyRepository
{
    public void Add(WysylkaFaktury wysylka) => db.Set<WysylkaFaktury>().Add(wysylka);

    public async Task<WysylkaFaktury?> GetAsync(WysylkaFakturyId id, CancellationToken cancellationToken) =>
        await db.Set<WysylkaFaktury>().FirstOrDefaultAsync(w => w.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WysylkaFaktury>> FakturyAsync(Guid fakturaId, int limit, CancellationToken cancellationToken) =>
        await db.Set<WysylkaFaktury>().AsNoTracking().Where(w => w.FakturaId == fakturaId).OrderByDescending(w => w.ZleconoO).ThenBy(w => w.Id).Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
