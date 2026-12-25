using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Cykliczne;
using MojeKpir.Domain.Cykliczne;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kontrahenci;
using MojeKpir.Infrastructure.Persistence;
using MojeKpir.Infrastructure.Wyciagi;

namespace MojeKpir.Infrastructure.Cykliczne;

internal static class CykliczneInfrastructureExtensions
{
    public static IServiceCollection AddCykliczneInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services.AddScoped<IHarmonogramFakturRepository, HarmonogramFakturRepository>();
    }
}

internal sealed class HarmonogramFakturConfiguration : IEntityTypeConfiguration<HarmonogramFaktur>
{
    // Wartości wyliczeń jako tekst: dane w bazie i kopii zapasowej pozostają czytelne i nie zależą od kolejności w kodzie.
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, Converters = { new JsonStringEnumConverter() } };

    public void Configure(EntityTypeBuilder<HarmonogramFaktur> builder)
    {
        builder.ToTable("faktury_cykliczne");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(HarmonogramFaktur.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Tryb).HasConversion<string>().HasMaxLength(16);
        Jsonb(builder.Property(x => x.Rytm)).IsRequired();
        Jsonb(builder.Property(x => x.Tresc)).IsRequired();
        Jsonb(builder.Property(x => x.Potwierdzenie));
        Jsonb(builder.Property(x => x.Powod));
        Jsonb(builder.Property<List<DateOnly>>("_pominiete").HasColumnName("pominiete")).IsRequired();
        builder.Ignore(x => x.Pominiete);
        builder.Ignore(x => x.TrybObowiazujacy);
        builder.Ignore(x => x.WymagaPotwierdzenia);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.NastepnaData }).HasFilter("status = 'Aktywny'").HasDatabaseName("ix_faktury_cykliczne_aktywne");
        builder.HasIndex(x => new { x.TenantId, x.KontrahentId });
    }

    private static PropertyBuilder<T> Jsonb<T>(PropertyBuilder<T> property) => property.HasColumnType("jsonb").HasConversion(
        v => JsonSerializer.Serialize(v, Json), s => JsonSerializer.Deserialize<T>(s, Json)!, ParowanieJson.Porownywacz<T>());
}

internal sealed class WystawienieCykliczneConfiguration : IEntityTypeConfiguration<WystawienieCykliczne>
{
    public void Configure(EntityTypeBuilder<WystawienieCykliczne> builder)
    {
        builder.ToTable("faktury_cykliczne_wystawienia");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Wynik).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Brutto).HasPrecision(18, 2);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.Uwaga).HasMaxLength(WystawienieCykliczne.MaksymalnaDlugoscUwagi);
        builder.Ignore(x => x.DomainEvents);
        builder.HasOne<HarmonogramFaktur>().WithMany().HasForeignKey(x => x.HarmonogramId).OnDelete(DeleteBehavior.Restrict);

        // Najwyżej jeden wynik na termin — także przy równoległych przebiegach i po restarcie w połowie pracy.
        builder.HasIndex(x => new { x.TenantId, x.HarmonogramId, x.Termin }).IsUnique().HasDatabaseName("ux_faktury_cykliczne_termin");
        builder.HasIndex(x => new { x.TenantId, x.FakturaId }).IsUnique().HasFilter("faktura_id IS NOT NULL").HasDatabaseName("ux_faktury_cykliczne_faktura");
    }
}

internal sealed class HarmonogramFakturRepository(AppDbContext db) : IHarmonogramFakturRepository
{
    public void Add(HarmonogramFaktur harmonogram) => db.Set<HarmonogramFaktur>().Add(harmonogram);

    public void Add(WystawienieCykliczne wystawienie) => db.Set<WystawienieCykliczne>().Add(wystawienie);

    public void Remove(HarmonogramFaktur harmonogram) => db.Set<HarmonogramFaktur>().Remove(harmonogram);

