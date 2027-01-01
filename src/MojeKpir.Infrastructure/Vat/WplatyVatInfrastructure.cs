using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Vat;
using MojeKpir.Domain.Vat;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Vat;

internal sealed class WplataVatConfiguration : IEntityTypeConfiguration<WplataVat>
{
    public void Configure(EntityTypeBuilder<WplataVat> builder)
    {
        builder.ToTable("vat_wplaty");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Okres).HasMaxLength(7).IsRequired();
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.Opis).HasMaxLength(WplataVat.MaksymalnaDlugoscOpisu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Data, x.Id });
    }
}

internal sealed class WplatyVatRepository(AppDbContext db) : IWplatyVatRepository
{
    public void Add(WplataVat wplata) => db.Set<WplataVat>().Add(wplata);

    public void Remove(WplataVat wplata) => db.Set<WplataVat>().Remove(wplata);

    public async Task<WplataVat?> GetAsync(WplataVatId id, CancellationToken cancellationToken) =>
        await db.Set<WplataVat>().FirstOrDefaultAsync(w => w.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WplataVat>> WszystkieAsync(CancellationToken cancellationToken) =>
        await db.Set<WplataVat>().AsNoTracking().OrderBy(w => w.Data).ThenBy(w => w.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
}
