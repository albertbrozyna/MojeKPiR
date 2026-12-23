using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Rozrachunki;

internal sealed class PismoWindykacyjneConfiguration : IEntityTypeConfiguration<PismoWindykacyjne>
{
    public void Configure(EntityTypeBuilder<PismoWindykacyjne> builder)
    {
        builder.ToTable("pisma_windykacyjne");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rodzaj).HasMaxLength(64);
        builder.Property(x => x.Numer).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.WierzycielNazwa).HasMaxLength(Faktura.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.WierzycielNip).HasMaxLength(50);
        builder.Property(x => x.WierzycielAdres).HasMaxLength(PismoWindykacyjne.MaksymalnaDlugoscAdresu);
        builder.Property(x => x.DluznikNazwa).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.DluznikNip).HasMaxLength(50);
        builder.Property(x => x.DluznikAdres).HasMaxLength(PismoWindykacyjne.MaksymalnaDlugoscAdresu);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.RodzajOdsetek).HasMaxLength(64);
        builder.Property(x => x.Tresc).HasMaxLength(PismoWindykacyjne.MaksymalnaDlugoscTresci);
        builder.Property(x => x.Jezyk).HasMaxLength(16);
        builder.Property(x => x.Zaleglosc).HasPrecision(18, 2);
        builder.Property(x => x.Odsetki).HasPrecision(18, 2);
        builder.Property(x => x.Rekompensata).HasPrecision(18, 2);
        builder.Property(x => x.Razem).HasPrecision(18, 2);
        builder.Property(x => x.PowodAnulowania).HasMaxLength(PismoWindykacyjne.MaksymalnaDlugoscPowodu);
        builder.Property<List<PozycjaPisma>>("_pozycje").HasColumnName("pozycje").HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
            s => JsonSerializer.Deserialize<List<PozycjaPisma>>(s, (JsonSerializerOptions?)null)!,
            new ValueComparer<List<PozycjaPisma>>((a, b) => a!.SequenceEqual(b!), v => v.Count, v => v.ToList()));
        builder.Ignore(x => x.Pozycje);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.DataWystawienia, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.KontrahentId });
        builder.HasIndex(x => new { x.TenantId, x.Rodzaj, x.Numer }).IsUnique().HasDatabaseName("ux_pisma_windykacyjne_numer");
    }
}

internal sealed class WysylkaPismaConfiguration : IEntityTypeConfiguration<WysylkaPisma>
{
    public void Configure(EntityTypeBuilder<WysylkaPisma> builder)
    {
        builder.ToTable("pisma_windykacyjne_wysylki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Adres).HasMaxLength(WysylkaFaktury.MaksymalnaDlugoscAdresu);
        builder.Property(x => x.Temat).HasMaxLength(WysylkaFaktury.MaksymalnaDlugoscTematu);
        builder.Property(x => x.Tresc).HasMaxLength(WysylkaFaktury.MaksymalnaDlugoscTresci);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.KodBledu).HasMaxLength(64);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<PismoWindykacyjne>().WithMany().HasForeignKey(x => x.PismoId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.PismoId, x.ZleconoO });
    }
}

internal sealed class WindykacjaRepository(AppDbContext db) : IWindykacjaRepository
{
    public void Add(PismoWindykacyjne pismo) => db.Set<PismoWindykacyjne>().Add(pismo);

    public void Add(WysylkaPisma wysylka) => db.Set<WysylkaPisma>().Add(wysylka);

    public async Task<PismoWindykacyjne?> PismoAsync(PismoWindykacyjneId id, CancellationToken cancellationToken) =>
        await db.Set<PismoWindykacyjne>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PismoWindykacyjne>> NotyAsync(Guid? kontrahentId, string? nazwa, CancellationToken cancellationToken) =>
        await db.Set<PismoWindykacyjne>().AsNoTracking()
            .Where(p => p.NaliczaObciazenie && !p.Anulowane && p.KontrahentId == kontrahentId && (kontrahentId != null || p.DluznikNazwa == nazwa))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PismoWindykacyjne>> SzukajAsync(KryteriaPism kryteria, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kryteria);
        var c = kryteria;
        var q = db.Set<PismoWindykacyjne>().AsNoTracking();
        if (!string.IsNullOrEmpty(c.Rodzaj))
        {
            q = q.Where(p => p.Rodzaj == c.Rodzaj);
        }

        if (c.KontrahentId is { } kontrahent)
        {
            q = q.Where(p => p.KontrahentId == kontrahent);
        }

        if (c.Anulowane is { } anulowane)
        {
            q = q.Where(p => p.Anulowane == anulowane);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = RozrachunkiRepository.Wzorzec(c.Fraza);
            q = q.Where(p => EF.Functions.ILike(p.Numer, wzorzec) || EF.Functions.ILike(p.DluznikNazwa, wzorzec) || (p.DluznikNip != null && EF.Functions.ILike(p.DluznikNip, wzorzec)));
        }

        var uporzadkowane = (c.Sortowanie, c.Malejaco) switch
        {
            ("terminZaplaty", false) => q.OrderBy(p => p.TerminZaplaty).ThenBy(p => p.Id),
            ("terminZaplaty", true) => q.OrderByDescending(p => p.TerminZaplaty).ThenByDescending(p => p.Id),
            ("razem", false) => q.OrderBy(p => p.Razem).ThenBy(p => p.Id),
            ("razem", true) => q.OrderByDescending(p => p.Razem).ThenByDescending(p => p.Id),
            (_, false) => q.OrderBy(p => p.DataWystawienia).ThenBy(p => p.Id),
            _ => q.OrderByDescending(p => p.DataWystawienia).ThenByDescending(p => p.Id),
        };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<WysylkaPisma?> WysylkaAsync(WysylkaPismaId id, CancellationToken cancellationToken) =>
        await db.Set<WysylkaPisma>().FirstOrDefaultAsync(w => w.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WysylkaPisma>> WysylkiAsync(PismoWindykacyjneId pismo, int limit, CancellationToken cancellationToken) =>
        await db.Set<WysylkaPisma>().AsNoTracking().Where(w => w.PismoId == pismo).OrderByDescending(w => w.ZleconoO).ThenBy(w => w.Id).Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
