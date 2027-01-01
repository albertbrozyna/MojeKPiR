using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Zalaczniki;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Zalaczniki;

public static class ZalacznikiInfrastructureExtensions
{
    public static IServiceCollection AddZalacznikiInfrastructure(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IZalacznikRepository, ZalacznikRepository>();
        services.AddSingleton<IFileCipher, AesGcmFileCipher>();
        services.AddSingleton<IFileStorage, FileSystemStorage>();
        services.AddSingleton<IReencryptable, ZalacznikiReencryptor>();

        // Skaner wybierany konfiguracją (Zalaczniki:Skaner:Typ): domyślnie no-op, opcjonalnie ClamAV.
        services.AddSingleton<NoOpVirusScanner>();
        services.AddSingleton<ClamAvVirusScanner>();
        services.AddSingleton<IVirusScanner>(sp =>
            string.Equals(sp.GetRequiredService<IOptions<ZalacznikiOptions>>().Value.Skaner.Typ, "clamav", StringComparison.OrdinalIgnoreCase)
                ? sp.GetRequiredService<ClamAvVirusScanner>()
                : sp.GetRequiredService<NoOpVirusScanner>());
        return services;
    }
}

internal sealed class ZalacznikConfiguration : IEntityTypeConfiguration<Zalacznik>
{
    public void Configure(EntityTypeBuilder<Zalacznik> builder)
    {
        builder.ToTable("zalaczniki");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.WlascicielTyp).HasMaxLength(Zalacznik.MaksymalnaDlugoscTypuWlasciciela);
        builder.Property(x => x.Nazwa).HasMaxLength(NazwaPliku.MaksymalnaDlugosc);
        builder.Property(x => x.Opis).HasMaxLength(Zalacznik.MaksymalnaDlugoscOpisu);
        builder.Property(x => x.EtykietaWlasciciela).HasMaxLength(Zalacznik.MaksymalnaDlugoscEtykiety);
        builder.Property(x => x.TekstSzukania).HasMaxLength(Zalacznik.MaksymalnaDlugoscTekstuSzukania).HasDefaultValue(string.Empty);
        builder.Ignore(x => x.Biezaca);
        builder.Ignore(x => x.DomainEvents);
        builder.HasMany(x => x.Wersje).WithOne().HasForeignKey(w => w.ZalacznikId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Wersje).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasMany(x => x.Tagi).WithOne().HasForeignKey(t => t.ZalacznikId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(x => x.Tagi).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(x => new { x.TenantId, x.RetencjaDo }).HasFilter("retencja_do IS NOT NULL AND NOT usuniety");
        builder.HasIndex(x => new { x.TenantId, x.WlascicielTyp, x.WlascicielId, x.UtworzonoO });
        builder.HasIndex(x => new { x.TenantId, x.UtworzonoO, x.Id });
    }
}

internal sealed class WersjaZalacznikaConfiguration : IEntityTypeConfiguration<WersjaZalacznika>
{
    public void Configure(EntityTypeBuilder<WersjaZalacznika> builder)
    {
        builder.ToTable("zalaczniki_wersje");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(NazwaPliku.MaksymalnaDlugosc);
        builder.Property(x => x.KluczObiektu).HasMaxLength(64);
        builder.Property(x => x.KluczPlikuZaszyfrowany).HasMaxLength(512);
        builder.Property(x => x.TypTresci).HasMaxLength(100);
        builder.Property(x => x.Sha256).HasMaxLength(64);
        builder.Property(x => x.StatusSkanu).HasConversion<string>().HasMaxLength(24);
        builder.HasIndex(x => new { x.ZalacznikId, x.Numer }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.Sha256 });
        builder.Ignore(x => x.WKwarantannie);
    }
}

internal sealed class TagZalacznikaConfiguration : IEntityTypeConfiguration<TagZalacznika>
{
    public void Configure(EntityTypeBuilder<TagZalacznika> builder)
    {
        builder.ToTable("zalaczniki_tagi");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Tag).HasMaxLength(TagZalacznika.MaksymalnaDlugosc).IsRequired();
        builder.HasIndex(x => new { x.ZalacznikId, x.Tag }).IsUnique();
        builder.HasIndex(x => new { x.TenantId, x.Tag });
    }
}

