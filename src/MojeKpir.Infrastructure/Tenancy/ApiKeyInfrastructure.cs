using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Tenancy;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Tenancy;

internal sealed class KluczApiConfiguration : IEntityTypeConfiguration<KluczApi>
{
    public void Configure(EntityTypeBuilder<KluczApi> builder)
    {
        builder.ToTable("klucze_api");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.UtworzonyPrzez).IsRequired();
        builder.Property(x => x.Nazwa).HasMaxLength(KluczApi.MaksymalnaDlugoscNazwy);
        builder.Property(x => x.Prefiks).HasMaxLength(16);
        builder.Property(x => x.SekretHash).HasMaxLength(64);
        builder.Property<List<string>>("_uprawnienia").HasColumnName("uprawnienia").HasColumnType("text[]");
        builder.Ignore(x => x.Uprawnienia);
        builder.Ignore(x => x.DomainEvents);
        builder.HasIndex(x => new { x.TenantId, x.Prefiks }).IsUnique();
    }
}

internal sealed class KluczApiRepository(AppDbContext db) : IKluczApiRepository
{
    public void Add(KluczApi key) => db.Set<KluczApi>().Add(key);

    public async Task<KluczApi?> GetAsync(KluczApiId id, CancellationToken cancellationToken) =>
        await db.Set<KluczApi>().FirstOrDefaultAsync(k => k.Id == id, cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<KluczApi>> ListAsync(CancellationToken cancellationToken) =>
        await db.Set<KluczApi>().OrderByDescending(k => k.UtworzonoO).ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>Uwierzytelnianie kluczem API: wyszukanie po prefiksie w tenancie z klucza, porównanie hashy w czasie stałym.</summary>
public sealed record ApiKeyIdentity(Guid KeyId, Guid TenantId, Guid CreatorId);

public interface IApiKeyAuthenticator
{
    Task<ApiKeyIdentity?> AuthenticateAsync(string key, CancellationToken cancellationToken);
}

internal sealed class ApiKeyAuthenticator(AppDbContext db, ITenantContext tenant, TimeProvider time) : IApiKeyAuthenticator
{
    private static readonly TimeSpan TouchEvery = TimeSpan.FromMinutes(5);

    public async Task<ApiKeyIdentity?> AuthenticateAsync(string key, CancellationToken cancellationToken)
    {
        if (Application.Tenancy.ApiKeys.ApiKeyFormat.Parse(key) is not var (tenantId, prefix, hash))
        {
            return null;
        }

        tenant.Set(tenantId, null);
        var record = await db.Set<KluczApi>().FirstOrDefaultAsync(k => k.Prefiks == prefix, cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        var expected = record?.SekretHash ?? new string('0', 64);
        var equal = System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(expected), System.Text.Encoding.ASCII.GetBytes(hash));
        if (record is null || !equal || !record.JestAktywny(now))
        {
            return null;
        }

        if (record.OstatnioUzyto is null || now - record.OstatnioUzyto > TouchEvery)
        {
            record.OznaczUzycie(now);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new ApiKeyIdentity(record.Id.Value, tenantId.Value, record.UtworzonyPrzez.Value);
    }
}
