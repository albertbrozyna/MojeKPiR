using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.Tenancy;
using MojeKpir.Infrastructure.Persistence;

namespace MojeKpir.Infrastructure.Security;

internal sealed class AuditEntry
{
    public Guid Id { get; set; }

    public Guid? TenantId { get; set; }

    public long Seq { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public string ActorType { get; set; } = string.Empty;

    public Guid? ActorId { get; set; }

    public string? Ip { get; set; }

    public string? UserAgent { get; set; }

    public string Action { get; set; } = string.Empty;

    public string? ResourceType { get; set; }

    public string? ResourceId { get; set; }

    public string Outcome { get; set; } = string.Empty;

    public string? OutcomeCode { get; set; }

    public string? Before { get; set; }

    public string? After { get; set; }

    public string? CorrelationId { get; set; }

    /// <summary>Biuro rachunkowe, w imieniu którego działał operator (aktor OfficeOperator); null dla pozostałych wpisów.</summary>
    public Guid? BiuroId { get; set; }

    public string PrevHash { get; set; } = string.Empty;

    public string Hash { get; set; } = string.Empty;
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("audit_entries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.ActorType).HasMaxLength(16);
        builder.Property(x => x.Ip).HasMaxLength(45);
        builder.Property(x => x.UserAgent).HasMaxLength(200);
        builder.Property(x => x.Action).HasMaxLength(200);
        builder.Property(x => x.ResourceType).HasMaxLength(100);
        builder.Property(x => x.ResourceId).HasMaxLength(200);
        builder.Property(x => x.Outcome).HasMaxLength(16);
        builder.Property(x => x.OutcomeCode).HasMaxLength(200);
        builder.Property(x => x.Before).HasColumnType("jsonb");
        builder.Property(x => x.After).HasColumnType("jsonb");
        builder.Property(x => x.CorrelationId).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.ActorType, x.Seq }).HasDatabaseName("ix_audit_entries_tenant_actor_type_seq");
        builder.Property(x => x.PrevHash).HasMaxLength(64);
        builder.Property(x => x.Hash).HasMaxLength(64);
        builder.HasIndex(x => new { x.TenantId, x.Seq }).IsUnique().AreNullsDistinct(false);
        builder.HasIndex(x => new { x.TenantId, x.OccurredAt });
        builder.HasIndex(x => new { x.TenantId, x.ResourceType, x.ResourceId });
    }
}

/// <summary>Głowa łańcucha audytu: <c>tenant_id</c> = <see cref="Guid.Empty"/> dla łańcucha instancji.</summary>
internal sealed class AuditChainHead
{
    public Guid TenantId { get; set; }

    public long Seq { get; set; }

    public string Hash { get; set; } = string.Empty;
}

internal sealed class AuditChainHeadConfiguration : IEntityTypeConfiguration<AuditChainHead>
{
    public void Configure(EntityTypeBuilder<AuditChainHead> builder)
    {
        builder.ToTable("audit_chain_heads");
        builder.HasKey(x => x.TenantId);
        builder.Property(x => x.TenantId).ValueGeneratedNever();
        builder.Property(x => x.Hash).HasMaxLength(64);
    }
}

internal static class AuditCanonical
{
    public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";

    public static DateTimeOffset Truncate(DateTimeOffset value) => new(value.UtcTicks - (value.UtcTicks % 10), TimeSpan.Zero);

    /// <summary>Kanoniczny JSON: posortowane klucze, bez białych znaków; wejście jsonb (po odczycie) daje ten sam wynik co przed zapisem.</summary>
    public static string Canonicalize(JsonNode? node) => Sort(node)?.ToJsonString(new JsonSerializerOptions { WriteIndented = false }) ?? "null";

    public static JsonNode? ParseOrNull(string? json) => string.IsNullOrEmpty(json) ? null : JsonNode.Parse(json);

