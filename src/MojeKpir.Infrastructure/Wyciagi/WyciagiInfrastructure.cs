using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Wyciagi;
using MojeKpir.Application.Wyciagi.Parowanie;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Wyciagi;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Wyciagi;

public static class WyciagiInfrastructureExtensions
{
    public static IServiceCollection AddWyciagiInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IImportWyciaguRepository, ImportWyciaguRepository>();
        services.AddScoped<ITransakcjaBankowaRepository, TransakcjaBankowaRepository>();
        services.AddScoped<IProfilCsvRepository, ProfilCsvRepository>();
        services.AddScoped<IParowanieRepository, ParowanieRepository>();
        services.AddSingleton<IReencryptable, IbanyTransakcjiBankowychReencryptor>();
        return services;
    }
}

internal sealed class ImportWyciaguConfiguration : IEntityTypeConfiguration<ImportWyciagu>
{
    public void Configure(EntityTypeBuilder<ImportWyciagu> builder)
    {
        builder.ToTable("importy_wyciagow");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Parser).HasMaxLength(ReguliWyciagow.MaksParser);
        builder.Property(x => x.NazwaPliku).HasMaxLength(ReguliWyciagow.MaksNazwaPliku);
        builder.Property(x => x.Sha256).HasMaxLength(64);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.SaldoPoczatkowe).HasPrecision(18, 4);
        builder.Property(x => x.SaldoKoncowe).HasPrecision(18, 4);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.RachunekFirmyId, x.Sha256 }).IsUnique().HasDatabaseName("ux_importy_wyciagow_plik");
        builder.HasIndex(x => new { x.TenantId, x.RachunekFirmyId, x.OkresDo }).HasDatabaseName("ix_importy_wyciagow_okres");
    }
}

internal sealed class TransakcjaBankowaConfiguration : IEntityTypeConfiguration<TransakcjaBankowa>
{
    public void Configure(EntityTypeBuilder<TransakcjaBankowa> builder)
    {
        builder.ToTable("transakcje_bankowe");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Kwota).HasPrecision(18, 4);
        builder.Property(x => x.SaldoPo).HasPrecision(18, 4);
        builder.Property(x => x.Waluta).HasMaxLength(3);
        builder.Property(x => x.KontrahentNazwa).HasMaxLength(ReguliWyciagow.MaksKontrahent);
        builder.Property(x => x.KontrahentIbanZaszyfrowany).HasMaxLength(512);
        builder.Property(x => x.KontrahentIbanIndeks).HasMaxLength(128);
        builder.Property(x => x.KontrahentIbanMaskowany).HasMaxLength(40);
        builder.Property(x => x.Tytul).HasMaxLength(ReguliWyciagow.MaksTytul);
        builder.Property(x => x.Referencja).HasMaxLength(ReguliWyciagow.MaksReferencja);
        builder.Property(x => x.Hash).HasMaxLength(64);
        builder.Property(x => x.Stan).HasConversion<string>().HasMaxLength(16).HasDefaultValue(StanTransakcji.Nowa).HasSentinel((StanTransakcji)0);
        builder.Property(x => x.PowodPominiecia).HasMaxLength(ReguliWyciagow.MaksPowod);
        builder.HasIndex(x => new { x.TenantId, x.Stan, x.DataKsiegowania }).HasDatabaseName("ix_transakcje_bankowe_stan");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.RachunekFirmyId, x.Hash }).IsUnique().HasDatabaseName("ux_transakcje_bankowe_hash");
        builder.HasIndex(x => new { x.TenantId, x.ImportId, x.Lp }).HasDatabaseName("ix_transakcje_bankowe_import");
        builder.HasIndex(x => new { x.TenantId, x.RachunekFirmyId, x.DataKsiegowania }).HasDatabaseName("ix_transakcje_bankowe_data");
        builder.HasIndex(x => new { x.TenantId, x.KontrahentIbanIndeks }).HasDatabaseName("ix_transakcje_bankowe_iban");
    }
}

