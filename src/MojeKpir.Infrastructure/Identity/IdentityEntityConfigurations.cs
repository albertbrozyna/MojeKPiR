using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Domain.Identity;

namespace MojeKpir.Infrastructure.Identity;

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> builder)
    {
        builder.ToTable("identity_users");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UserName).HasMaxLength(254);
        builder.Property(x => x.NormalizedUserName).HasMaxLength(254);
        builder.Property(x => x.Email).HasMaxLength(254);
        builder.Property(x => x.NormalizedEmail).HasMaxLength(254);
        builder.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
        builder.HasIndex(x => x.NormalizedEmail).IsUnique();
        builder.HasIndex(x => x.NormalizedUserName).IsUnique();
    }
}

internal sealed class UserClaimConfiguration : IEntityTypeConfiguration<IdentityUserClaim<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserClaim<Guid>> builder)
    {
        builder.ToTable("identity_user_claims");
        builder.HasKey(x => x.Id);
    }
}

internal sealed class UserLoginConfiguration : IEntityTypeConfiguration<IdentityUserLogin<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserLogin<Guid>> builder)
    {
        builder.ToTable("identity_user_logins");
        builder.HasKey(x => new { x.LoginProvider, x.ProviderKey });
    }
}

internal sealed class UserTokenConfiguration : IEntityTypeConfiguration<IdentityUserToken<Guid>>
{
    public void Configure(EntityTypeBuilder<IdentityUserToken<Guid>> builder)
    {
        builder.ToTable("identity_user_tokens");
        builder.HasKey(x => new { x.UserId, x.LoginProvider, x.Name });
    }
}

internal sealed class SesjaUzytkownikaConfiguration : IEntityTypeConfiguration<SesjaUzytkownika>
{
    public void Configure(EntityTypeBuilder<SesjaUzytkownika> builder)
    {
        builder.ToTable("sesje_uzytkownikow");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.Kanal).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Urzadzenie).HasMaxLength(200);
        builder.Property(x => x.Nazwa).HasMaxLength(SesjaUzytkownika.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.IpUtworzenia).HasMaxLength(45);
        builder.Property(x => x.IpOstatniegoUzycia).HasMaxLength(45);
        builder.Ignore(x => x.DomainEvents);
        builder.Property(x => x.Amr).HasMaxLength(32);
        builder.Property(x => x.UchwytHash).HasMaxLength(64);
        builder.HasIndex(x => x.UchwytHash).IsUnique().HasFilter("uchwyt_hash IS NOT NULL");
        builder.HasIndex(x => x.UserId);

        builder.HasMany(x => x.Tokeny).WithOne().HasForeignKey("SesjaId").OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Tokeny).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable("refresh_tokens");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Hash).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => x.Hash).IsUnique();
        builder.Property(x => x.ZastapionyPrzez).HasConversion(
            id => id.HasValue ? id.Value.Value : (Guid?)null,
            value => value.HasValue ? new RefreshTokenId(value.Value) : (RefreshTokenId?)null);
    }
}

/// <summary>Klucz podpisu JWT (ES256); prywatny klucz chroniony przez ASP.NET Data Protection.</summary>
internal sealed class SigningKeyRecord
{
    public Guid Id { get; set; }

    public string ProtectedPrivateKey { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class SigningKeyConfiguration : IEntityTypeConfiguration<SigningKeyRecord>
{
    public void Configure(EntityTypeBuilder<SigningKeyRecord> builder)
    {
        builder.ToTable("identity_signing_keys");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
    }
}

/// <summary>Klucze ASP.NET Data Protection w bazie (wspólne dla instancji API).</summary>
internal sealed class DataProtectionKeyRecord
{
    public Guid Id { get; set; }

    public string FriendlyName { get; set; } = string.Empty;

    public string Xml { get; set; } = string.Empty;
}

internal sealed class DataProtectionKeyConfiguration : IEntityTypeConfiguration<DataProtectionKeyRecord>
{
    public void Configure(EntityTypeBuilder<DataProtectionKeyRecord> builder)
    {
        builder.ToTable("data_protection_keys");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.FriendlyName).HasMaxLength(200);
    }
}