    public static string ComputeHash(AuditEntry e, string prevHash)
    {
        var obj = new JsonObject
        {
            ["action"] = e.Action,
            ["actor_id"] = e.ActorId?.ToString(),
            ["actor_type"] = e.ActorType,
            ["after"] = ParseOrNull(e.After),
            ["before"] = ParseOrNull(e.Before),
            ["correlation_id"] = e.CorrelationId,
            ["id"] = e.Id.ToString(),
            ["ip"] = e.Ip,
            ["occurred_at"] = Truncate(e.OccurredAt).UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture),
            ["outcome"] = e.Outcome,
            ["outcome_code"] = e.OutcomeCode,
            ["prev_hash"] = prevHash,
            ["resource_id"] = e.ResourceId,
            ["resource_type"] = e.ResourceType,
            ["seq"] = e.Seq,
            ["tenant_id"] = e.TenantId?.ToString(),
            ["user_agent"] = e.UserAgent,
        };

        // Pole dodane po łańcuchach istniejących wpisów: obecne w skrócie tylko gdy ustawione (wpisy sprzed zmiany nadal się weryfikują).
        if (e.BiuroId is { } biuro)
        {
            obj["biuro_id"] = biuro.ToString();
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Canonicalize(obj))));
    }

    private static JsonNode? Sort(JsonNode? node) => node switch
    {
        JsonObject o => new JsonObject(o.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => KeyValuePair.Create(p.Key, Sort(p.Value?.DeepClone())))),
        JsonArray a => new JsonArray([.. a.Select(i => Sort(i?.DeepClone()))]),
        _ => node?.DeepClone(),
    };
}

