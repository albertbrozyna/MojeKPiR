using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Wymiana;
using MojeKpir.Domain.Wymiana;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Wymiana;

public static class WymianaInfrastructureExtensions
{
    public static IServiceCollection AddWymianaInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IProfilWymianyRepository, ProfilWymianyRepository>();
        services.AddScoped<IImportWymianyRepository, ImportWymianyRepository>();
        services.AddScoped<IZadanieEksportuRepository, ZadanieEksportuRepository>();
        services.AddScoped<IDataExchangeFormat, JsonExchangeFormat>();
        services.AddSingleton<IZlecenieEksportuCodec, ZlecenieEksportuCodec>();
        return services;
    }
}

internal sealed class ProfilWymianyConfiguration : IEntityTypeConfiguration<ProfilWymiany>
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public void Configure(EntityTypeBuilder<ProfilWymiany> builder)
    {
        builder.ToTable("profile_wymiany");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(ReguliWymiany.MaksNazwaProfilu);
        builder.Property(x => x.Encja).HasMaxLength(40);
        builder.Property(x => x.Format).HasMaxLength(40);
        builder.Property(x => x.Opcje)
            .HasConversion(
                o => JsonSerializer.Serialize(o, Json),
                s => JsonSerializer.Deserialize<OpcjeFormatu>(s, Json)!,
                new ValueComparer<OpcjeFormatu>((a, b) => a == b, v => v.GetHashCode(), v => v))
            .HasColumnType("jsonb");
        builder.Property(x => x.Mapowanie)
            .HasConversion(
                m => JsonSerializer.Serialize(m, Json),
                s => (IReadOnlyDictionary<string, string>)JsonSerializer.Deserialize<Dictionary<string, string>>(s, Json)!,
                new ValueComparer<IReadOnlyDictionary<string, string>>(
                    (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json),
                    v => JsonSerializer.Serialize(v, Json).GetHashCode(StringComparison.Ordinal),
                    v => new Dictionary<string, string>(v, StringComparer.OrdinalIgnoreCase)))
            .HasColumnType("jsonb");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Encja, x.Nazwa }).HasDatabaseName("ix_profile_wymiany_nazwa");
    }
}

internal sealed class ImportWymianyConfiguration : IEntityTypeConfiguration<ImportWymiany>
{
    public void Configure(EntityTypeBuilder<ImportWymiany> builder)
    {
        builder.ToTable("importy_wymiany");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Encja).HasMaxLength(40);
        builder.Property(x => x.Format).HasMaxLength(40);
        builder.Property(x => x.NazwaPliku).HasMaxLength(ReguliWymiany.MaksNazwaPliku);
        builder.Property(x => x.Odcisk).HasMaxLength(64);
        builder.Property(x => x.Tryb).HasMaxLength(20);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Encja, x.Odcisk }).IsUnique().HasDatabaseName("ux_importy_wymiany_odcisk");
        builder.HasIndex(x => new { x.TenantId, x.ZaimportowanoO }).HasDatabaseName("ix_importy_wymiany_data");
    }
}

internal sealed class ZadanieEksportuConfiguration : IEntityTypeConfiguration<ZadanieEksportu>
{
    public void Configure(EntityTypeBuilder<ZadanieEksportu> builder)
    {
        builder.ToTable("zadania_eksportu");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Encja).HasMaxLength(40);
        builder.Property(x => x.Format).HasMaxLength(40);
        builder.Property(x => x.ZleceniaJson).HasColumnType("jsonb");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Blad).HasMaxLength(200);
        builder.Property(x => x.NazwaPliku).HasMaxLength(ReguliWymiany.MaksNazwaPliku);
        builder.Property(x => x.TypTresci).HasMaxLength(100);
        builder.Property(x => x.Tresc).HasColumnType("bytea");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Status, x.UtworzonoO }).HasDatabaseName("ix_zadania_eksportu_status");
        builder.HasIndex(x => x.WygasaO).HasDatabaseName("ix_zadania_eksportu_wygasa");
    }
}

internal sealed class ProfilWymianyRepository(AppDbContext db) : IProfilWymianyRepository
{
    public void Add(ProfilWymiany profil) => db.Set<ProfilWymiany>().Add(profil);

    public void Remove(ProfilWymiany profil) => db.Set<ProfilWymiany>().Remove(profil);

