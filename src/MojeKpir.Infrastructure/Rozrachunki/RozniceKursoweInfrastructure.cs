using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Rozrachunki;

internal sealed class RoznicaKursowaConfiguration : IEntityTypeConfiguration<RoznicaKursowa>
{
    public void Configure(EntityTypeBuilder<RoznicaKursowa> builder)
    {
        builder.ToTable("roznice_kursowe");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Numer).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.Przypisano).HasPrecision(18, 2);
        builder.Property(x => x.Udzial).HasPrecision(7, 6);
        builder.Property(x => x.KwotaWaluty).HasPrecision(18, 2);
        builder.Property(x => x.KursDokumentu).HasPrecision(18, 6);
        builder.Property(x => x.KursZaplaty).HasPrecision(18, 6);
        builder.Property(x => x.TabelaNbp).HasMaxLength(32);
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Platnosc>().WithMany().HasForeignKey(x => x.PlatnoscId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Rozrachunek>().WithMany().HasForeignKey(x => x.RozrachunekId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.Data, x.Id });

        // Różnicę można odwrócić tylko raz.
        builder.HasIndex(x => new { x.TenantId, x.CofaId }).IsUnique().HasDatabaseName("ux_roznice_kursowe_cofa");
    }
}

internal sealed class RozniceKursoweRepository(AppDbContext db) : IRozniceKursoweRepository
{
    public void Add(RoznicaKursowa roznica) => db.Set<RoznicaKursowa>().Add(roznica);

    public async Task<RoznicaKursowa?> GetAsync(RoznicaKursowaId id, CancellationToken cancellationToken) =>
        await db.Set<RoznicaKursowa>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RoznicaKursowa>> AktywneAsync(PlatnoscId platnoscId, RozrachunekId rozrachunekId, CancellationToken cancellationToken) =>
        await db.Set<RoznicaKursowa>().Where(r => r.PlatnoscId == platnoscId && r.RozrachunekId == rozrachunekId && !r.Cofnieta && r.CofaId == null)
            .OrderBy(r => r.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<RoznicaKursowa>> SzukajAsync(KryteriaRoznicKursowych kryteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kryteria);
        var c = kryteria;
        var q = db.Set<RoznicaKursowa>().AsNoTracking();
        if (c.Od is { } od)
        {
            q = q.Where(r => r.Data >= od);
        }

        if (c.Do is { } @do)
        {
            q = q.Where(r => r.Data <= @do);
        }

        if (c.PlatnoscId is { } platnosc)
        {
            var id = new PlatnoscId(platnosc);
            q = q.Where(r => r.PlatnoscId == id);
        }

        if (c.RozrachunekId is { } rozrachunek)
        {
            var id = new RozrachunekId(rozrachunek);
            q = q.Where(r => r.RozrachunekId == id);
        }

        if (c.Rodzaj is { } rodzaj)
        {
            q = q.Where(r => r.Rodzaj == rodzaj);
        }

        q = c.Malejaco ? q.OrderByDescending(r => r.Data).ThenByDescending(r => r.Id) : q.OrderBy(r => r.Data).ThenBy(r => r.Id);
        return await q.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<Platnosc>> PlatnosciWalutoweAsync(DateOnly od, DateOnly @do, int limit, CancellationToken cancellationToken) =>
        await db.Set<Platnosc>().Where(p => p.Waluta != Faktura.WalutaKrajowa && !p.Anulowana && p.Data >= od && p.Data <= @do && p.Alokacje.Any())
            .OrderBy(p => p.Data).ThenBy(p => p.Id).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
}
