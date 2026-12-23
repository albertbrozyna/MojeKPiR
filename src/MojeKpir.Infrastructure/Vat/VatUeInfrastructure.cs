using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Vat.Ue;
using MojeKpir.Domain.Vat;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Vat;

internal sealed class InformacjaVatUeConfiguration : IEntityTypeConfiguration<InformacjaVatUe>
{
    public void Configure(EntityTypeBuilder<InformacjaVatUe> builder)
    {
        builder.ToTable("vat_ue_informacje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Uzasadnienie).HasMaxLength(ZapisVat.MaksymalnaDlugoscUzasadnienia);
        builder.Property<List<PozycjaVatUe>>("_pozycje").HasColumnName("pozycje").HasColumnType("jsonb")
            .HasConversion(VatJson<List<PozycjaVatUe>>.Konwerter, VatJson<List<PozycjaVatUe>>.Porownywacz).IsRequired();
        builder.Ignore(x => x.Pozycje);
        builder.Ignore(x => x.DomainEvents);

        // Równoległe zatwierdzenie tego samego miesiąca: druga próba dostaje konflikt zamiast drugiej wersji.
        builder.HasIndex(x => new { x.TenantId, x.Miesiac, x.Wersja }).IsUnique().HasDatabaseName("ux_vat_ue_informacje_wersja");
    }
}

internal sealed class InformacjaVatUeRepository(AppDbContext db) : IInformacjaVatUeRepository
{
    public void Add(InformacjaVatUe informacja) => db.Set<InformacjaVatUe>().Add(informacja);

    public async Task<IReadOnlyList<InformacjaVatUe>> WersjeAsync(DateOnly odMiesiaca, DateOnly doMiesiaca, CancellationToken cancellationToken) =>
        await db.Set<InformacjaVatUe>().AsNoTracking().Where(i => i.Miesiac >= odMiesiaca && i.Miesiac <= doMiesiaca).OrderBy(i => i.Miesiac).ThenBy(i => i.Wersja)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
