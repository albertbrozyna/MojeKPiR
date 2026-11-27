using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Infrastructure.Persistence;
using Npgsql;

namespace MojeKpir.Infrastructure.Tenancy;

internal sealed class IdempotencyRecord : ITenantOwned
{
    public Guid Id { get; set; }

    public TenantId TenantId { get; set; }

    public Guid UserId { get; set; }

    public string Key { get; set; } = string.Empty;

    public string RequestHash { get; set; } = string.Empty;

    public bool Completed { get; set; }

    public string? ResponseJson { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class IdempotencyRecordConfiguration : IEntityTypeConfiguration<IdempotencyRecord>
{
    public void Configure(EntityTypeBuilder<IdempotencyRecord> builder)
    {
        builder.ToTable("idempotency_records");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.TenantId).IsRequired();
        builder.Property(x => x.Key).HasMaxLength(128);
        builder.Property(x => x.RequestHash).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.UserId, x.Key }).IsUnique();
    }
}

/// <summary>Rekordy idempotencji zapisywane w osobnych krótkich transakcjach (własny scope i kontekst bazy z kontekstem tenanta bieżącego żądania).</summary>
internal sealed class IdempotencyStore(IServiceScopeFactory scopes, ITenantContext tenant, TimeProvider time) : IIdempotencyStore
{
    /// <summary>Rekord „w toku” starszy niż ten czas uznajemy za porzucony (awaria procesu) i przejmujemy.</summary>
    private static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(5);

    public async Task<IdempotencyBegin> BeginAsync(string key, object request, Type? valueType, CancellationToken cancellationToken)
    {
        var requestHash = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request, request.GetType())));
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (tenantId, userId) = Identity();
        var now = time.GetUtcNow();

        var existing = await db.Set<IdempotencyRecord>().FirstOrDefaultAsync(r => r.UserId == userId && r.Key == key, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            db.Set<IdempotencyRecord>().Add(new IdempotencyRecord
            {
                Id = Guid.CreateVersion7(), TenantId = tenantId, UserId = userId, Key = key, RequestHash = requestHash, CreatedAt = now,
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return new IdempotencyBegin(IdempotencyState.Started, null);
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Równoległe żądanie z tym samym kluczem wygrało wyścig.
                return new IdempotencyBegin(IdempotencyState.InProgress, null);
            }
        }

        if (existing.RequestHash != requestHash)
        {
            return new IdempotencyBegin(IdempotencyState.Mismatch, null);
        }

        if (existing.Completed)
        {
            return new IdempotencyBegin(
                IdempotencyState.Completed,
                valueType is null || existing.ResponseJson is null ? null : JsonSerializer.Deserialize(existing.ResponseJson, valueType));
        }

        if (now - existing.CreatedAt < StaleAfter)
        {
            return new IdempotencyBegin(IdempotencyState.InProgress, null);
        }

        existing.CreatedAt = now;
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return new IdempotencyBegin(IdempotencyState.Started, null);
        }
        catch (DbUpdateConcurrencyException)
        {
            return new IdempotencyBegin(IdempotencyState.InProgress, null);
        }
    }

    public async Task CompleteAsync(string key, object? value, Type? valueType, CancellationToken cancellationToken)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = Identity().UserId;
        var record = await db.Set<IdempotencyRecord>().FirstAsync(r => r.UserId == userId && r.Key == key, cancellationToken).ConfigureAwait(false);
        record.Completed = true;
        record.ResponseJson = valueType is null ? null : JsonSerializer.Serialize(value, valueType);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task AbandonAsync(string key, CancellationToken cancellationToken)
    {
        using var scope = Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var userId = Identity().UserId;
        await db.Set<IdempotencyRecord>().Where(r => r.UserId == userId && r.Key == key && !r.Completed).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    private IServiceScope Scope()
    {
        var scope = scopes.CreateScope();
        scope.ServiceProvider.GetRequiredService<ITenantContext>().Set(tenant.Current, tenant.User);
        return scope;
    }

    private (TenantId TenantId, Guid UserId) Identity() =>
        (tenant.Current ?? throw new InvalidOperationException("Idempotencja wymaga kontekstu tenanta."),
         tenant.User?.Value ?? throw new InvalidOperationException("Idempotencja wymaga użytkownika."));
}
