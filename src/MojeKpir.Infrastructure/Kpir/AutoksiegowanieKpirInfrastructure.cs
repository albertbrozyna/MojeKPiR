using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kpir;

public static class AutoksiegowanieKpirInfrastructureExtensions
{
    public static IServiceCollection AddAutoksiegowanieKpirInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IAutoksiegowanieRepository, AutoksiegowanieRepository>();
        services.AddScoped<IUjeciaKasoweRepository, UjeciaKasoweRepository>();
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

/// <summary>
/// Pochodzenie zapisu z dokumentu: jeden szkic na parę (dokument, reguła) — druga linia idempotencji obok rejestru auto-księgowania. Zapis będący w księdze nie blokuje kolejnego,
/// bo po stornie dokument można zaksięgować ponownie (metoda kasowa, ADR-122).
/// </summary>
internal sealed class WpisKpirZrodloConfiguration : IEntityTypeConfiguration<WpisKpir>
{
    public void Configure(EntityTypeBuilder<WpisKpir> builder)
    {
        builder.Property(x => x.RegulaZrodlowa).HasMaxLength(WpisKpir.MaksymalnaDlugoscReguly);
        builder.HasIndex(x => new { x.TenantId, x.DokumentZrodlowyId, x.RegulaZrodlowa }).IsUnique()
            .HasFilter("dokument_zrodlowy_id IS NOT NULL AND status = 'Roboczy'").HasDatabaseName("ux_kpir_wpisy_zrodlo");
    }
}

internal sealed class AutoksiegowanieRepository(AppDbContext db) : IAutoksiegowanieRepository
{
    public void Add(AutoksiegowanieDokumentu rekord) => db.Set<AutoksiegowanieDokumentu>().Add(rekord);

    public async Task<AutoksiegowanieDokumentu?> GetAsync(AutoksiegowanieId id, CancellationToken cancellationToken) =>
        await db.Set<AutoksiegowanieDokumentu>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<AutoksiegowanieDokumentu?> ZnajdzAsync(Guid dokumentId, string regula, CancellationToken cancellationToken) =>
        await db.Set<AutoksiegowanieDokumentu>().FirstOrDefaultAsync(r => r.DokumentId == dokumentId && r.Regula == regula, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, DokumentRekordu>> DokumentyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var fakturyIds = ids.Select(i => new FakturaId(i)).ToList();
        var zakupyIds = ids.Select(i => new DokumentZakupuId(i)).ToList();
        var ujeciaIds = ids.Select(i => new UjecieKasoweId(i)).ToList();
        var faktury = await db.Set<Faktura>().Where(f => fakturyIds.Contains(f.Id)).Select(f => new { f.Id, f.Numer }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var zakupy = await db.Set<DokumentZakupu>().Where(d => zakupyIds.Contains(d.Id)).Select(d => new { d.Id, d.NumerObcy }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var ujecia = await db.Set<UjecieKasowe>().Where(u => ujeciaIds.Contains(u.Id)).Select(u => new { u.Id, u.Numer, u.DokumentId, u.Rodzaj }).ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return faktury.Select(f => (Id: f.Id.Value, Dokument: new DokumentRekordu(f.Numer ?? string.Empty, $"/faktury/{f.Id.Value}")))
            .Concat(zakupy.Select(d => (d.Id.Value, new DokumentRekordu(d.NumerObcy, $"/zakupy/{d.Id.Value}"))))
            .Concat(ujecia.Select(u => (u.Id.Value, new DokumentRekordu(u.Numer, $"/{(u.Rodzaj == RodzajRozrachunku.Naleznosc ? "faktury" : "zakupy")}/{u.DokumentId}"))))
            .ToDictionary(x => x.Item1, x => x.Item2);
    }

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
