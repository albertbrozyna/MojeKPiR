using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.RaportZgodnosci;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.RaportZgodnosci;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.RaportZgodnosci;

public static class RaportZgodnosciInfrastructureExtensions
{
    public static IServiceCollection AddRaportZgodnosciInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IRaportZgodnosciRepository, RaportZgodnosciRepository>();
        services.AddSingleton<IRaportZgodnosciJson, RaportZgodnosciJson>();
        services.AddSingleton<IReencryptable, KluczeRaportowZgodnosciReencryptor>();
        return services;
    }
}

internal sealed class ZlecenieRaportuZgodnosciConfiguration : IEntityTypeConfiguration<ZlecenieRaportuZgodnosci>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public void Configure(EntityTypeBuilder<ZlecenieRaportuZgodnosci> builder)
    {
        builder.ToTable("zlecenia_raportu_zgodnosci");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Sekcje)
            .HasConversion(
                s => JsonSerializer.Serialize(s, Json),
                s => (IReadOnlyList<string>)JsonSerializer.Deserialize<List<string>>(s, Json)!,
                new ValueComparer<IReadOnlyList<string>>(
                    (a, b) => a!.SequenceEqual(b!),
                    v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x.GetHashCode(StringComparison.Ordinal))),
                    v => v.ToList()))
            .HasColumnType("jsonb");
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(x => x.Blad).HasMaxLength(200);
        builder.Property(x => x.NazwaPliku).HasMaxLength(ReguliRaportuZgodnosci.MaksNazwaPliku);
        builder.Property(x => x.Sha256).HasMaxLength(64);
        builder.Property(x => x.ManifestSha256).HasMaxLength(64);
        builder.Property(x => x.HashGlowyAudytu).HasMaxLength(128);
        builder.Property(x => x.KluczPodpisuZaszyfrowany).HasMaxLength(2000);
        builder.Property(x => x.Tresc).HasColumnType("bytea");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Status, x.UtworzonoO }).HasDatabaseName("ix_zlecenia_raportu_zgodnosci_status");
        builder.HasIndex(x => x.WygasaO).HasDatabaseName("ix_zlecenia_raportu_zgodnosci_wygasa");
    }
}

internal sealed class RaportZgodnosciRepository(AppDbContext db) : IRaportZgodnosciRepository
{
    public void Add(ZlecenieRaportuZgodnosci zlecenie) => db.Set<ZlecenieRaportuZgodnosci>().Add(zlecenie);

