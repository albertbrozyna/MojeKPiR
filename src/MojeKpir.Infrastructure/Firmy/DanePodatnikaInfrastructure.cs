using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Firmy;

internal sealed class DanePodatnikaRepository(AppDbContext db) : IDanePodatnikaRepository
{
    public void Add(DanePodatnika dane) => db.Set<DanePodatnika>().Add(dane);

    public async Task<DanePodatnika?> GetAsync(CancellationToken cancellationToken) =>
        await db.Set<DanePodatnika>().FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
}

internal sealed class DanePodatnikaConfiguration : IEntityTypeConfiguration<DanePodatnika>
{
    private static readonly ValueComparer<List<KodUrzeduOd>> KodyComparer = new(
        (a, b) => a!.SequenceEqual(b!), l => l.Aggregate(0, (h, k) => HashCode.Combine(h, k.GetHashCode())), l => l.ToList());

    public void Configure(EntityTypeBuilder<DanePodatnika> builder)
    {
        builder.ToTable("firma_dane_podatnika");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.DaneOsoboweZaszyfrowane).HasMaxLength(1024);
        builder.Property<List<KodUrzeduOd>>("_kodyUrzedu").HasColumnName("kody_urzedu").HasColumnType("jsonb")
            .HasConversion(
                l => JsonSerializer.Serialize(l, (JsonSerializerOptions?)null),
                s => JsonSerializer.Deserialize<List<KodUrzeduOd>>(s, (JsonSerializerOptions?)null) ?? new List<KodUrzeduOd>(),
                KodyComparer);
        builder.Ignore(x => x.KodyUrzedu);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => x.TenantId).IsUnique();
    }
}

/// <summary>Re-szyfrowanie danych osobowych podatnika po rotacji DEK tenanta.</summary>
internal sealed class DanePodatnikaReencryptor(IServiceScopeFactory scopes) : IReencryptable
{
    public string Name => "firma-podatnik";

    public IReadOnlyCollection<string> Kolumny => ["firma_dane_podatnika.dane_osobowe_zaszyfrowane"];

    public async Task<int> ReencryptAsync(TenantId tenant, int batchSize, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<MojeKpir.Application.Tenancy.Abstractions.ITenantContext>().Set(tenant, null);
        var db = sp.GetRequiredService<AppDbContext>();
        var encryptor = sp.GetRequiredService<IFieldEncryptor>();
        var done = 0;
        foreach (var d in await db.Set<DanePodatnika>().ToListAsync(cancellationToken).ConfigureAwait(false))
        {
            if (done >= batchSize || d.DaneOsoboweZaszyfrowane is not { } cipher
                || !await encryptor.NeedsReencryptionAsync(cipher, tenant, cancellationToken).ConfigureAwait(false))
            {
                continue;
            }

            var context = new EncryptionContext(tenant, "firma-podatnik", d.Id.Value.ToString());
            var plain = await encryptor.DecryptAsync(cipher, context, cancellationToken).ConfigureAwait(false);
            d.PodmienSzyfrogram(await encryptor.EncryptAsync(plain, context, cancellationToken).ConfigureAwait(false));
            done++;
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return done;
    }
}
