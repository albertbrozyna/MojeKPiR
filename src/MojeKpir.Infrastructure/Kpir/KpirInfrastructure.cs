using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Kpir;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Kpir;

public static class KpirInfrastructureExtensions
{
    public static IServiceCollection AddKpirInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IWpisKpirRepository, WpisKpirRepository>();
        services.AddScoped<IOkresKpirRepository, OkresKpirRepository>();
        services.AddScoped<ILicznikLpKpir, LicznikLpKpir>();
        return services;
    }
}

/// <summary>Słowniki kod pola wzoru → wartość jako jsonb (kolumny księgi są danymi wzoru, nie kolumnami tabeli — ADR-031).</summary>
internal static class KpirJson
{
    public static ValueConverter<Dictionary<string, T>, string> Converter<T>() => new(
        d => JsonSerializer.Serialize(d, (JsonSerializerOptions?)null),
        s => JsonSerializer.Deserialize<Dictionary<string, T>>(s, (JsonSerializerOptions?)null) ?? new Dictionary<string, T>());

    public static ValueComparer<Dictionary<string, T>> Comparer<T>() => new(
        (a, b) => a!.Count == b!.Count && a.All(kv => b.ContainsKey(kv.Key) && EqualityComparer<T>.Default.Equals(b[kv.Key], kv.Value)),
        d => d.Aggregate(0, (h, kv) => HashCode.Combine(h, kv.Key, kv.Value)),
        d => new Dictionary<string, T>(d));
}

internal sealed class WpisKpirConfiguration : IEntityTypeConfiguration<WpisKpir>
{
    public void Configure(EntityTypeBuilder<WpisKpir> builder)
    {
        builder.ToTable("kpir_wpisy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Rodzaj).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.WersjaWzoru).HasMaxLength(16);
        builder.Property(x => x.KodKrajuIdentyfikatora).HasMaxLength(2);
        builder.Property(x => x.PodstawaDowoduWewnetrznego).HasMaxLength(64);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(WpisKpir.MaksymalnaDlugoscUzasadnienia);
        builder.Property<Dictionary<string, string>>("_teksty").HasColumnName("teksty").HasColumnType("jsonb")
            .HasConversion(KpirJson.Converter<string>(), KpirJson.Comparer<string>()).IsRequired();
        builder.Property<Dictionary<string, decimal>>("_kwoty").HasColumnName("kwoty").HasColumnType("jsonb")
            .HasConversion(KpirJson.Converter<decimal>(), KpirJson.Comparer<decimal>()).IsRequired();
        builder.Property<Dictionary<string, string>>("_daneDowodu").HasColumnName("dane_dowodu_wewnetrznego").HasColumnType("jsonb")
            .HasConversion(KpirJson.Converter<string>(), KpirJson.Comparer<string>()).IsRequired();

        builder.Ignore(x => x.Teksty);
        builder.Ignore(x => x.Kwoty);
        builder.Ignore(x => x.DaneDowoduWewnetrznego);
        builder.Ignore(x => x.DomainEvents);

        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Lp }).IsUnique().HasFilter("lp IS NOT NULL").HasDatabaseName("ux_kpir_wpisy_lp");
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Miesiac, x.LpMiesiac }).IsUnique().HasFilter("lp_miesiac IS NOT NULL").HasDatabaseName("ux_kpir_wpisy_lp_miesiac");
        builder.HasIndex(x => new { x.TenantId, x.PowiazanyWpisId }).IsUnique().HasFilter("powiazany_wpis_id IS NOT NULL").HasDatabaseName("ux_kpir_wpisy_storno");
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Miesiac, x.Status });
    }
}