    public async Task<ZlecenieRaportuZgodnosci?> GetAsync(ZlecenieRaportuZgodnosciId id, CancellationToken cancellationToken) =>
        await db.Set<ZlecenieRaportuZgodnosci>().FirstOrDefaultAsync(z => z.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<RaportZgodnosciOdpowiedz?> GetSummaryAsync(ZlecenieRaportuZgodnosciId id, CancellationToken cancellationToken) =>
        (await Summaries(db.Set<ZlecenieRaportuZgodnosci>().AsNoTracking().Where(z => z.Id == id)).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(Map).FirstOrDefault();

    public async Task<IReadOnlyList<RaportZgodnosciOdpowiedz>> ListAsync(int limit, CancellationToken cancellationToken) =>
        [.. (await Summaries(db.Set<ZlecenieRaportuZgodnosci>().AsNoTracking().OrderByDescending(z => z.UtworzonoO).ThenByDescending(z => z.Id).Take(limit)).ToListAsync(cancellationToken).ConfigureAwait(false)).Select(Map)];

    public async Task<int> CountActiveAsync(CancellationToken cancellationToken) =>
        await db.Set<ZlecenieRaportuZgodnosci>().CountAsync(z => z.Status == StatusRaportuZgodnosci.Oczekuje || z.Status == StatusRaportuZgodnosci.WToku, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZlecenieRaportuZgodnosci>> PendingAsync(int take, CancellationToken cancellationToken) =>
        await db.Set<ZlecenieRaportuZgodnosci>().Where(z => z.Status == StatusRaportuZgodnosci.Oczekuje).OrderBy(z => z.UtworzonoO).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> ExpireAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        await db.Set<ZlecenieRaportuZgodnosci>().Where(z => z.Status == StatusRaportuZgodnosci.Gotowy && z.WygasaO != null && z.WygasaO < now)
            .ExecuteUpdateAsync(s => s.SetProperty(z => z.Tresc, (byte[]?)null).SetProperty(z => z.Status, StatusRaportuZgodnosci.Wygasl), cancellationToken).ConfigureAwait(false);

    private sealed record Summary(
        ZlecenieRaportuZgodnosciId Id, DateOnly DataOd, DateOnly DataDo, IReadOnlyList<string> Sekcje, StatusRaportuZgodnosci Status, string? Blad, bool Kompletny, string? NazwaPliku,
        long? Rozmiar, string? Sha256, string? ManifestSha256, string? HashGlowyAudytu, bool LancuchAudytuPoprawny, int LiczbaPlikow, DateTimeOffset UtworzonoO, DateTimeOffset? ZakonczonoO,
        DateTimeOffset? WygasaO);

    private static RaportZgodnosciOdpowiedz Map(Summary s)
    {
        var gotowy = s.Status is StatusRaportuZgodnosci.Gotowy or StatusRaportuZgodnosci.Wygasl;
        return new RaportZgodnosciOdpowiedz(
            s.Id.Value, s.DataOd, s.DataDo, s.Sekcje, s.Status.ToString(), s.Blad, s.Kompletny, s.NazwaPliku, s.Rozmiar, s.Sha256, s.ManifestSha256, s.HashGlowyAudytu,
            gotowy ? s.LancuchAudytuPoprawny : null, gotowy ? s.LiczbaPlikow : null, s.UtworzonoO, s.ZakonczonoO, s.WygasaO);
    }

    /// <summary>Podsumowania bez kolumny z plikiem (lista i odpytywanie statusu nie ściągają wielomegabajtowych danych) i bez klucza podpisu.</summary>
    private static IQueryable<Summary> Summaries(IQueryable<ZlecenieRaportuZgodnosci> source) =>
        source.Select(z => new Summary(
            z.Id, z.DataOd, z.DataDo, z.Sekcje, z.Status, z.Blad, z.Kompletny, z.NazwaPliku, z.Rozmiar, z.Sha256, z.ManifestSha256, z.HashGlowyAudytu, z.LancuchAudytuPoprawny,
            z.LiczbaPlikow, z.UtworzonoO, z.ZakonczonoO, z.WygasaO));
}

/// <summary>Serializacja manifestu i dokumentów pomocniczych pakietu; System.Text.Json jest dozwolony tylko w Infrastructure.</summary>
internal sealed class RaportZgodnosciJson : IRaportZgodnosciJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private static readonly JsonSerializerOptions Compact = new(JsonSerializerDefaults.Web);

    public byte[] Serialize(ManifestRaportuZgodnosci manifest) => JsonSerializer.SerializeToUtf8Bytes(manifest, Options);

    public ManifestRaportuZgodnosci? Parse(byte[] json)
    {
        try
        {
            return JsonSerializer.Deserialize<ManifestRaportuZgodnosci>(json, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public byte[] SerializeObject(IReadOnlyDictionary<string, object?> values) => JsonSerializer.SerializeToUtf8Bytes(values, Compact);
}

/// <summary>Re-szyfrowanie klucza podpisu po rotacji DEK tenanta — bez tego po rotacji pakiety dałoby się zweryfikować tylko starym kluczem.</summary>
internal sealed class KluczeRaportowZgodnosciReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "raport-zgodnosci-klucz";

    public IReadOnlyCollection<string> Kolumny => ["zlecenia_raportu_zgodnosci.klucz_podpisu_zaszyfrowany"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var z in await db.Set<ZlecenieRaportuZgodnosci>().Where(x => x.KluczPodpisuZaszyfrowany != null).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(z.KluczPodpisuZaszyfrowany!, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, "raport-zgodnosci-klucz", z.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(z.KluczPodpisuZaszyfrowany!, context, cancellationToken).ConfigureAwait(false);
            z.PodmienKlucz(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
