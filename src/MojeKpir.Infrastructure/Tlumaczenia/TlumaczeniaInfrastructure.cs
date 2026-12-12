using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.Tlumaczenia;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Tlumaczenia;

public static class TlumaczeniaInfrastructureExtensions
{
    public static IServiceCollection AddTlumaczeniaInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<INadpisaniaTlumaczenRepository, NadpisaniaTlumaczenRepository>();
        services.AddScoped<IJezykiRepository, JezykiRepository>();
        return services;
    }
}

internal sealed class NadpisanieTlumaczeniaConfiguration : IEntityTypeConfiguration<NadpisanieTlumaczenia>
{
    public void Configure(EntityTypeBuilder<NadpisanieTlumaczenia> builder)
    {
        builder.ToTable("tlumaczenia_nadpisania");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Jezyk).HasMaxLength(ReguliTlumaczen.MaksKodJezyka);
        builder.Property(x => x.Klucz).HasMaxLength(ReguliTlumaczen.MaksKlucz);
        builder.Property(x => x.Tekst).HasMaxLength(ReguliTlumaczen.MaksTekst);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Jezyk, x.Klucz }).IsUnique().HasDatabaseName("ux_tlumaczenia_nadpisania_klucz");
    }
}

internal sealed class JezykFirmyConfiguration : IEntityTypeConfiguration<JezykFirmy>
{
    public void Configure(EntityTypeBuilder<JezykFirmy> builder)
    {
        builder.ToTable("tlumaczenia_jezyk_firmy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Jezyk).HasMaxLength(ReguliTlumaczen.MaksKodJezyka);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("ux_tlumaczenia_jezyk_firmy_tenant");
    }
}

internal sealed class JezykUzytkownikaConfiguration : IEntityTypeConfiguration<JezykUzytkownika>
{
    public void Configure(EntityTypeBuilder<JezykUzytkownika> builder)
    {
        builder.ToTable("tlumaczenia_jezyk_uzytkownika");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.UserId).IsRequired();
        builder.Property(x => x.Jezyk).HasMaxLength(ReguliTlumaczen.MaksKodJezyka);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.UserId).IsUnique().HasDatabaseName("ux_tlumaczenia_jezyk_uzytkownika_user");
    }
}

internal sealed class NadpisaniaTlumaczenRepository(AppDbContext db) : INadpisaniaTlumaczenRepository
{
    public void Add(NadpisanieTlumaczenia nadpisanie) => db.Set<NadpisanieTlumaczenia>().Add(nadpisanie);

    public void Remove(NadpisanieTlumaczenia nadpisanie) => db.Set<NadpisanieTlumaczenia>().Remove(nadpisanie);

    public async Task<NadpisanieTlumaczenia?> GetAsync(string jezyk, string klucz, CancellationToken cancellationToken) =>
        await db.Set<NadpisanieTlumaczenia>().FirstOrDefaultAsync(n => n.Jezyk == jezyk && n.Klucz == klucz, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<NadpisanieTlumaczenia>> ListAsync(string? jezyk, CancellationToken cancellationToken) =>
        await db.Set<NadpisanieTlumaczenia>()
            .Where(n => jezyk == null || n.Jezyk == jezyk)
            .OrderBy(n => n.Jezyk).ThenBy(n => n.Klucz)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class JezykiRepository(AppDbContext db) : IJezykiRepository
{
    public async Task<JezykFirmy?> GetFirmaAsync(CancellationToken cancellationToken) =>
        await db.Set<JezykFirmy>().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public void AddFirma(JezykFirmy jezyk) => db.Set<JezykFirmy>().Add(jezyk);

    public async Task<JezykUzytkownika?> GetUzytkownikAsync(UserId user, CancellationToken cancellationToken) =>
        await db.Set<JezykUzytkownika>().FirstOrDefaultAsync(j => j.UserId == user, cancellationToken).ConfigureAwait(false);

    public void AddUzytkownik(JezykUzytkownika jezyk) => db.Set<JezykUzytkownika>().Add(jezyk);

    public void RemoveUzytkownik(JezykUzytkownika jezyk) => db.Set<JezykUzytkownika>().Remove(jezyk);
}
