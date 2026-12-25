using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Ocr;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ocr;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Ocr;

public static class OcrInfrastructureExtensions
{
    /// <summary>Repozytorium, re-szyfrowanie wyników po rotacji DEK oraz adaptery silników z bibliotekami (warstwa tekstowa PDF, Tesseract CLI).</summary>
    public static IServiceCollection AddOcrInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IZadanieOcrRepository, ZadanieOcrRepository>();
        services.AddSingleton<ISzkicSerializer, SzkicSerializer>();
        services.AddSingleton<IReencryptable, OcrWynikiReencryptor>();
        services.AddSingleton<IOcrEngine, PdfTextLayerOcrEngine>();
        services.AddSingleton<IOcrEngine, TesseractCliOcrEngine>();
        return services;
    }
}

internal sealed class ZadanieOcrConfiguration : IEntityTypeConfiguration<ZadanieOcr>
{
    public void Configure(EntityTypeBuilder<ZadanieOcr> builder)
    {
        builder.ToTable("ocr_zadania");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Silnik).HasMaxLength(ZadanieOcr.MaksNazwaSilnika);
        builder.Property(x => x.Ekstraktory).HasMaxLength(200);
        builder.Property(x => x.KodBledu).HasMaxLength(ZadanieOcr.MaksKodBledu);
        builder.Property(x => x.WynikZaszyfrowany).HasMaxLength(262144);
        builder.Ignore(x => x.Otwarte);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.ZalacznikId, x.NumerWersji }).HasDatabaseName("ix_ocr_zadania_zalacznik");
        builder.HasIndex(x => new { x.TenantId, x.Status, x.UtworzonoO }).HasDatabaseName("ix_ocr_zadania_status");
        builder.HasIndex(x => x.WygasaO).HasDatabaseName("ix_ocr_zadania_wygasa");
    }
}

internal sealed class ZadanieOcrRepository(AppDbContext db) : IZadanieOcrRepository
{
    public void Add(ZadanieOcr zadanie) => db.Set<ZadanieOcr>().Add(zadanie);

    public async Task<ZadanieOcr?> GetAsync(ZadanieOcrId id, CancellationToken cancellationToken) =>
        await db.Set<ZadanieOcr>().FirstOrDefaultAsync(z => z.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZadanieOcr>> ListAsync(Guid? zalacznikId, StatusZadaniaOcr? status, int pominiecie, int limit, CancellationToken cancellationToken) =>
        await db.Set<ZadanieOcr>()
            .Where(z => (zalacznikId == null || z.ZalacznikId == zalacznikId) && (status == null || z.Status == status))
            .OrderByDescending(z => z.UtworzonoO).ThenByDescending(z => z.Id)
            .Skip(pominiecie).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<ZadanieOcr?> FindActiveAsync(Guid zalacznikId, int numerWersji, CancellationToken cancellationToken) =>
        await db.Set<ZadanieOcr>()
            .Where(z => z.ZalacznikId == zalacznikId && z.NumerWersji == numerWersji
                && (z.Status == StatusZadaniaOcr.Oczekuje || z.Status == StatusZadaniaOcr.Przetwarzanie || z.Status == StatusZadaniaOcr.Gotowe || z.Status == StatusZadaniaOcr.Zaakceptowane))
            .OrderByDescending(z => z.UtworzonoO).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> CountOpenAsync(CancellationToken cancellationToken) =>
        await db.Set<ZadanieOcr>().CountAsync(z => z.Status == StatusZadaniaOcr.Oczekuje || z.Status == StatusZadaniaOcr.Przetwarzanie, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ZadanieOcr>> ListExpiredAsync(DateTimeOffset teraz, int limit, CancellationToken cancellationToken) =>
        await db.Set<ZadanieOcr>()
            .Where(z => z.WygasaO <= teraz && z.WynikZaszyfrowany != null && z.Status != StatusZadaniaOcr.Zaakceptowane && z.Status != StatusZadaniaOcr.Oczekuje && z.Status != StatusZadaniaOcr.Przetwarzanie)
            .OrderBy(z => z.WygasaO).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Re-szyfrowanie kopert wyników (szkiców) po rotacji DEK tenanta.</summary>
internal sealed class OcrWynikiReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => OcrSupportNames.Purpose;

    public IReadOnlyCollection<string> Kolumny => ["ocr_zadania.wynik_zaszyfrowany"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var z in await db.Set<ZadanieOcr>().Where(x => x.WynikZaszyfrowany != null).ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(z.WynikZaszyfrowany!, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, OcrSupportNames.Purpose, z.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(z.WynikZaszyfrowany!, context, cancellationToken).ConfigureAwait(false);
            z.PodmienWynik(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}

internal static class OcrSupportNames
{
    public const string Purpose = "ocr-wynik";
}
