using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Katalog;
using MojeKpir.Domain.Katalog;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.PolaWlasne;

namespace MojeKpir.Infrastructure.Katalog;

public static class KatalogInfrastructureExtensions
{
    public static IServiceCollection AddKatalogInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IPozycjaKatalogRepository, PozycjaKatalogRepository>();
        return services;
    }
}

internal sealed class PozycjaKatalogConfiguration : IEntityTypeConfiguration<PozycjaKatalogu>
{
    public void Configure(EntityTypeBuilder<PozycjaKatalogu> builder)
    {
        builder.ToTable("pozycje_katalogu");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kod).HasMaxLength(PozycjaKatalogu.MaksymalnaDlugoscKodu);
        builder.Property(x => x.Nazwa).HasMaxLength(PozycjaKatalogu.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Jednostka).HasMaxLength(PozycjaKatalogu.MaksymalnaDlugoscJednostki);
        builder.Property(x => x.CenaNetto).HasPrecision(18, 4);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.StawkaVat).HasMaxLength(PozycjaKatalogu.MaksymalnaDlugoscStawki);
        builder.Property(x => x.StawkaRyczaltu).HasMaxLength(PozycjaKatalogu.MaksymalnaDlugoscStawki);
        builder.Property(x => x.KodGtu).HasMaxLength(PozycjaKatalogu.MaksymalnaDlugoscKoduGtu);
        builder.Property(x => x.Pkwiu).HasMaxLength(16);
        builder.Property(x => x.Cn).HasMaxLength(10);
        builder.Property(x => x.Opis).HasMaxLength(PozycjaKatalogu.MaksymalnaDlugoscOpisu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Nazwa, x.Id });
        builder.HasIndex(x => new { x.TenantId, x.UtworzonoO, x.Id });

        // Kod (SKU) unikalny w tenancie także wśród zarchiwizowanych (kod jest zapisany na dokumentach); kod jest znormalizowany do wielkich liter.
        builder.HasIndex(x => new { x.TenantId, x.Kod }).IsUnique().HasDatabaseName("ux_pozycje_katalogu_kod");
    }
}

internal sealed class PozycjaKatalogRepository(AppDbContext db) : IPozycjaKatalogRepository
{
    public void Add(PozycjaKatalogu pozycja) => db.Set<PozycjaKatalogu>().Add(pozycja);

    public async Task<PozycjaKatalogu?> GetAsync(PozycjaKataloguId id, CancellationToken cancellationToken) =>
        await db.Set<PozycjaKatalogu>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<PozycjaKatalogu?> FindByKodAsync(string kod, PozycjaKataloguId? except, CancellationToken cancellationToken) =>
        await db.Set<PozycjaKatalogu>()
            .Where(p => p.Kod == kod && (except == null || p.Id != except))
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<PozycjaKatalogu>> SearchAsync(KryteriaKatalogu c, CancellationToken cancellationToken)
    {
        var q = db.Set<PozycjaKatalogu>().WithCustomFieldFilters(db, c.PolaWlasne).Where(p => p.Zarchiwizowana == c.Zarchiwizowane);
        if (c.Rodzaj is { } rodzaj)
        {
            q = q.Where(p => p.Rodzaj == rodzaj);
        }

        if (!string.IsNullOrEmpty(c.Jednostka))
        {
            q = q.Where(p => p.Jednostka == c.Jednostka);
        }

        if (!string.IsNullOrEmpty(c.StawkaVat))
        {
            q = q.Where(p => p.StawkaVat == c.StawkaVat);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = "%" + Escape(c.Fraza) + "%";
            q = q.Where(p => EF.Functions.ILike(p.Nazwa, wzorzec) || EF.Functions.ILike(p.Kod, wzorzec) || (p.Opis != null && EF.Functions.ILike(p.Opis, wzorzec)));
        }

        var uporzadkowane = c.PolaSort is { } sortPola
            ? q.OrderByCustomField(sortPola, c.Malejaco).ThenBy(p => p.Id)
            : (c.Sortowanie, c.Malejaco) switch
            {
                ("nazwa", false) => q.OrderBy(p => p.Nazwa).ThenBy(p => p.Id),
                ("nazwa", true) => q.OrderByDescending(p => p.Nazwa).ThenByDescending(p => p.Id),
                ("kod", false) => q.OrderBy(p => p.Kod).ThenBy(p => p.Id),
                ("kod", true) => q.OrderByDescending(p => p.Kod).ThenByDescending(p => p.Id),
                ("cena", false) => q.OrderBy(p => p.CenaNetto).ThenBy(p => p.Id),
                ("cena", true) => q.OrderByDescending(p => p.CenaNetto).ThenByDescending(p => p.Id),
                (_, false) => q.OrderBy(p => p.UtworzonoO).ThenBy(p => p.Id),
                _ => q.OrderByDescending(p => p.UtworzonoO).ThenByDescending(p => p.Id),
            };
        return await uporzadkowane.Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}
