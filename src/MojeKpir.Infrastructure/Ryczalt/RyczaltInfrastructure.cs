using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ryczalt;
using MojeKpir.Infrastructure.Kpir;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Ryczalt;

public static class RyczaltInfrastructureExtensions
{
    public static IServiceCollection AddRyczaltInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IEwidencjaPrzychodowRepository, EwidencjaPrzychodowRepository>();
        services.AddScoped<IRyczaltRepository, RyczaltRepository>();
        return services;
    }
}

internal sealed class WpisEwidencjiConfiguration : IEntityTypeConfiguration<WpisEwidencji>
{
    public void Configure(EntityTypeBuilder<WpisEwidencji> builder)
    {
        builder.ToTable("ryczalt_wpisy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.NumerKsef).HasMaxLength(WpisEwidencji.MaksymalnaDlugoscNumeruKsef);
        builder.Property(x => x.NumerDowodu).HasMaxLength(WpisEwidencji.MaksymalnaDlugoscNumeru).IsRequired();
        builder.Property(x => x.KodKraju).HasMaxLength(2);
        builder.Property(x => x.IdentyfikatorKontrahenta).HasMaxLength(WpisEwidencji.MaksymalnaDlugoscIdentyfikatora);
        builder.Property(x => x.Uwagi).HasMaxLength(WpisEwidencji.MaksymalnaDlugoscUwag);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(WpisEwidencji.MaksymalnaDlugoscUzasadnienia);
        builder.Property(x => x.RegulaZrodlowa).HasMaxLength(64);
        builder.Property(x => x.Razem).HasPrecision(18, 2);
        builder.Property<Dictionary<string, decimal>>("_kwoty").HasColumnName("kwoty").HasColumnType("jsonb")
            .HasConversion(KpirJson.Converter<decimal>(), KpirJson.Comparer<decimal>()).IsRequired();
        builder.Property<Dictionary<string, decimal>>("_kolumny").HasColumnName("kolumny").HasColumnType("jsonb")
            .HasConversion(KpirJson.Converter<decimal>(), KpirJson.Comparer<decimal>()).IsRequired();
        builder.Ignore(x => x.Kwoty);
        builder.Ignore(x => x.Kolumny);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Lp }).IsUnique().HasFilter("lp IS NOT NULL").HasDatabaseName("ux_ryczalt_wpisy_lp");
        builder.HasIndex(x => new { x.TenantId, x.PowiazanyWpisId }).IsUnique().HasFilter("powiazany_wpis_id IS NOT NULL").HasDatabaseName("ux_ryczalt_wpisy_storno");
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Miesiac, x.Status });
    }
}

internal sealed class OkresEwidencjiConfiguration : IEntityTypeConfiguration<OkresEwidencji>
{
    public void Configure(EntityTypeBuilder<OkresEwidencji> builder)
    {
        builder.ToTable("ryczalt_okresy_ewidencji");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Uzasadnienie).HasMaxLength(WpisEwidencji.MaksymalnaDlugoscUzasadnienia);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Miesiac }).IsUnique();
    }
}

internal sealed class RyczaltOkresuConfiguration : IEntityTypeConfiguration<RyczaltOkresu>
{
    public void Configure(EntityTypeBuilder<RyczaltOkresu> builder)
    {
        builder.ToTable("ryczalt_zatwierdzone");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Okres).HasMaxLength(7).IsRequired();
        builder.Property(x => x.Poprzednie).HasPrecision(18, 2);
        builder.Property(x => x.Kwota).HasPrecision(18, 2);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(RyczaltOkresu.MaksymalnaDlugoscUzasadnienia);
        builder.Property(x => x.Kwoty).HasColumnType("jsonb").IsRequired().HasConversion(
            v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null), s => JsonSerializer.Deserialize<KwotyRyczaltu>(s, (JsonSerializerOptions?)null)!);
        builder.Ignore(x => x.DomainEvents);

        // Równoległe zatwierdzenie tego samego okresu: druga próba dostaje konflikt zamiast drugiej wersji.
        builder.HasIndex(x => new { x.TenantId, x.Okres, x.Wersja }).IsUnique().HasDatabaseName("ux_ryczalt_zatwierdzone_wersja");
    }
}

internal sealed class EwidencjaPrzychodowRepository(AppDbContext db, ITenantContext tenant) : IEwidencjaPrzychodowRepository
{
    public void Add(WpisEwidencji wpis) => db.Set<WpisEwidencji>().Add(wpis);

    public void Remove(WpisEwidencji wpis) => db.Set<WpisEwidencji>().Remove(wpis);

    public Task<WpisEwidencji?> GetAsync(WpisEwidencjiId id, CancellationToken cancellationToken) => db.Set<WpisEwidencji>().FirstOrDefaultAsync(w => w.Id == id, cancellationToken);

