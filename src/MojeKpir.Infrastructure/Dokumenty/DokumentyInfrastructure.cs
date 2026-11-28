using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Dokumenty;

public static class DokumentyInfrastructureExtensions
{
    public static IServiceCollection AddDokumentyInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<ISeriaNumeracjiRepository, SeriaNumeracjiRepository>();
        services.AddScoped<ILicznikNumeracji, LicznikNumeracji>();
        return services;
    }
}

internal sealed class SeriaNumeracjiConfiguration : IEntityTypeConfiguration<SeriaNumeracji>
{
    public void Configure(EntityTypeBuilder<SeriaNumeracji> builder)
    {
        builder.ToTable("serie_numeracji");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kod).HasMaxLength(SeriaNumeracji.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Nazwa).HasMaxLength(100);
        builder.Property(x => x.Wzorzec).HasMaxLength(64);
        builder.Property(x => x.Reset).HasConversion<string>().HasMaxLength(16);
        builder.Property<List<string>>("_typyDokumentow").HasColumnName("typy_dokumentow").HasColumnType("text[]");
        builder.Ignore(x => x.TypyDokumentow);
        builder.Ignore(x => x.ParsowanyWzorzec);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Kod }).IsUnique();
    }
}

internal sealed class SeriaNumeracjiRepository(AppDbContext db) : ISeriaNumeracjiRepository
{
    public void Add(SeriaNumeracji seria) => db.Set<SeriaNumeracji>().Add(seria);

    public async Task<SeriaNumeracji?> GetAsync(SeriaNumeracjiId id, CancellationToken cancellationToken) =>
        await db.Set<SeriaNumeracji>().FirstOrDefaultAsync(s => s.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<SeriaNumeracji>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<SeriaNumeracji>().ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Liczniki w tabeli <c>serie_numeracji_liczniki</c> (PK tenant, seria, okres; poza modelem EF, bo to czysto techniczny stan).
/// <c>INSERT … ON CONFLICT DO UPDATE … RETURNING</c> blokuje wiersz do końca transakcji, więc równoległe zatwierdzenia są szeregowane,
/// a rollback wycofuje zwiększenie (brak luk).
/// </summary>
internal sealed class LicznikNumeracji(AppDbContext db, ITenantContext tenant) : ILicznikNumeracji
{
    public async Task<long> NastepnyAsync(SeriaNumeracjiId seria, string okres, CancellationToken cancellationToken)
    {
        var tenantId = (tenant.Current ?? throw new InvalidOperationException("Brak kontekstu tenanta.")).Value;
        var wynik = await db.Database.SqlQuery<long>(
            $"""
            INSERT INTO serie_numeracji_liczniki (tenant_id, seria_id, okres, ostatni_numer)
            VALUES ({tenantId}, {seria.Value}, {okres}, 1)
            ON CONFLICT (tenant_id, seria_id, okres) DO UPDATE SET ostatni_numer = serie_numeracji_liczniki.ostatni_numer + 1
            RETURNING ostatni_numer AS "Value"
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return wynik.Single();
    }

    public async Task<long> OstatniAsync(SeriaNumeracjiId seria, string okres, CancellationToken cancellationToken)
    {
        var tenantId = (tenant.Current ?? throw new InvalidOperationException("Brak kontekstu tenanta.")).Value;
        var wynik = await db.Database.SqlQuery<long>(
            $"""
            SELECT ostatni_numer AS "Value" FROM serie_numeracji_liczniki
            WHERE tenant_id = {tenantId} AND seria_id = {seria.Value} AND okres = {okres}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return wynik.SingleOrDefault();
    }
}