    public async Task<ProfilWymiany?> GetAsync(ProfilWymianyId id, CancellationToken cancellationToken) =>
        await db.Set<ProfilWymiany>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ProfilWymiany>> ListAsync(string? encja, CancellationToken cancellationToken) =>
        await db.Set<ProfilWymiany>().Where(p => encja == null || p.Encja == encja).OrderBy(p => p.Encja).ThenBy(p => p.Nazwa).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ImportWymianyRepository(AppDbContext db) : IImportWymianyRepository
{
    public void Add(ImportWymiany import) => db.Set<ImportWymiany>().Add(import);

    public async Task<ImportWymiany?> GetAsync(ImportWymianyId id, CancellationToken cancellationToken) =>
        await db.Set<ImportWymiany>().FirstOrDefaultAsync(i => i.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<ImportWymiany?> FindByOdciskAsync(string encja, string odcisk, CancellationToken cancellationToken) =>
        await db.Set<ImportWymiany>().FirstOrDefaultAsync(i => i.Encja == encja && i.Odcisk == odcisk, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ImportWymiany>> ListAsync(int pominiecie, int limit, CancellationToken cancellationToken) =>
        await db.Set<ImportWymiany>().OrderByDescending(i => i.ZaimportowanoO).ThenByDescending(i => i.Id).Skip(pominiecie).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class ZadanieEksportuRepository(AppDbContext db) : IZadanieEksportuRepository
{
    public void Add(ZadanieEksportu zadanie) => db.Set<ZadanieEksportu>().Add(zadanie);

    public void Remove(ZadanieEksportu zadanie) => db.Set<ZadanieEksportu>().Remove(zadanie);

    public async Task<ZadanieEksportu?> GetAsync(ZadanieEksportuId id, CancellationToken cancellationToken) =>
        await db.Set<ZadanieEksportu>().FirstOrDefaultAsync(z => z.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<ZadanieEksportuDto?> GetSummaryAsync(ZadanieEksportuId id, CancellationToken cancellationToken) =>
        (await Summaries(db.Set<ZadanieEksportu>().Where(z => z.Id == id)).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(Map).FirstOrDefault();

    public async Task<IReadOnlyList<ZadanieEksportuDto>> ListAsync(int pominiecie, int limit, CancellationToken cancellationToken) =>
        [.. (await Summaries(db.Set<ZadanieEksportu>().OrderByDescending(z => z.UtworzonoO).ThenByDescending(z => z.Id).Skip(pominiecie).Take(limit)).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(Map)];

    private sealed record Summary(
        ZadanieEksportuId Id, string Encja, string Format, StatusZadaniaEksportu Status, string? Blad, int? Wiersze, long? Rozmiar, string? NazwaPliku, DateTimeOffset UtworzonoO,
        DateTimeOffset? ZakonczonoO, DateTimeOffset? WygasaO);

    private static ZadanieEksportuDto Map(Summary s) => new(
        s.Id.Value, s.Encja, s.Format, s.Status.ToString().ToLowerInvariant(), s.Blad, s.Wiersze, s.Rozmiar, s.NazwaPliku, s.UtworzonoO, s.ZakonczonoO, s.WygasaO);

    /// <summary>Podsumowania bez kolumny z plikiem wyniku (lista i odpytywanie statusu nie ściągają wielomegabajtowych danych).</summary>
    private static IQueryable<Summary> Summaries(IQueryable<ZadanieEksportu> source) =>
        source.Select(z => new Summary(z.Id, z.Encja, z.Format, z.Status, z.Blad, z.Wiersze, z.Rozmiar, z.NazwaPliku, z.UtworzonoO, z.ZakonczonoO, z.WygasaO));

    public async Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
        await db.Set<ZadanieEksportu>().CountAsync(z => z.Status == StatusZadaniaEksportu.Oczekuje || z.Status == StatusZadaniaEksportu.WToku, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZadanieEksportu>> PendingAsync(int take, CancellationToken cancellationToken) =>
        await db.Set<ZadanieEksportu>().Where(z => z.Status == StatusZadaniaEksportu.Oczekuje).OrderBy(z => z.UtworzonoO).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> RemoveExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Set<ZadanieEksportu>().Where(z => z.WygasaO != null && z.WygasaO < now).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Serializacja parametrów zadania eksportu (kolumna jsonb); System.Text.Json jest dozwolony tylko w Infrastructure.</summary>
internal sealed class ZlecenieEksportuCodec : IZlecenieEksportuCodec
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Serializuj(ZlecenieEksportu zlecenie) => JsonSerializer.Serialize(zlecenie, Json);

    public ZlecenieEksportu? Wczytaj(string json) => JsonSerializer.Deserialize<ZlecenieEksportu>(json, Json);
}
