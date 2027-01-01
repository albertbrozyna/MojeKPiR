using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kpir;

internal sealed class UjecieKasoweConfiguration : IEntityTypeConfiguration<UjecieKasowe>
{
    public void Configure(EntityTypeBuilder<UjecieKasowe> builder)
    {
        builder.ToTable("kpir_ujecia_kasowe");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Numer).HasMaxLength(Rozrachunek.MaksymalnaDlugoscNumeru);
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Przypisano).HasPrecision(18, 2);
        builder.Property(x => x.Przychod).HasPrecision(18, 2);
        builder.Property(x => x.Kurs).HasPrecision(18, 8);
        builder.Property(x => x.TabelaNbp).HasMaxLength(32);
        builder.Property<List<KosztUjecia>>("_koszty").HasColumnName("koszty").HasColumnType("jsonb")
            .HasConversion(JsonbLista.Konwerter<KosztUjecia>(), JsonbLista.Porownywacz<KosztUjecia>()).IsRequired();
        builder.Ignore(x => x.Koszty);
        builder.Ignore(x => x.Czesc);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Platnosc>().WithMany().HasForeignKey(x => x.PlatnoscId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Rozrachunek>().WithMany().HasForeignKey(x => x.RozrachunekId).OnDelete(DeleteBehavior.Restrict);

        // Ujęcie można odwrócić tylko raz.
        builder.HasIndex(x => new { x.TenantId, x.CofaId }).IsUnique().HasDatabaseName("ux_kpir_ujecia_kasowe_cofa");
    }
}

internal sealed class UjeciaKasoweRepository(AppDbContext db) : IUjeciaKasoweRepository
{
    public void Add(UjecieKasowe ujecie) => db.Set<UjecieKasowe>().Add(ujecie);

    public async Task<UjecieKasowe?> GetAsync(UjecieKasoweId id, CancellationToken cancellationToken) =>
        await db.Set<UjecieKasowe>().FirstOrDefaultAsync(u => u.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<UjecieKasowe>> AktywneAsync(RozrachunekId rozrachunekId, CancellationToken cancellationToken) =>
        await db.Set<UjecieKasowe>().Where(u => u.RozrachunekId == rozrachunekId && !u.Cofniete && u.CofaId == null).OrderBy(u => u.UtworzonoO)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Rozrachunek>> NiezaplaconeAsync(DateOnly wystawioneDo, CancellationToken cancellationToken) =>
        await db.Set<Rozrachunek>()
            .Where(r => r.Rodzaj == RodzajRozrachunku.Naleznosc && r.DokumentId != null && !r.Anulowany && r.Saldo > 0m && r.DataDokumentu <= wystawioneDo
                && !db.Set<UjecieKasowe>().Any(u => u.RozrachunekId == r.Id && u.PlatnoscId == null && !u.Cofniete && u.CofaId == null))
            .OrderBy(r => r.DataDokumentu).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> DokumentyRokuAsync(int rok, CancellationToken cancellationToken)
    {
        var (od, @do) = (new DateOnly(rok, 1, 1), new DateOnly(rok, 12, 31));
        var faktury = await db.Set<Faktura>()
            .Where(f => f.Status == StatusFaktury.Wystawiona && f.Rodzaj != RodzajFaktury.Proforma && f.KorygowanaFakturaId == null && f.DataWystawienia >= od && f.DataWystawienia <= @do)
            .OrderBy(f => f.DataWystawienia).Select(f => f.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var zakupy = await db.Set<DokumentZakupu>()
            .Where(d => d.Status == StatusDokumentuZakupu.Zatwierdzony && d.KorygowanyId == null && d.DataWystawienia >= od && d.DataWystawienia <= @do)
            .OrderBy(d => d.DataWystawienia).Select(d => d.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. faktury.Select(f => f.Value), .. zakupy.Select(d => d.Value)];
    }
}
