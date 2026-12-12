using System.Globalization;
using MojeKpir.Application.Backup;
using MojeKpir.Infrastructure.Security;

namespace MojeKpir.Infrastructure.Backup;

/// <summary>Weryfikacja łańcucha audytu z wierszy archiwum tą samą kanonizacją co zapis (<see cref="AuditCanonical"/>): ciągłość seq, prev_hash i hash każdego wpisu.</summary>
internal sealed class AuditArchiveVerifier : IAuditArchiveVerifier
{
    public AuditArchiveVerification Verify(Guid tenantId, IEnumerable<DataObject> entriesOrderedBySeq)
    {
        ArgumentNullException.ThrowIfNull(entriesOrderedBySeq);
        long count = 0;
        var previous = AuditCanonical.Genesis;
        long seq = 0;
        foreach (var row in entriesOrderedBySeq)
        {
            AuditEntry entry;
            try
            {
                entry = Parse(row, tenantId);
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException or InvalidCastException or ArgumentException)
            {
                return new AuditArchiveVerification(false, count, seq, previous, seq + 1, "Wpis audytu ma niepoprawny format.");
            }

            if (entry.Seq != seq + 1)
            {
                return new AuditArchiveVerification(false, count, seq, previous, seq + 1, "Luka w numeracji wpisów.");
            }

            if (entry.PrevHash != previous)
            {
                return new AuditArchiveVerification(false, count, seq, previous, entry.Seq, "prev_hash nie zgadza się z poprzednim wpisem.");
            }

            if (AuditCanonical.ComputeHash(entry, entry.PrevHash) != entry.Hash)
            {
                return new AuditArchiveVerification(false, count, seq, previous, entry.Seq, "Hash wpisu nie zgadza się z jego treścią.");
            }

            previous = entry.Hash;
            seq = entry.Seq;
            count++;
        }

        return new AuditArchiveVerification(true, count, seq, previous, null, null);
    }

    private static AuditEntry Parse(DataObject row, Guid tenantId) => new()
    {
        Id = Guid.Parse(row["id"]!.GetValue<string>()),
        TenantId = tenantId,
        Seq = row["seq"]!.GetValue<long>(),
        OccurredAt = DateTimeOffset.Parse(row["occurred_at"]!.GetValue<string>(), CultureInfo.InvariantCulture),
        ActorType = row["actor_type"]!.GetValue<string>(),
        ActorId = row["actor_id"] is { } a ? Guid.Parse(a.GetValue<string>()) : null,
        Ip = Text(row, "ip"),
        UserAgent = Text(row, "user_agent"),
        Action = row["action"]!.GetValue<string>(),
        ResourceType = Text(row, "resource_type"),
        ResourceId = Text(row, "resource_id"),
        Outcome = row["outcome"]!.GetValue<string>(),
        OutcomeCode = Text(row, "outcome_code"),
        Before = row["before"] is { } before ? DataJson.Serialize(before) : null,
        After = row["after"] is { } after ? DataJson.Serialize(after) : null,
        CorrelationId = Text(row, "correlation_id"),
        PrevHash = row["prev_hash"]!.GetValue<string>(),
        Hash = row["hash"]!.GetValue<string>(),
    };

    private static string? Text(DataObject row, string name) => row[name] is { } n ? n.GetValue<string>() : null;
}