internal sealed class ProfilCsvConfiguration : IEntityTypeConfiguration<ProfilCsv>
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public void Configure(EntityTypeBuilder<ProfilCsv> builder)
    {
        builder.ToTable("profile_csv");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(ReguliWyciagow.MaksNazwaProfilu);
        builder.Property(x => x.Mapowanie)
            .HasConversion(m => JsonSerializer.Serialize(m, Json), s => JsonSerializer.Deserialize<MapowanieCsv>(s, Json)!, new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<MapowanieCsv>(
                (a, b) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(b, Json), v => JsonSerializer.Serialize(v, Json).GetHashCode(StringComparison.Ordinal), v => JsonSerializer.Deserialize<MapowanieCsv>(JsonSerializer.Serialize(v, Json), Json)!))
            .HasColumnType("jsonb");
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Nazwa }).HasDatabaseName("ix_profile_csv_nazwa");
    }
}

internal sealed class ImportWyciaguRepository(AppDbContext db) : IImportWyciaguRepository
{
    public void Add(ImportWyciagu import) => db.Set<ImportWyciagu>().Add(import);

    public void Remove(ImportWyciagu import) => db.Set<ImportWyciagu>().Remove(import);

    public async Task<ImportWyciagu?> GetAsync(ImportWyciaguId id, CancellationToken cancellationToken) =>
        await db.Set<ImportWyciagu>().FirstOrDefaultAsync(i => i.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<bool> IstniejeDlaRachunkuAsync(RachunekFirmyId rachunek, CancellationToken cancellationToken) =>
        await db.Set<ImportWyciagu>().AnyAsync(i => i.RachunekFirmyId == rachunek, cancellationToken).ConfigureAwait(false);

    public async Task<ImportWyciagu?> FindBySha256Async(RachunekFirmyId rachunek, string sha256, CancellationToken cancellationToken) =>
        await db.Set<ImportWyciagu>().FirstOrDefaultAsync(i => i.RachunekFirmyId == rachunek && i.Sha256 == sha256, cancellationToken).ConfigureAwait(false);

    public async Task<ImportWyciagu?> FindPrecedingAsync(RachunekFirmyId rachunek, DateOnly przed, CancellationToken cancellationToken) =>
        await db.Set<ImportWyciagu>()
            .Where(i => i.RachunekFirmyId == rachunek && i.OkresDo < przed && i.SaldoKoncowe != null)
            .OrderByDescending(i => i.OkresDo).ThenByDescending(i => i.ZaimportowanoO)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ImportWyciagu>> ListAsync(RachunekFirmyId? rachunek, int pominiecie, int limit, CancellationToken cancellationToken)
    {
        var q = db.Set<ImportWyciagu>().AsQueryable();
        if (rachunek is { } r)
        {
            q = q.Where(i => i.RachunekFirmyId == r);
        }

        return await q.OrderByDescending(i => i.OkresDo).ThenByDescending(i => i.ZaimportowanoO).ThenByDescending(i => i.Id)
            .Skip(pominiecie).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class TransakcjaBankowaRepository(AppDbContext db) : ITransakcjaBankowaRepository
{
    public void AddRange(IEnumerable<TransakcjaBankowa> transakcje) => db.Set<TransakcjaBankowa>().AddRange(transakcje);

    public async Task<HashSet<string>> ExistingHashesAsync(RachunekFirmyId rachunek, IReadOnlyCollection<string> hashe, CancellationToken cancellationToken)
    {
        var wynik = new HashSet<string>(StringComparer.Ordinal);
        foreach (var paczka in hashe.Chunk(2000))
        {
            var lista = paczka;
            wynik.UnionWith(await db.Set<TransakcjaBankowa>()
                .Where(t => t.RachunekFirmyId == rachunek && lista.Contains(t.Hash))
                .Select(t => t.Hash).ToListAsync(cancellationToken).ConfigureAwait(false));
        }

        return wynik;
    }

    public async Task<IReadOnlyList<TransakcjaBankowa>> SearchAsync(KryteriaTransakcji c, CancellationToken cancellationToken)
    {
        var q = db.Set<TransakcjaBankowa>().AsQueryable();
        if (c.ImportId is { } import)
        {
            q = q.Where(t => t.ImportId == import);
        }

        if (c.RachunekId is { } rachunek)
        {
            q = q.Where(t => t.RachunekFirmyId == rachunek);
        }

        if (c.Od is { } od)
        {
            q = q.Where(t => t.DataKsiegowania >= od);
        }

        if (c.Do is { } @do)
        {
            q = q.Where(t => t.DataKsiegowania <= @do);
        }

        if (c.KwotaOd is { } kwotaOd)
        {
            q = q.Where(t => t.Kwota >= kwotaOd);
        }

        if (c.KwotaDo is { } kwotaDo)
        {
            q = q.Where(t => t.Kwota <= kwotaDo);
        }

        if (c.Stan is { } stan)
        {
            q = q.Where(t => t.Stan == stan);
        }

        q = c.Kierunek switch
        {
            "wplyw" => q.Where(t => t.Kwota > 0),
            "wydatek" => q.Where(t => t.Kwota < 0),
            _ => q,
        };

        if (!string.IsNullOrEmpty(c.IbanIndeks))
        {
            var indeks = c.IbanIndeks;
            q = q.Where(t => t.KontrahentIbanIndeks == indeks);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var wzorzec = "%" + c.Fraza.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
            q = q.Where(t => (t.Tytul != null && EF.Functions.ILike(t.Tytul, wzorzec)) || (t.KontrahentNazwa != null && EF.Functions.ILike(t.KontrahentNazwa, wzorzec))
                || (t.Referencja != null && EF.Functions.ILike(t.Referencja, wzorzec)));
        }

        return await q.OrderByDescending(t => t.DataKsiegowania).ThenBy(t => t.ImportId).ThenBy(t => t.Lp)
            .Skip(c.Pominiecie).Take(c.Limit + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    // Warunek na stan w samym DELETE: równoległe dopasowanie albo zdąży (i zablokuje wycofanie), albo nie znajdzie już transakcji.
    public async Task<bool> RemoveForImportAsync(ImportWyciaguId import, CancellationToken cancellationToken)
    {
        await db.Set<TransakcjaBankowa>().Where(t => t.ImportId == import && t.Stan != StanTransakcji.Dopasowana).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        return !await db.Set<TransakcjaBankowa>().AnyAsync(t => t.ImportId == import, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class ProfilCsvRepository(AppDbContext db) : IProfilCsvRepository
{
    public void Add(ProfilCsv profil) => db.Set<ProfilCsv>().Add(profil);

    public void Remove(ProfilCsv profil) => db.Set<ProfilCsv>().Remove(profil);

    public async Task<ProfilCsv?> GetAsync(ProfilCsvId id, CancellationToken cancellationToken) =>
        await db.Set<ProfilCsv>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<ProfilCsv>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<ProfilCsv>().OrderBy(p => p.Nazwa).ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Re-szyfrowanie IBAN-ów kontrahentów transakcji po rotacji DEK tenanta.</summary>
internal sealed class IbanyTransakcjiBankowychReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "wyciagi-iban";

    public IReadOnlyCollection<string> Kolumny => ["transakcje_bankowe.kontrahent_iban_zaszyfrowany"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        var pozostale = db.Set<TransakcjaBankowa>().Where(t => t.KontrahentIbanZaszyfrowany != null).OrderBy(t => t.Id).AsAsyncEnumerable();
        await foreach (var t in pozostale.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize)
            {
                break;
            }

            if (!await encryptor.NeedsReencryptionAsync(t.KontrahentIbanZaszyfrowany!, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, "wyciagi-iban", t.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(t.KontrahentIbanZaszyfrowany!, context, cancellationToken).ConfigureAwait(false);
            t.PodmienIban(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
