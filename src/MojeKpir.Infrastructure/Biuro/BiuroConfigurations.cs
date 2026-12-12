using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Domain.Biuro;

namespace MojeKpir.Infrastructure.Biuro;

internal sealed class BiuroConfiguration : IEntityTypeConfiguration<Domain.Biuro.Biuro>
{
    public void Configure(EntityTypeBuilder<Domain.Biuro.Biuro> builder)
    {
        builder.ToTable("biura");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Nazwa).HasMaxLength(Domain.Biuro.Biuro.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.UtworzonoPrzez).IsRequired();
        builder.Ignore(x => x.DomainEvents);
    }
}

internal sealed class CzlonekBiuraConfiguration : IEntityTypeConfiguration<CzlonekBiura>
{
    public void Configure(EntityTypeBuilder<CzlonekBiura> builder)
    {
        builder.ToTable("biuro_czlonkowie");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.Rola).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property<List<Guid>>("_grupy").HasColumnName("grupy_ids").HasColumnType("uuid[]");
        builder.Ignore(x => x.Grupy);
        builder.Ignore(x => x.JestAktywny);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Domain.Biuro.Biuro>().WithMany().HasForeignKey(x => x.BiuroId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.BiuroId, x.UserId }).IsUnique();
        builder.HasIndex(x => x.UserId);
    }
}

internal sealed class GrupaBiuraConfiguration : IEntityTypeConfiguration<GrupaBiura>
{
    public void Configure(EntityTypeBuilder<GrupaBiura> builder)
    {
        builder.ToTable("biuro_grupy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Nazwa).HasMaxLength(GrupaBiura.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Opis).HasMaxLength(500);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Domain.Biuro.Biuro>().WithMany().HasForeignKey(x => x.BiuroId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.BiuroId, x.Nazwa }).IsUnique();
    }
}

internal sealed class ZaproszenieBiuraConfiguration : IEntityTypeConfiguration<ZaproszenieBiura>
{
    public void Configure(EntityTypeBuilder<ZaproszenieBiura> builder)
    {
        builder.ToTable("biuro_zaproszenia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Email).HasMaxLength(320);
        builder.Property(x => x.Rola).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.TokenHash).HasMaxLength(128);
        builder.Property(x => x.ZaproszonoPrzez).IsRequired();
        builder.Property(x => x.ZaakceptowalUser);
        builder.Property<List<Guid>>("_grupy").HasColumnName("grupy_ids").HasColumnType("uuid[]");
        builder.Ignore(x => x.Grupy);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<Domain.Biuro.Biuro>().WithMany().HasForeignKey(x => x.BiuroId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.TokenHash).IsUnique();
        builder.HasIndex(x => x.BiuroId);
    }
}

internal sealed class PowiazanieBiuroKlientConfiguration : IEntityTypeConfiguration<PowiazanieBiuroKlient>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<PowiazanieBiuroKlient> builder)
    {
        builder.ToTable("biuro_powiazania");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.BiuroNazwa).HasMaxLength(Domain.Biuro.Biuro.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.KlientNazwa).HasMaxLength(200);
        builder.Property(x => x.ZainicjowalUser).IsRequired();
        builder.Property(x => x.OdwolalUser);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.ZainicjowalStrona).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.OdwolalStrona).HasConversion<string>().HasMaxLength(16);
        builder.Property<List<DozwolonaRola>>("_dozwoloneRole").HasColumnName("dozwolone_role").HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, Json),
                v => JsonSerializer.Deserialize<List<DozwolonaRola>>(v, Json) ?? new List<DozwolonaRola>(),
                new ValueComparer<List<DozwolonaRola>>(
                    (a, b) => a != null && b != null && a.SequenceEqual(b),
                    v => v.Aggregate(0, (h, r) => HashCode.Combine(h, r.RolaId)),
                    v => v.ToList()));
        builder.Ignore(x => x.DozwoloneRole);
        builder.Ignore(x => x.JestAktywne);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId);
        builder.HasIndex(x => x.BiuroId);
    }
}

internal sealed class DostepKlientaConfiguration : IEntityTypeConfiguration<DostepKlienta>
{
    public void Configure(EntityTypeBuilder<DostepKlienta> builder)
    {
        builder.ToTable("biuro_dostepy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.PodmiotTyp).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.PrzyznalUser).IsRequired();
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.PowiazanieId, x.PodmiotTyp, x.PodmiotId, x.RolaId }).IsUnique();
        builder.HasIndex(x => x.TenantId);
        builder.HasIndex(x => x.BiuroId);
    }
}
