using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Domain.Tenancy;

namespace MojeKpir.Infrastructure.Tenancy;

internal sealed class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("tenants");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UtworzonoPrzez).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(Tenant.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(x => x.DomainEvents);
    }
}

internal sealed class CzlonkostwoConfiguration : IEntityTypeConfiguration<Czlonkostwo>
{
    public void Configure(EntityTypeBuilder<Czlonkostwo> builder)
    {
        builder.ToTable("czlonkostwa");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property<List<Guid>>("_role").HasColumnName("role_ids").HasColumnType("uuid[]");
        builder.Ignore(x => x.Role);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.UserId }).IsUnique();
        builder.HasIndex(x => x.UserId);
    }
}

internal sealed class RolaConfiguration : IEntityTypeConfiguration<Rola>
{
    public void Configure(EntityTypeBuilder<Rola> builder)
    {
        builder.ToTable("role");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(Rola.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Opis).HasMaxLength(500);
        builder.Property(x => x.KodSzablonu).HasMaxLength(32);
        builder.Property<List<string>>("_uprawnienia").HasColumnName("uprawnienia").HasColumnType("text[]");
        builder.Ignore(x => x.Uprawnienia);
        builder.Ignore(x => x.JestSystemowa);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Nazwa }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.KodSzablonu }).IsUnique().HasFilter("kod_szablonu IS NOT NULL");
    }
}

internal sealed class ZaproszenieConfiguration : IEntityTypeConfiguration<Zaproszenie>
{
    public void Configure(EntityTypeBuilder<Zaproszenie> builder)
    {
        builder.ToTable("zaproszenia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Rola).IsRequired();
        builder.Property(x => x.ZaproszonoPrzez).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.TokenHash).HasMaxLength(64);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TokenHash).IsUnique();
    }
}
