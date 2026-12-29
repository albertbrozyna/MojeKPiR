using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Domain.Kpir;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kpir;

public static class AutoksiegowanieKpirInfrastructureExtensions
{
    public static IServiceCollection AddAutoksiegowanieKpirInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IAutoksiegowanieRepository, AutoksiegowanieRepository>();
        return services;
    }
}

internal sealed class AutoksiegowanieDokumentuConfiguration : IEntityTypeConfiguration<AutoksiegowanieDokumentu>
{
    public void Configure(EntityTypeBuilder<AutoksiegowanieDokumentu> builder)
    {
        builder.ToTable("kpir_autoksiegowanie");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Regula).HasMaxLength(WpisKpir.MaksymalnaDlugoscReguly).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.KodPowodu).HasMaxLength(AutoksiegowanieDokumentu.MaksymalnaDlugoscKodu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.DokumentId, x.Regula }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.Status, x.ZmienionoO });
        builder.HasIndex(x => new { x.TenantId, x.ZmienionoO, x.Id }).IsDescending(false, true, false).HasDatabaseName("ix_kpir_autoksiegowanie_ostatnie");
    }
}

/// <summary>Pochodzenie zapisu z dokumentu: unikalna para (dokument, reguła) w tenancie — druga linia idempotencji obok skrzynki odbiorczej.</summary>
internal sealed class WpisKpirZrodloConfiguration : IEntityTypeConfiguration<WpisKpir>
{
    public void Configure(EntityTypeBuilder<WpisKpir> builder)
    {
        builder.Property(x => x.RegulaZrodlowa).HasMaxLength(WpisKpir.MaksymalnaDlugoscReguly);
        builder.HasIndex(x => new { x.TenantId, x.DokumentZrodlowyId, x.RegulaZrodlowa }).IsUnique()
            .HasFilter("dokument_zrodlowy_id IS NOT NULL").HasDatabaseName("ux_kpir_wpisy_zrodlo");
    }
}

internal sealed class AutoksiegowanieRepository(AppDbContext db) : IAutoksiegowanieRepository
{
    public void Add(AutoksiegowanieDokumentu rekord) => db.Set<AutoksiegowanieDokumentu>().Add(rekord);

    public async Task<AutoksiegowanieDokumentu?> GetAsync(AutoksiegowanieId id, CancellationToken cancellationToken) =>
        await db.Set<AutoksiegowanieDokumentu>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<AutoksiegowanieDokumentu?> ZnajdzAsync(Guid dokumentId, string regula, CancellationToken cancellationToken) =>
        await db.Set<AutoksiegowanieDokumentu>().FirstOrDefaultAsync(r => r.DokumentId == dokumentId && r.Regula == regula, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<AutoksiegowanieDokumentu>> ListAsync(StatusAutoksiegowania? status, int limit, CancellationToken cancellationToken)
    {
        var q = db.Set<AutoksiegowanieDokumentu>().AsQueryable();
        if (status is { } s)
        {
            q = q.Where(r => r.Status == s);
        }

        return await q.OrderByDescending(r => r.ZmienionoO).ThenBy(r => r.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
