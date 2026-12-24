using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Ksef;
using MojeKpir.Domain.Ksef;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Ksef;

internal sealed class CertyfikatOfflineKsefConfiguration : IEntityTypeConfiguration<CertyfikatOfflineKsef>
{
    public void Configure(EntityTypeBuilder<CertyfikatOfflineKsef> builder)
    {
        builder.ToTable("ksef_certyfikaty_offline");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.NumerSeryjny).HasMaxLength(64);
        builder.ComplexProperty(x => x.Opis, p =>
        {
            p.Property(x => x.Odcisk).HasMaxLength(64);
            p.Property(x => x.Podmiot).HasMaxLength(500);
        });
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Srodowisko }).IsUnique().HasDatabaseName("ux_ksef_certyfikaty_offline_srodowisko");
    }
}

internal sealed class KomunikatKsefConfiguration : IEntityTypeConfiguration<KomunikatKsef>
{
    public void Configure(EntityTypeBuilder<KomunikatKsef> builder)
    {
        builder.ToTable("ksef_komunikaty");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Od).HasColumnName("od_dnia");
        builder.Property(x => x.Do).HasColumnName("do_dnia");
        builder.Property(x => x.Podstawa).HasMaxLength(KomunikatKsef.MaksPodstawy);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Od });
    }
}

internal sealed class FakturaOfflineConfiguration : IEntityTypeConfiguration<FakturaOffline>
{
    public void Configure(EntityTypeBuilder<FakturaOffline> builder)
    {
        builder.ToTable("ksef_offline");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.NumerFaktury).HasMaxLength(256);
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Tryb).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(FakturaOffline.MaksUzasadnienia);
        builder.Property(x => x.SkrotPierwotny).HasMaxLength(44);
        builder.Property(x => x.AdresCertyfikatu).HasMaxLength(FakturaOffline.MaksAdresu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<WysylkaKsef>().WithMany().HasForeignKey(x => x.WysylkaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<KomunikatKsef>().WithMany().HasForeignKey(x => x.KomunikatId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.FakturaId, x.Srodowisko }).IsUnique().HasDatabaseName("ux_ksef_offline_faktura");
        builder.HasIndex(x => new { x.TenantId, x.Termin });
    }
}

internal sealed class KsefOfflineRepository(AppDbContext db) : IKsefOfflineRepository
{
    public void Add(CertyfikatOfflineKsef certyfikat) => db.Set<CertyfikatOfflineKsef>().Add(certyfikat);

    public void Remove(CertyfikatOfflineKsef certyfikat) => db.Set<CertyfikatOfflineKsef>().Remove(certyfikat);

    public void Add(KomunikatKsef komunikat) => db.Set<KomunikatKsef>().Add(komunikat);

    public void Add(FakturaOffline faktura) => db.Set<FakturaOffline>().Add(faktura);

    public async Task<CertyfikatOfflineKsef?> CertyfikatAsync(SrodowiskoKsef srodowisko, CancellationToken cancellationToken) =>
        await db.Set<CertyfikatOfflineKsef>().SingleOrDefaultAsync(c => c.Srodowisko == srodowisko, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<KomunikatKsef>> KomunikatyAsync(CancellationToken cancellationToken) =>
        await db.Set<KomunikatKsef>().AsNoTracking().OrderByDescending(k => k.Od).ThenByDescending(k => k.WprowadzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<KomunikatKsef?> KomunikatAsync(KomunikatKsefId id, CancellationToken cancellationToken) =>
        await db.Set<KomunikatKsef>().FirstOrDefaultAsync(k => k.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<bool> KomunikatUzytyAsync(KomunikatKsefId id, CancellationToken cancellationToken) =>
        await db.Set<FakturaOffline>().AnyAsync(f => f.KomunikatId == id, cancellationToken).ConfigureAwait(false);

    public async Task<FakturaOffline?> FakturaAsync(FakturaOfflineId id, CancellationToken cancellationToken) =>
        await db.Set<FakturaOffline>().FirstOrDefaultAsync(f => f.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<FakturaOffline?> PoFakturzeAsync(SrodowiskoKsef srodowisko, Guid fakturaId, CancellationToken cancellationToken) =>
        await db.Set<FakturaOffline>().FirstOrDefaultAsync(f => f.FakturaId == fakturaId && f.Srodowisko == srodowisko, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<(FakturaOffline Faktura, WysylkaKsef Wysylka)>> SzukajAsync(KryteriaFakturOffline kryteria, CancellationToken cancellationToken)
    {
        var faktury = db.Set<FakturaOffline>().AsNoTracking();
        if (kryteria.Status is { } s)
        {
            faktury = faktury.Where(f => f.Status == s);
        }

        // Najpierw to, co wymaga dosłania, od najbliższego terminu; dalej zakończone od najnowszych.
        var wiersze = await faktury
            .OrderBy(f => f.Status == StatusFakturyOffline.Przyjeta || f.Status == StatusFakturyOffline.Zwolniona)
            .ThenBy(f => f.Status == StatusFakturyOffline.Przyjeta || f.Status == StatusFakturyOffline.Zwolniona ? null : f.Termin)
            .ThenByDescending(f => f.WystawionoO).ThenByDescending(f => f.Id)
            .Skip(kryteria.Pominiecie).Take(kryteria.Limit + 1)
            .Select(f => new { Faktura = f, Wysylka = db.Set<WysylkaKsef>().First(w => w.Id == f.WysylkaId) })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. wiersze.Select(x => (x.Faktura, x.Wysylka))];
    }

    public async Task<IReadOnlyList<(FakturaOffline Faktura, WysylkaKsef Wysylka)>> NiezakonczoneAsync(CancellationToken cancellationToken)
    {
        var wiersze = await db.Set<FakturaOffline>().Where(f => f.Status != StatusFakturyOffline.Przyjeta)
            .Join(db.Set<WysylkaKsef>(), f => f.WysylkaId, w => w.Id, (f, w) => new { Faktura = f, Wysylka = w })
            .OrderBy(x => x.Faktura.Termin).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. wiersze.Select(x => (x.Faktura, x.Wysylka))];
    }

    public async Task<IReadOnlyList<(DateOnly Termin, int Razem, int Nieprzeslane)>> TerminyAsync(DateOnly od, DateOnly @do, CancellationToken cancellationToken)
    {
        var wiersze = await db.Set<FakturaOffline>().Where(f => f.Termin >= od && f.Termin <= @do)
            .GroupBy(f => f.Termin!.Value)
            .Select(g => new { Termin = g.Key, Razem = g.Count(), Przeslane = g.Count(f => f.Status == StatusFakturyOffline.Przyjeta || f.Status == StatusFakturyOffline.Oczekuje) })
            .OrderBy(x => x.Termin).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. wiersze.Select(x => (x.Termin, x.Razem, x.Razem - x.Przeslane))];
    }
}
