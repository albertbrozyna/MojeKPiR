using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Ksef;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Ksef;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Ksef;

internal sealed class ImportKsefConfiguration : IEntityTypeConfiguration<ImportKsef>
{
    public void Configure(EntityTypeBuilder<ImportKsef> builder)
    {
        builder.ToTable("ksef_importy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Nip).HasMaxLength(10);
        builder.Property(x => x.DomyslnaKategoria).HasMaxLength(ImportKsef.MaksKategorii);
        builder.Property(x => x.OpisBledu).HasMaxLength(ImportKsef.MaksOpisuBledu);
        builder.Ignore(x => x.DomainEvents);
        builder.Property(x => x.Zakres).HasConversion<string>().HasMaxLength(16).HasDefaultValue(ZakresImportuKsef.Zakup).HasSentinel((ZakresImportuKsef)0);
        builder.HasIndex(x => new { x.TenantId, x.Srodowisko, x.Zakres }).IsUnique().HasDatabaseName("ux_ksef_importy_srodowisko");
    }
}

internal sealed class FakturaZakupuKsefConfiguration : IEntityTypeConfiguration<FakturaZakupuKsef>
{
    public void Configure(EntityTypeBuilder<FakturaZakupuKsef> builder)
    {
        builder.ToTable("ksef_zakupy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Srodowisko).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.StatusPliku).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.NumerKsef).HasMaxLength(MetadaneFakturyKsef.MaksNumeruKsef);
        builder.Property(x => x.NumerFaktury).HasMaxLength(MetadaneFakturyKsef.MaksNumeruFaktury);
        builder.Property(x => x.SprzedawcaNip).HasMaxLength(10);
        builder.Property(x => x.SprzedawcaNazwa).HasMaxLength(MetadaneFakturyKsef.MaksNazwy);
        builder.Property(x => x.Netto).HasPrecision(18, 2);
        builder.Property(x => x.Vat).HasPrecision(18, 2);
        builder.Property(x => x.Brutto).HasPrecision(18, 2);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.Rodzaj).HasMaxLength(16);
        builder.Property(x => x.KodSystemowy).HasMaxLength(32);
        builder.Property(x => x.Skrot).HasMaxLength(MetadaneFakturyKsef.DlugoscSkrotu);
        builder.Property(x => x.Problem).HasMaxLength(16);
        builder.Property(x => x.OpisProblemu).HasMaxLength(FakturaZakupuKsef.MaksOpisu);
        builder.Property(x => x.Powod).HasMaxLength(FakturaZakupuKsef.MaksPowodu);
        builder.Ignore(x => x.CzyKorekta);
        builder.Ignore(x => x.DomainEvents);

        // Ostatnia zapora przed dublem: numer KSeF raz na firmę i środowisko, także przy dwóch równoczesnych przebiegach.
        builder.HasIndex(x => new { x.TenantId, x.Srodowisko, x.NumerKsef }).IsUnique().HasDatabaseName("ux_ksef_zakupy_numer");
        builder.HasIndex(x => new { x.TenantId, x.DokumentId }).HasFilter("dokument_id IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.NastepnaProbaO }).HasFilter("nastepna_proba_o IS NOT NULL");
        builder.HasIndex(x => new { x.TenantId, x.DataNadania });
    }
}

internal sealed class PlikFakturyZakupuKsefConfiguration : IEntityTypeConfiguration<PlikFakturyZakupuKsef>
{
    public void Configure(EntityTypeBuilder<PlikFakturyZakupuKsef> builder)
    {
        builder.ToTable("ksef_zakupy_pliki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Skrot).HasMaxLength(MetadaneFakturyKsef.DlugoscSkrotu);
        builder.Property(x => x.Tresc).HasColumnType("bytea");
        builder.HasOne<FakturaZakupuKsef>().WithMany().HasForeignKey(x => x.FakturaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.FakturaId).IsUnique().HasDatabaseName("ux_ksef_zakupy_pliki_faktura");
    }
}

internal sealed class KsefZakupyRepository(AppDbContext db) : IKsefZakupyRepository
{
    public void Add(ImportKsef import) => db.Set<ImportKsef>().Add(import);

    public void Add(FakturaZakupuKsef faktura) => db.Set<FakturaZakupuKsef>().Add(faktura);

    public void Add(PlikFakturyZakupuKsef plik) => db.Set<PlikFakturyZakupuKsef>().Add(plik);

    public Task<ImportKsef?> ImportAsync(SrodowiskoKsef srodowisko, CancellationToken cancellationToken) => ImportAsync(srodowisko, ZakresImportuKsef.Zakup, cancellationToken);

    public async Task<ImportKsef?> ImportAsync(SrodowiskoKsef srodowisko, ZakresImportuKsef zakres, CancellationToken cancellationToken) =>
        await db.Set<ImportKsef>().SingleOrDefaultAsync(i => i.Srodowisko == srodowisko && i.Zakres == zakres, cancellationToken).ConfigureAwait(false);