internal sealed class ZalacznikRepository(AppDbContext db, ITenantContext tenant, IOptions<ZalacznikiOptions> options) : IZalacznikRepository
{
    public void Add(Zalacznik zalacznik)
    {
        db.Set<Zalacznik>().Add(zalacznik);
    }

    public void Attach(WersjaZalacznika wersja) => db.Set<WersjaZalacznika>().Add(wersja);

    public void ZapiszZmianeTagow(ZmianaTagow zmiana)
    {
        ArgumentNullException.ThrowIfNull(zmiana);
        db.Set<TagZalacznika>().AddRange(zmiana.Dodane);
        db.Set<TagZalacznika>().RemoveRange(zmiana.Usuniete);
    }

    public async Task<Zalacznik?> GetAsync(ZalacznikId id, CancellationToken cancellationToken) =>
        await db.Set<Zalacznik>().Include(z => z.Wersje).Include(z => z.Tagi).AsSplitQuery().FirstOrDefaultAsync(z => z.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<WersjaZalacznika>> ListVersionsBySha256Async(string sha256, CancellationToken cancellationToken) =>
        await db.Set<WersjaZalacznika>().Where(w => w.Sha256 == sha256).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<Zalacznik>> KandydaciDoUsunieciaAsync(IReadOnlyCollection<string> typyWlascicieli, DateOnly dzis, int pominiecie, int limit, CancellationToken cancellationToken) =>
        await db.Set<Zalacznik>().Include(z => z.Tagi).Where(z => typyWlascicieli.Contains(z.WlascicielTyp) && !z.Usuniety && z.RetencjaDo != null && z.RetencjaDo < dzis)
            .OrderBy(z => z.RetencjaDo).ThenBy(z => z.Id).Skip(pominiecie).Take(limit + 1).AsSplitQuery().ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<int> PoliczKandydatowAsync(DateOnly dzis, CancellationToken cancellationToken) =>
        await db.Set<Zalacznik>().CountAsync(z => !z.Usuniety && z.RetencjaDo != null && z.RetencjaDo < dzis, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlySet<Guid>> WlascicieleZPlikamiAsync(string typ, IReadOnlyCollection<Guid> wlasciciele, CancellationToken cancellationToken) =>
        await db.Set<Zalacznik>().Where(z => !z.Usuniety && z.WlascicielTyp == typ && wlasciciele.Contains(z.WlascicielId))
            .Select(z => z.WlascicielId).Distinct().ToHashSetAsync(cancellationToken).ConfigureAwait(false);

    public async Task LockContentAsync(string sha256, CancellationToken cancellationToken)
    {
        // Blokada doradcza do końca transakcji; klucz = tenant + SHA-256 (różne tenanty nie blokują się nawzajem).
        var klucz = $"{tenant.Current?.Value:N}:{sha256}";
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({klucz}, 0))", cancellationToken).ConfigureAwait(false);
    }

    public async Task<WersjaZalacznika?> FindVersionBySha256Async(string sha256, CancellationToken cancellationToken) =>
        await db.Set<WersjaZalacznika>().Where(w => w.Sha256 == sha256).OrderBy(w => w.DodanoO).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Wyszukiwanie pełnotekstowe po znormalizowanym tekście załącznika (nazwa, opis, tagi, etykieta właściciela): słowa jako prefiksy (<c>simple</c> + <c>unaccent</c>,
    /// indeks GIN) lub podciąg bez polskich znaków (indeks trigramowy). Wynik ograniczony limitem (koszt zapytania); izolację zapewnia RLS i jawny <c>tenant_id</c>.
    /// </summary>
    private async Task<List<ZalacznikId>> SzukajIdAsync(string fraza, CancellationToken cancellationToken)
    {
        var tenantId = tenant.Current?.Value ?? Guid.Empty;
        var tokeny = Tokeny(fraza);
        if (tokeny.Count == 0)
        {
            return [];
        }

        var tsquery = string.Join(" & ", tokeny.Select(t => t + ":*"));
        var wzorzec = "%" + string.Join(' ', tokeny).Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal) + "%";
        var limit = Math.Clamp(options.Value.MaksWynikowWyszukiwania, 1, 10_000);
        var idy = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM zalaczniki
            WHERE tenant_id = {tenantId}
              AND (to_tsvector('simple', mojekpir_unaccent(tekst_szukania)) @@ to_tsquery('simple', mojekpir_unaccent({tsquery}))
                   OR mojekpir_unaccent(lower(tekst_szukania)) LIKE mojekpir_unaccent(lower({wzorzec})))
            LIMIT {limit}
            """).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. idy.Select(g => new ZalacznikId(g))];
    }

    /// <summary>Słowa frazy: ciągi liter i cyfr (reszta to separatory), małe litery; chroni <c>to_tsquery</c> przed składnią operatorów.</summary>
    internal static List<string> Tokeny(string fraza)
    {
        var wynik = new List<string>();
        var sb = new System.Text.StringBuilder();
        foreach (var znak in fraza)
        {
            if (char.IsLetterOrDigit(znak))
            {
                sb.Append(char.ToLowerInvariant(znak));
            }
            else if (sb.Length > 0)
            {
                wynik.Add(sb.ToString());
                sb.Clear();
            }
        }

        if (sb.Length > 0)
        {
            wynik.Add(sb.ToString());
        }

        return [.. wynik.Take(8)];
    }

    public async Task<IReadOnlyList<Zalacznik>> SearchAsync(KryteriaZalacznikow c, CancellationToken cancellationToken)
    {
        var typy = c.TypyWlascicieli.ToArray();
        var q = db.Set<Zalacznik>().Include(z => z.Wersje).Include(z => z.Tagi).Where(z => typy.Contains(z.WlascicielTyp) && z.Usuniety == c.Usuniete);
        if (c.WlascicielId is { } wlasciciel)
        {
            q = q.Where(z => z.WlascicielId == wlasciciel);
        }

        if (!string.IsNullOrEmpty(c.Fraza))
        {
            var trafione = await SzukajIdAsync(c.Fraza, cancellationToken).ConfigureAwait(false);
            q = q.Where(z => trafione.Contains(z.Id));
        }

        if (!string.IsNullOrEmpty(c.Tag))
        {
            var tag = c.Tag;
            q = q.Where(z => z.Tagi.Any(t => t.Tag == tag));
        }

        if (c.Kwarantanna)
        {
            // Dowolna wersja, nie tylko bieżąca: starsza zainfekowana wersja też wymaga uwagi.
            q = q.Where(z => z.Wersje.Any(w => w.StatusSkanu == StatusSkanu.Zainfekowany));
        }

        if (!string.IsNullOrEmpty(c.TypTresci))
        {
            var typTresci = c.TypTresci;
            q = q.Where(z => z.Wersje.Any(w => w.Numer == z.AktualnaWersja && w.TypTresci == typTresci));
        }

        return await q.OrderByDescending(z => z.UtworzonoO).ThenByDescending(z => z.Id).Skip(c.Pominiecie).Take(c.Limit + 1)
            .AsSplitQuery().ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Re-szyfrowanie kluczy plików (koperty) po rotacji DEK tenanta; treść plików (klucz pliku) pozostaje bez zmian.</summary>
internal sealed class ZalacznikiReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "zalacznik-klucz";

    public IReadOnlyCollection<string> Kolumny => ["zalaczniki_wersje.klucz_pliku_zaszyfrowany"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var w in await db.Set<WersjaZalacznika>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || !await encryptor.NeedsReencryptionAsync(w.KluczPlikuZaszyfrowany, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, "zalacznik-klucz", w.Sha256);
            var plain = await encryptor.DecryptAsync(w.KluczPlikuZaszyfrowany, context, cancellationToken).ConfigureAwait(false);
            w.PodmienKluczPliku(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