/// <summary>Zapis i weryfikacja łańcucha audytu. Głowa łańcucha blokowana <c>FOR UPDATE</c> — zapisy jednego tenanta są szeregowane (ciągłe <c>seq</c>).</summary>
internal sealed class AuditLogWriter(
    AppDbContext db, ITenantContext tenant, IClientInfo client, IIdGenerator ids, TimeProvider time, IServiceScopeFactory scopes) : IAuditLog
{
    public async Task AppendAsync(AuditRecord record, CancellationToken cancellationToken)
    {
        var chain = tenant.Current?.Value ?? Guid.Empty;
        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO audit_chain_heads (tenant_id, seq, hash) VALUES ({chain}, 0, {AuditCanonical.Genesis}) ON CONFLICT (tenant_id) DO NOTHING", cancellationToken).ConfigureAwait(false);
        var head = (await db.Database.SqlQuery<HeadRow>(
            $"SELECT seq AS \"Seq\", hash AS \"Hash\" FROM audit_chain_heads WHERE tenant_id = {chain} FOR UPDATE").ToListAsync(cancellationToken).ConfigureAwait(false))[0];

        var entry = new AuditEntry
        {
            Id = ids.NewId(),
            TenantId = tenant.Current?.Value,
            Seq = head.Seq + 1,
            OccurredAt = AuditCanonical.Truncate(time.GetUtcNow()),
            ActorType = record.ActorType.ToString(),
            ActorId = record.ActorId,
            Ip = client.IpAddress is { Length: > 45 } ip ? ip[..45] : client.IpAddress,
            UserAgent = client.UserAgent is { Length: > 200 } ua ? ua[..200] : client.UserAgent,
            Action = record.Action,
            ResourceType = record.ResourceType,
            ResourceId = record.ResourceId,
            Outcome = record.Outcome.ToString(),
            OutcomeCode = record.OutcomeCode,
            Before = record.Before is { Count: > 0 } ? JsonSerializer.Serialize(record.Before) : null,
            After = record.After is { Count: > 0 } ? JsonSerializer.Serialize(record.After) : null,
            CorrelationId = Activity.Current?.TraceId.ToString(),
            BiuroId = record.OfficeId,
            PrevHash = head.Hash,
        };
        entry.Hash = AuditCanonical.ComputeHash(entry, head.Hash);

        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO audit_entries (id, tenant_id, seq, occurred_at, actor_type, actor_id, ip, user_agent, action, resource_type, resource_id,
                                       outcome, outcome_code, before, after, correlation_id, biuro_id, prev_hash, hash)
            VALUES ({entry.Id}, {entry.TenantId}, {entry.Seq}, {entry.OccurredAt}, {entry.ActorType}, {entry.ActorId}, {entry.Ip}, {entry.UserAgent},
                    {entry.Action}, {entry.ResourceType}, {entry.ResourceId}, {entry.Outcome}, {entry.OutcomeCode},
                    CAST({entry.Before} AS jsonb), CAST({entry.After} AS jsonb), {entry.CorrelationId}, {entry.BiuroId}, {entry.PrevHash}, {entry.Hash})
            """, cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlAsync($"UPDATE audit_chain_heads SET seq = {entry.Seq}, hash = {entry.Hash} WHERE tenant_id = {chain}", cancellationToken).ConfigureAwait(false);
    }

    public async Task AppendIndependentAsync(AuditRecord record, TenantId? tenantId, Guid? actorId, CancellationToken cancellationToken)
    {
        using var scope = scopes.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(tenantId, actorId is { } a ? new MojeKpir.Domain.Identity.UserId(a) : null);
        var writer = sp.GetRequiredService<IAuditLog>();
        var scopedDb = sp.GetRequiredService<AppDbContext>();
        await using var tx = await scopedDb.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await writer.AppendAsync(record, cancellationToken).ConfigureAwait(false);
        await tx.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<AuditEntryDto>> QueryAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        var t = TenantGuid();
        var q = db.Set<AuditEntry>().AsNoTracking().Where(e => e.TenantId == t);
        if (query.From is { } from)
        {
            q = q.Where(e => e.OccurredAt >= from);
        }

        if (query.To is { } to)
        {
            q = q.Where(e => e.OccurredAt <= to);
        }

        if (query.ActorId is { } actor)
        {
            q = q.Where(e => e.ActorId == actor);
        }

        if (!string.IsNullOrEmpty(query.Action))
        {
            q = q.Where(e => e.Action == query.Action);
        }

        if (!string.IsNullOrEmpty(query.ResourceType))
        {
            q = q.Where(e => e.ResourceType == query.ResourceType);
        }

        if (!string.IsNullOrEmpty(query.ResourceId))
        {
            q = q.Where(e => e.ResourceId == query.ResourceId);
        }

        if (!string.IsNullOrEmpty(query.ActorType))
        {
            q = q.Where(e => e.ActorType == query.ActorType);
        }

        if (query.BeforeSeq is { } before)
        {
            q = q.Where(e => e.Seq < before);
        }

        var rows = await q.OrderByDescending(e => e.Seq).Take(Math.Clamp(query.Limit, 1, 200)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(ToDto).ToList();
    }

    public async Task<AuditEntryDto?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var t = TenantGuid();
        var row = await db.Set<AuditEntry>().AsNoTracking().FirstOrDefaultAsync(e => e.TenantId == t && e.Id == id, cancellationToken).ConfigureAwait(false);
        return row is null ? null : ToDto(row);
    }

    public async Task<AuditVerification> VerifyAsync(long? fromSeq, long? toSeq, CancellationToken cancellationToken)
    {
        var t = TenantGuid();
        var from = Math.Max(1, fromSeq ?? 1);
        var q = db.Set<AuditEntry>().AsNoTracking().Where(e => e.TenantId == t && e.Seq >= from);
        if (toSeq is { } to)
        {
            q = q.Where(e => e.Seq <= to);
        }

        var rows = await q.OrderBy(e => e.Seq).ToListAsync(cancellationToken).ConfigureAwait(false);
        var previous = from == 1
            ? AuditCanonical.Genesis
            : (await db.Set<AuditEntry>().AsNoTracking().Where(e => e.TenantId == t && e.Seq == from - 1).Select(e => e.Hash).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false));
        var expectedSeq = from;
        foreach (var row in rows)
        {
            if (row.Seq != expectedSeq)
            {
                return new AuditVerification(false, expectedSeq - from, expectedSeq, "Luka w numeracji wpisów.");
            }

            if (previous is not null && row.PrevHash != previous)
            {
                return new AuditVerification(false, expectedSeq - from, row.Seq, "prev_hash nie zgadza się z poprzednim wpisem.");
            }

            if (AuditCanonical.ComputeHash(row, row.PrevHash) != row.Hash)
            {
                return new AuditVerification(false, expectedSeq - from, row.Seq, "Hash wpisu nie zgadza się z jego treścią.");
            }

            previous = row.Hash;
            expectedSeq++;
        }

        if (toSeq is null)
        {
            var head = await db.Set<AuditChainHead>().AsNoTracking().FirstOrDefaultAsync(h => h.TenantId == t, cancellationToken).ConfigureAwait(false);
            if (head is not null && (head.Seq != expectedSeq - 1 || (rows.Count > 0 && head.Hash != rows[^1].Hash)))
            {
                return new AuditVerification(false, rows.Count, head.Seq, "Głowa łańcucha nie zgadza się z ostatnim wpisem (obcięcie łańcucha).");
            }
        }

        return new AuditVerification(true, rows.Count, null, null);
    }

    private Guid TenantGuid() => tenant.Current?.Value ?? throw new InvalidOperationException("Audyt tenanta wymaga kontekstu tenanta.");

    private static AuditEntryDto ToDto(AuditEntry e) => new(
        e.Id, e.Seq, e.OccurredAt, e.ActorType, e.ActorId, e.Ip, e.Action, e.ResourceType, e.ResourceId, e.Outcome, e.OutcomeCode,
        e.Before, e.After, e.Hash, e.BiuroId);

    private sealed record HeadRow(long Seq, string Hash);
}

/// <summary>Różnice właściwości encji tenanta (przed zapisem), z maskowaniem pól <see cref="WrazliweAttribute"/> oraz pól hashy/tokenów.</summary>
internal sealed partial class AuditChangeCollector(AppDbContext db) : IAuditChangeCollector
{
    private static readonly string[] AlwaysMasked = ["Hash", "TokenHash", "Password", "Secret", "Token"];

    public AuditChanges Collect()
    {
        var before = new Dictionary<string, IReadOnlyDictionary<string, string?>>();
        var after = new Dictionary<string, IReadOnlyDictionary<string, string?>>();
        foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            if (entry.Entity is not (ITenantOwned or Tenant))
            {
                continue;
            }

            var type = entry.Metadata.ClrType;
            var key = $"{type.Name}:{Klucz(entry)}";
            var oldValues = new Dictionary<string, string?>();
            var newValues = new Dictionary<string, string?>();
            foreach (var property in entry.Properties.Where(p => !p.Metadata.IsShadowProperty() || p.Metadata.Name.StartsWith('_')))
            {
                var name = property.Metadata.Name.TrimStart('_');
                if (entry.State == EntityState.Modified && !property.IsModified)
                {
                    continue;
                }

                var masked = IsMasked(type, property.Metadata.Name);
                if (entry.State != EntityState.Added)
                {
                    oldValues[name] = Format(property.OriginalValue, masked);
                }

                if (entry.State != EntityState.Deleted)
                {
                    newValues[name] = Format(property.CurrentValue, masked);
                }
            }

            if (oldValues.Count > 0)
            {
                before[key] = oldValues;
            }

            if (newValues.Count > 0)
            {
                after[key] = newValues;
            }
        }

        return new AuditChanges(before, after);
    }

    /// <summary>Wartość klucza głównego; klucz złożony (wiersze powiązań) — części połączone znakiem <c>+</c>.</summary>
    private static string Klucz(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry) => string.Join(
        '+', entry.Metadata.FindPrimaryKey()!.Properties.Select(p => entry.Property(p.Name)).Select(p => p.CurrentValue ?? p.OriginalValue));

    private static bool IsMasked(Type type, string property) =>
        property.StartsWith('_')
            ? false
            : type.GetProperty(property)?.GetCustomAttribute<WrazliweAttribute>() is not null || AlwaysMasked.Any(m => property.Contains(m, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Szyfrogram też jest maskowany: dziennik jest niezmienny, więc jego kopii nie dałoby się przeszyfrować po wycieku klucza.
    /// </summary>
    private static string? Format(object? value, bool masked) => masked ? "***" : Tekst(value) is { } tekst ? Szyfrogram().Replace(tekst, "***") : null;

    [GeneratedRegex(@"\bv1\.[0-9]+\.[A-Za-z0-9_-]{16}\.[A-Za-z0-9_-]{22,}", RegexOptions.CultureInvariant)]
    private static partial Regex Szyfrogram();

    private static string? Tekst(object? value) => value switch
    {
        null => null,
        System.Collections.IEnumerable list and not string => string.Join(',', list.Cast<object?>().Select(i => Convert.ToString(i, CultureInfo.InvariantCulture))),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture),
    };
}
