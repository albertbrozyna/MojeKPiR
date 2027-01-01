using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Wyglad;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.Wyglad;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Wyglad;

public static class WygladInfrastructureExtensions
{
    public static IServiceCollection AddWygladInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IWygladRepository, WygladRepository>();
        return services;
    }
}

internal sealed class WygladUzytkownikaConfiguration : IEntityTypeConfiguration<WygladUzytkownika>
{
    public void Configure(EntityTypeBuilder<WygladUzytkownika> builder)
    {
        builder.ToTable("wyglad_uzytkownika");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.Tryb).HasMaxLength(ReguliWygladu.MaksKod);
        builder.Property(x => x.Paleta).HasMaxLength(ReguliWygladu.MaksKod);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("ux_wyglad_uzytkownika_user");
    }
}

internal sealed class WygladFirmyConfiguration : IEntityTypeConfiguration<WygladFirmy>
{
    public void Configure(EntityTypeBuilder<WygladFirmy> builder)
    {
        builder.ToTable("wyglad_firmy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Paleta).HasMaxLength(ReguliWygladu.MaksKod);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_wyglad_firmy_tenant");
    }
}

internal sealed class WygladRepository(AppDbContext db) : IWygladRepository
{
    public async Task<WygladUzytkownika?> UzytkownikaAsync(UserId user, CancellationToken cancellationToken) =>
        await db.Set<WygladUzytkownika>().FirstOrDefaultAsync(w => w.UserId == user, cancellationToken).ConfigureAwait(false);

    public async Task<WygladFirmy?> FirmyAsync(CancellationToken cancellationToken) => await db.Set<WygladFirmy>().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public void Add(WygladUzytkownika wyglad) => db.Set<WygladUzytkownika>().Add(wyglad);

    public void Add(WygladFirmy wyglad) => db.Set<WygladFirmy>().Add(wyglad);

    public void Remove(WygladUzytkownika wyglad) => db.Set<WygladUzytkownika>().Remove(wyglad);

    public void Remove(WygladFirmy wyglad) => db.Set<WygladFirmy>().Remove(wyglad);
}