    public async Task<IReadOnlyList<WpisEwidencji>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var klucze = ids.Select(i => new WpisEwidencjiId(i)).ToList();
        return await db.Set<WpisEwidencji>().Where(w => klucze.Contains(w.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WpisEwidencji>> SzukajAsync(KryteriaEwidencji k, CancellationToken cancellationToken)
    {
        var q = db.Set<WpisEwidencji>().AsNoTracking().Where(w => w.Rok == k.Rok);
        if (k.Miesiac is { } miesiac)
        {
            q = q.Where(w => w.Miesiac == miesiac);
        }

        if (k.Status is { } status)
        {
            q = q.Where(w => w.Status == status);
        }

        if (!string.IsNullOrEmpty(k.Fraza))
        {
            var wzor = "%" + k.Fraza.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            q = q.Where(w => EF.Functions.ILike(w.NumerDowodu, wzor) || EF.Functions.ILike(w.NumerKsef!, wzor) || EF.Functions.ILike(w.IdentyfikatorKontrahenta!, wzor) || EF.Functions.ILike(w.Uwagi!, wzor));
        }

        return await q.OrderBy(w => w.Lp == null).ThenBy(w => w.Lp).ThenBy(w => w.DataPrzychodu).ThenBy(w => w.UtworzonoO).ThenBy(w => w.Id)
            .Skip(k.Pominiecie).Take(k.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WpisEwidencji>> RoboczeAsync(int rok, int miesiac, CancellationToken cancellationToken) =>
        await db.Set<WpisEwidencji>().Where(w => w.Rok == rok && w.Miesiac == miesiac && w.Status == StatusWpisuEwidencji.Roboczy).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WpisEwidencji>> ZaksiegowaneAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<WpisEwidencji>().AsNoTracking().Where(w => w.Rok == rok && w.Status == StatusWpisuEwidencji.Zaksiegowany).OrderBy(w => w.Lp)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<WpisEwidencji?> StornoDlaAsync(Guid wpisId, CancellationToken cancellationToken) =>
        db.Set<WpisEwidencji>().AsNoTracking().FirstOrDefaultAsync(w => w.PowiazanyWpisId == wpisId, cancellationToken);

    /// <summary>Licznik poza modelem EF, jak <c>kpir_lp_liczniki</c>: blokada wiersza do końca transakcji, wycofanie transakcji wycofuje numer.</summary>
    public async Task<int> NastepnaLpAsync(int rok, CancellationToken cancellationToken)
    {
        var tenantId = (tenant.Current ?? throw new InvalidOperationException("Brak kontekstu tenanta.")).Value;
        var wynik = await db.Database.SqlQuery<int>(
            $"""
            INSERT INTO ryczalt_lp_liczniki (tenant_id, rok, ostatnia_lp)
            VALUES ({tenantId}, {rok}, 1)
            ON CONFLICT (tenant_id, rok) DO UPDATE SET ostatnia_lp = ryczalt_lp_liczniki.ostatnia_lp + 1
            RETURNING ostatnia_lp AS "Value"
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return wynik.Single();
    }

    public void Add(OkresEwidencji okres) => db.Set<OkresEwidencji>().Add(okres);

    public Task<OkresEwidencji?> OkresAsync(int rok, int miesiac, CancellationToken cancellationToken) =>
        db.Set<OkresEwidencji>().FirstOrDefaultAsync(o => o.Rok == rok && o.Miesiac == miesiac, cancellationToken);

    public async Task<IReadOnlyList<OkresEwidencji>> OkresyAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<OkresEwidencji>().AsNoTracking().Where(o => o.Rok == rok).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class RyczaltRepository(AppDbContext db) : IRyczaltRepository
{
    public void Add(RyczaltOkresu ryczalt) => db.Set<RyczaltOkresu>().Add(ryczalt);

    public async Task<IReadOnlyList<RyczaltOkresu>> ZatwierdzoneAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<RyczaltOkresu>().AsNoTracking().Where(z => z.Rok == rok).OrderBy(z => z.Okres).ThenBy(z => z.Wersja).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int?> OstatniRozliczonyRokAsync(CancellationToken cancellationToken)
    {
        var zatwierdzony = await db.Set<RyczaltOkresu>().MaxAsync(z => (int?)z.Rok, cancellationToken).ConfigureAwait(false);
        var zamkniety = await db.Set<OkresEwidencji>().Where(o => o.Zamkniety).MaxAsync(o => (int?)o.Rok, cancellationToken).ConfigureAwait(false);
        return zatwierdzony is null || zamkniety > zatwierdzony ? zamkniety : zatwierdzony;
    }
}