internal sealed class WersjaTresciWpisuKpirConfiguration : IEntityTypeConfiguration<WersjaTresciWpisuKpir>
{
    public void Configure(EntityTypeBuilder<WersjaTresciWpisuKpir> builder)
    {
        builder.ToTable("kpir_wpisy_wersje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Teksty).HasColumnType("jsonb").HasConversion(KpirJson.Converter<string>(), KpirJson.Comparer<string>()).IsRequired();
        builder.Property(x => x.DaneDowoduWewnetrznego).HasColumnName("dane_dowodu_wewnetrznego").HasColumnType("jsonb")
            .HasConversion(KpirJson.Converter<string>(), KpirJson.Comparer<string>()).IsRequired();
        builder.Property(x => x.KodKrajuIdentyfikatora).HasMaxLength(2);
        builder.Property(x => x.PodstawaDowoduWewnetrznego).HasMaxLength(64);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(WpisKpir.MaksymalnaDlugoscUzasadnienia);
        builder.HasOne<WpisKpir>().WithMany().HasForeignKey(x => x.WpisId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.TenantId, x.WpisId, x.Wersja }).IsUnique();
    }
}

internal sealed class OkresKpirConfiguration : IEntityTypeConfiguration<OkresKpir>
{
    public void Configure(EntityTypeBuilder<OkresKpir> builder)
    {
        builder.ToTable("kpir_okresy");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Uzasadnienie).HasMaxLength(WpisKpir.MaksymalnaDlugoscUzasadnienia);
        builder.Ignore(x => x.Poczatek);
        builder.Ignore(x => x.Koniec);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Rok, x.Miesiac }).IsUnique();
    }
}

internal sealed class WpisKpirRepository(AppDbContext db) : IWpisKpirRepository
{
    public void Add(WpisKpir wpis) => db.Set<WpisKpir>().Add(wpis);

    public void Remove(WpisKpir wpis) => db.Set<WpisKpir>().Remove(wpis);