    public async Task<FakturaZakupuKsef?> FakturaAsync(FakturaZakupuKsefId id, CancellationToken cancellationToken) =>
        await db.Set<FakturaZakupuKsef>().FirstOrDefaultAsync(f => f.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FakturaZakupuKsef>> PoDokumencieAsync(Guid dokumentId, CancellationToken cancellationToken) =>
        await db.Set<FakturaZakupuKsef>().Where(f => f.DokumentId == dokumentId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlySet<string>> ZnaneNumeryAsync(SrodowiskoKsef srodowisko, IReadOnlyCollection<string> numery, CancellationToken cancellationToken) =>
        await db.Set<FakturaZakupuKsef>().Where(f => f.Srodowisko == srodowisko && numery.Contains(f.NumerKsef)).Select(f => f.NumerKsef).ToHashSetAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FakturaZakupuKsef>> SzukajAsync(KryteriaZakupowKsef kryteria, CancellationToken cancellationToken)
    {
        var q = db.Set<FakturaZakupuKsef>().AsNoTracking();
        if (kryteria.Status is { } s)
        {
            q = q.Where(f => f.Status == s);
        }

        if (kryteria.Srodowisko is { } e)
        {
            q = q.Where(f => f.Srodowisko == e);
        }

        if (kryteria.Od is { } od)
        {
            q = q.Where(f => f.DataNadania >= od);
        }

        if (kryteria.PrzedDniem is { } przed)
        {
            q = q.Where(f => f.DataNadania < przed);
        }

        if (kryteria.Fraza is { } fraza)
        {
            var wzorzec = $"%{fraza.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            q = q.Where(f => EF.Functions.ILike(f.NumerFaktury, wzorzec, "\\") || EF.Functions.ILike(f.NumerKsef, wzorzec, "\\") || f.SprzedawcaNip == fraza
                || (f.SprzedawcaNazwa != null && EF.Functions.ILike(f.SprzedawcaNazwa, wzorzec, "\\")));
        }

        return await q.OrderByDescending(f => f.DataNadania).ThenByDescending(f => f.Id).Skip(kryteria.Pominiecie).Take(kryteria.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> LiczbaAsync(SrodowiskoKsef srodowisko, StatusFakturyZakupuKsef status, CancellationToken cancellationToken) =>
        await db.Set<FakturaZakupuKsef>().CountAsync(f => f.Srodowisko == srodowisko && f.Status == status, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<FakturaZakupuKsef>> DoPobraniaAsync(SrodowiskoKsef srodowisko, DateTimeOffset teraz, int limit, CancellationToken cancellationToken) =>
        await db.Set<FakturaZakupuKsef>().Where(f => f.Srodowisko == srodowisko && f.NastepnaProbaO <= teraz).OrderBy(f => f.NastepnaProbaO).ThenBy(f => f.DataZapisu).ThenBy(f => f.Id).Take(limit)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DateTimeOffset?> NajblizszyPlikAsync(SrodowiskoKsef srodowisko, CancellationToken cancellationToken) =>
        await db.Set<FakturaZakupuKsef>().Where(f => f.Srodowisko == srodowisko).MinAsync(f => f.NastepnaProbaO, cancellationToken).ConfigureAwait(false);

    public async Task<byte[]?> TrescAsync(FakturaZakupuKsefId id, CancellationToken cancellationToken) =>
        await db.Set<PlikFakturyZakupuKsef>().Where(p => p.FakturaId == id).Select(p => p.Tresc).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<DokumentZakupu?> DokumentAsync(Guid dokumentId, CancellationToken cancellationToken) =>
        await db.Set<DokumentZakupu>().FirstOrDefaultAsync(d => d.Id == new DokumentZakupuId(dokumentId) && d.Status != StatusDokumentuZakupu.Anulowany, cancellationToken).ConfigureAwait(false);

    public async Task<DokumentZakupu?> WprowadzonyAsync(FakturaZakupuKsef faktura, CancellationToken cancellationToken)
    {
        var numer = DokumentZakupu.NormalizujNumer(faktura.NumerFaktury);
        var nip = DokumentZakupu.NormalizujNip(faktura.SprzedawcaNip);
        var dokumenty = await db.Set<DokumentZakupu>().Where(d => d.Status != StatusDokumentuZakupu.Anulowany
                && (d.NumerKsef == faktura.NumerKsef || (d.DostawcaNip == nip && d.NumerNormalny == numer && d.Rok == faktura.DataWystawienia.Year && d.NumerKsef == null)))
            .OrderBy(d => d.Id).Take(20).ToListAsync(cancellationToken).ConfigureAwait(false);
        return dokumenty.FirstOrDefault(d => d.NumerKsef == faktura.NumerKsef) ?? dokumenty.FirstOrDefault();
    }
}