    public async Task<HarmonogramFaktur?> GetAsync(HarmonogramFakturId id, CancellationToken cancellationToken) =>
        await db.Set<HarmonogramFaktur>().FirstOrDefaultAsync(h => h.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<HarmonogramFaktur?> DoZmianyAsync(HarmonogramFakturId id, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM faktury_cykliczne WHERE id = {id.Value} FOR UPDATE", cancellationToken).ConfigureAwait(false);
        return await GetAsync(id, cancellationToken).ConfigureAwait(false);
    }

    public async Task<HarmonogramFaktur?> WolnyDoZmianyAsync(HarmonogramFakturId id, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM faktury_cykliczne WHERE id = {id.Value} FOR UPDATE SKIP LOCKED").ToListAsync(cancellationToken).ConfigureAwait(false)).Count == 0
            ? null
            : await SwiezyAsync(id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Guid>> DoWystawieniaAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        await db.Set<HarmonogramFaktur>().Where(h => h.Status == StatusHarmonogramu.Aktywny && h.NastepnaData <= dzien).OrderBy(h => h.NastepnaData).ThenBy(h => h.Id)
            .Select(h => h.Id.Value).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<HarmonogramFaktur>> AktywneAsync(DateOnly dzien, CancellationToken cancellationToken) =>
        await db.Set<HarmonogramFaktur>().AsNoTracking().Where(h => h.Status == StatusHarmonogramu.Aktywny && h.NastepnaData <= dzien).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<HarmonogramFaktur>> SzukajAsync(KryteriaHarmonogramow kryteria, CancellationToken cancellationToken)
    {
        var q = db.Set<HarmonogramFaktur>().AsNoTracking();
        if (kryteria.Status is { } status)
        {
            q = q.Where(h => h.Status == status);
        }

        if (kryteria.KontrahentId is { } kontrahent)
        {
            q = q.Where(h => h.KontrahentId == kontrahent);
        }

        if (!string.IsNullOrEmpty(kryteria.Fraza))
        {
            var wzorzec = "%" + kryteria.Fraza.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            q = q.Where(h => EF.Functions.ILike(h.Nazwa, wzorzec) || db.Set<Kontrahent>().Any(k => k.Id.Value == h.KontrahentId && EF.Functions.ILike(k.Nazwa, wzorzec)));
        }

        var sortowane = (kryteria.Sortowanie, kryteria.Malejaco) switch
        {
            ("nazwa", true) => q.OrderByDescending(h => h.Nazwa).ThenByDescending(h => h.Id),
            ("nazwa", false) => q.OrderBy(h => h.Nazwa).ThenBy(h => h.Id),
            ("nastepnaData", true) => q.OrderByDescending(h => h.NastepnaData).ThenByDescending(h => h.Id),
            ("nastepnaData", false) => q.OrderBy(h => h.NastepnaData).ThenBy(h => h.Id),
            (_, true) => q.OrderByDescending(h => h.UtworzonoO).ThenByDescending(h => h.Id),
            _ => q.OrderBy(h => h.UtworzonoO).ThenBy(h => h.Id),
        };
        return await sortowane.Skip(kryteria.Pominiecie).Take(kryteria.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<Guid, string>> NazwyKontrahentowAsync(IReadOnlyCollection<Guid> kontrahenci, CancellationToken cancellationToken)
    {
        var ids = kontrahenci.Select(k => new KontrahentId(k)).ToList();
        return await db.Set<Kontrahent>().Where(k => ids.Contains(k.Id)).ToDictionaryAsync(k => k.Id.Value, k => k.Nazwa, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<WystawienieCykliczne>> HistoriaAsync(HarmonogramFakturId id, int pominiecie, int limit, CancellationToken cancellationToken) =>
        await db.Set<WystawienieCykliczne>().AsNoTracking().Where(w => w.HarmonogramId == id).OrderByDescending(w => w.Termin).Skip(pominiecie).Take(limit + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, FakturaWystawienia>> FakturyAsync(IReadOnlyCollection<Guid> faktury, CancellationToken cancellationToken)
    {
        var ids = faktury.Select(f => new FakturaId(f)).ToList();
        return await db.Set<Faktura>().Where(f => ids.Contains(f.Id)).Select(f => new { f.Id, f.Numer, f.Status })
            .ToDictionaryAsync(f => f.Id.Value, f => new FakturaWystawienia(f.Numer, f.Status.ToString()), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Stan po uzyskaniu blokady: wcześniej wczytany obiekt mógł się zdezaktualizować.</summary>
    private async Task<HarmonogramFaktur?> SwiezyAsync(HarmonogramFakturId id, CancellationToken ct)
    {
        if (db.Set<HarmonogramFaktur>().Local.FirstOrDefault(h => h.Id == id) is { } wczytany)
        {
            await db.Entry(wczytany).ReloadAsync(ct).ConfigureAwait(false);
            return wczytany;
        }

        return await GetAsync(id, ct).ConfigureAwait(false);
    }
}