    public async Task<WpisKpir?> GetAsync(WpisKpirId id, CancellationToken cancellationToken) =>
        await db.Set<WpisKpir>().FirstOrDefaultAsync(w => w.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WpisKpir>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken)
    {
        var klucze = ids.Select(i => new WpisKpirId(i)).ToList();
        return await db.Set<WpisKpir>().Where(w => klucze.Contains(w.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WpisKpir>> SearchAsync(KryteriaWpisowKpir k, CancellationToken cancellationToken)
    {
        // Fraza: ILIKE po tekście jsonb (bez kolumny wyliczanej — backup odtwarza wiersze przez jsonb_populate_record); filtr tenanta EF i RLS nadal działają.
        var zrodlo = string.IsNullOrEmpty(k.Fraza)
            ? db.Set<WpisKpir>()
            : db.Set<WpisKpir>().FromSql($"SELECT *, xmin FROM kpir_wpisy WHERE teksty::text ILIKE {"%" + Escape(k.Fraza) + "%"}");
        var q = zrodlo.Where(w => w.Rok == k.Rok);
        if (k.Miesiac is { } miesiac)
        {
            q = q.Where(w => w.Miesiac == miesiac);
        }

        if (k.Status is { } status)
        {
            q = q.Where(w => w.Status == status);
        }

        return await q
            .OrderBy(w => w.Lp == null).ThenBy(w => w.Lp).ThenBy(w => w.DataZdarzenia).ThenBy(w => w.UtworzonoO).ThenBy(w => w.Id)
            .Skip(k.Pominiecie).Take(k.Limit + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WpisKpir>> RoboczeAsync(int rok, int miesiac, CancellationToken cancellationToken) =>
        await db.Set<WpisKpir>()
            .Where(w => w.Rok == rok && w.Miesiac == miesiac && w.Status == StatusWpisuKpir.Roboczy)
            .OrderBy(w => w.DataZdarzenia).ThenBy(w => w.UtworzonoO).ThenBy(w => w.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WpisKpir>> ZaksiegowaneAsync(int rok, int miesiacDo, CancellationToken cancellationToken) =>
        await db.Set<WpisKpir>().AsNoTracking()
            .Where(w => w.Rok == rok && w.Miesiac <= miesiacDo && w.Status == StatusWpisuKpir.Zaksiegowany)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<(int Miesiac, StatusWpisuKpir Status), int>> LiczbyAsync(int rok, CancellationToken cancellationToken)
    {
        var wiersze = await db.Set<WpisKpir>()
            .Where(w => w.Rok == rok)
            .GroupBy(w => new { w.Miesiac, w.Status })
            .Select(g => new { g.Key.Miesiac, g.Key.Status, Liczba = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return wiersze.ToDictionary(w => (w.Miesiac, w.Status), w => w.Liczba);
    }

    public async Task<WpisKpir?> StornoDlaAsync(Guid wpisId, CancellationToken cancellationToken) =>
        await db.Set<WpisKpir>().FirstOrDefaultAsync(w => w.PowiazanyWpisId == wpisId, cancellationToken).ConfigureAwait(false);

    public void AddWersja(WersjaTresciWpisuKpir wersja) => db.Set<WersjaTresciWpisuKpir>().Add(wersja);

    public async Task<IReadOnlyList<WersjaTresciWpisuKpir>> WersjeAsync(WpisKpirId wpisId, CancellationToken cancellationToken) =>
        await db.Set<WersjaTresciWpisuKpir>().AsNoTracking().Where(w => w.WpisId == wpisId).ToListAsync(cancellationToken).ConfigureAwait(false);

    private static string Escape(string s) => s.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);
}

internal sealed class OkresKpirRepository(AppDbContext db) : IOkresKpirRepository
{
    public void Add(OkresKpir okres) => db.Set<OkresKpir>().Add(okres);

    public async Task<OkresKpir?> GetAsync(int rok, int miesiac, CancellationToken cancellationToken)
    {
        // Najpierw lokalnie (okres dodany w tej samej jednostce pracy), potem baza.
        var lokalny = db.Set<OkresKpir>().Local.FirstOrDefault(o => o.Rok == rok && o.Miesiac == miesiac);
        return lokalny ?? await db.Set<OkresKpir>().FirstOrDefaultAsync(o => o.Rok == rok && o.Miesiac == miesiac, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<OkresKpir>> ListAsync(int rok, CancellationToken cancellationToken) =>
        await db.Set<OkresKpir>().Where(o => o.Rok == rok).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<OkresKpir>> NieotwarteOdAsync(DateOnly od, CancellationToken cancellationToken) =>
        await db.Set<OkresKpir>()
            .Where(o => o.Status != StatusOkresuKpir.Otwarty && (o.Rok > od.Year || (o.Rok == od.Year && o.Miesiac >= od.Month)))
            .OrderBy(o => o.Rok).ThenBy(o => o.Miesiac)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>
/// Liczniki Lp w tabeli <c>kpir_lp_liczniki</c> (PK tenant, rok, miesiąc; miesiąc 0 = licznik roczny), poza modelem EF jak liczniki numeracji (05a):
/// <c>INSERT … ON CONFLICT DO UPDATE … RETURNING</c> blokuje wiersz do końca transakcji (równoległe księgowania są szeregowane), rollback wycofuje zwiększenie.
/// </summary>
internal sealed class LicznikLpKpir(AppDbContext db, ITenantContext tenant) : ILicznikLpKpir
{
    public async Task<(int Lp, int LpMiesiac)> NastepnyAsync(int rok, int miesiac, CancellationToken cancellationToken)
    {
        var tenantId = (tenant.Current ?? throw new InvalidOperationException("Brak kontekstu tenanta.")).Value;
        var lp = await NastepnyAsync(tenantId, rok, 0, cancellationToken).ConfigureAwait(false);
        var lpMiesiac = await NastepnyAsync(tenantId, rok, miesiac, cancellationToken).ConfigureAwait(false);
        return (lp, lpMiesiac);
    }

    private async Task<int> NastepnyAsync(Guid tenantId, int rok, int miesiac, CancellationToken cancellationToken)
    {
        var wynik = await db.Database.SqlQuery<int>(
            $"""
            INSERT INTO kpir_lp_liczniki (tenant_id, rok, miesiac, ostatnia_lp)
            VALUES ({tenantId}, {rok}, {miesiac}, 1)
            ON CONFLICT (tenant_id, rok, miesiac) DO UPDATE SET ostatnia_lp = kpir_lp_liczniki.ostatnia_lp + 1
            RETURNING ostatnia_lp AS "Value"
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return wynik.Single();
    }
}
