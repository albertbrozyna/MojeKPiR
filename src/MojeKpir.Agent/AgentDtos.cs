using MojeKpir.Application.Agent;
using System.Text.Json;
using MojeKpir.Application.Security;
using MojeKpir.Domain.Agent;

namespace MojeKpir.Agent;

public sealed record AgentWiadomoscDto(string Rola, string Tekst, DateTimeOffset Kiedy, IReadOnlyList<string>? Narzedzia);

/// <summary>Krok planu widoczny dla użytkownika (bez obrazów sprzed zmian i surowych odpowiedzi).</summary>
public sealed record AgentKrokDto(
    int N, string? Narzedzie, JsonElement? Argumenty, string Opis, string Efekt, bool Reczny, string? PowodReczny, bool Odwracalny, bool Zatwierdzony,
    string Status, int? Http, string? Blad, string? WynikCofniecia);

public sealed record AgentPlanDto(string Hash, int Wersja, string Podsumowanie, IReadOnlyList<AgentKrokDto> Kroki, string? RaportCofniecia);

public sealed record SesjaAgentaPodsumowanieDto(Guid Id, string Tytul, string Status, DateTimeOffset UtworzonoO, DateTimeOffset ZmienionoO, bool MaPlan);

public sealed record SesjaAgentaDto(
    Guid Id, string Tytul, string Status, DateTimeOffset UtworzonoO, DateTimeOffset ZmienionoO, IReadOnlyList<AgentWiadomoscDto> Wiadomosci, AgentPlanDto? Plan)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "agent-sesja";

    string IAuditSubject.ResourceId => Id.ToString();
}

/// <summary>Stan funkcji dla UI (dostępny także, gdy agent jest wyłączony).</summary>
public sealed record AgentStatusDto(bool Wlaczony, string? Dostawca, string? Model, bool DaneOpuszczajaSerwer, int MaksKrokowPlanu, int MaksZnakowWiadomosci);

internal static class AgentMapping
{
    public static SesjaAgentaDto Dto(SesjaAgenta s, AgentTranscript transkrypt, PlanAgenta? plan) => new(
        s.Id.Value, s.Tytul, s.Status.ToString(), s.UtworzonoO, s.ZmienionoO,
        [.. transkrypt.Wiadomosci.Select(m => new AgentWiadomoscDto(m.Rola, m.Tekst, m.Kiedy, m.Narzedzia))],
        plan is null ? null : Plan(plan, s.PlanHash ?? plan.Hash(), s.WersjaPlanu));

    public static AgentPlanDto Plan(PlanAgenta plan, string hash, int wersja) => new(
        hash, wersja, plan.Podsumowanie,
        [.. plan.Kroki.Select(k => new AgentKrokDto(
            k.N, k.Narzedzie, k.Argumenty is null ? null : JsonSerializer.SerializeToElement(k.Argumenty), k.Opis, k.Efekt, k.Reczny, k.PowodReczny, k.Odwracalny, k.Zatwierdzony,
            k.Status.ToString(), k.Http, k.Blad, k.WynikCofniecia))],
        plan.RaportCofniecia);

    public static SesjaAgentaPodsumowanieDto Podsumowanie(SesjaAgenta s) => new(s.Id.Value, s.Tytul, s.Status.ToString(), s.UtworzonoO, s.ZmienionoO, s.Plan is not null);
}

/// <summary>Szyfrowanie transkryptu i planu (envelope encryption, ADR-018) z wiązaniem do firmy i sesji (AAD) — przeniesienie szyfrogramu do innej sesji/firmy nie przejdzie.</summary>
internal sealed class AgentSessionCodec(IFieldEncryptor encryptor)
{
    public const string PurposeTranskrypt = AgentPurposes.Transkrypt;
    public const string PurposePlan = AgentPurposes.Plan;

    public Task<string> ProtectTranscriptAsync(AgentTranscript transcript, MojeKpir.Domain.SharedKernel.Primitives.TenantId tenant, Guid sessionId, CancellationToken cancellationToken) =>
        encryptor.EncryptAsync(AgentJson.Serialize(transcript), new EncryptionContext(tenant, PurposeTranskrypt, sessionId.ToString()), cancellationToken);

    public Task<string> ProtectPlanAsync(PlanAgenta plan, MojeKpir.Domain.SharedKernel.Primitives.TenantId tenant, Guid sessionId, CancellationToken cancellationToken) =>
        encryptor.EncryptAsync(AgentJson.Serialize(plan), new EncryptionContext(tenant, PurposePlan, sessionId.ToString()), cancellationToken);

    public async Task<AgentTranscript> ReadTranscriptAsync(SesjaAgenta s, CancellationToken cancellationToken) =>
        AgentJson.Deserialize<AgentTranscript>(await encryptor.DecryptAsync(s.Transkrypt, new EncryptionContext(s.TenantId, PurposeTranskrypt, s.Id.Value.ToString()), cancellationToken).ConfigureAwait(false))
        ?? new AgentTranscript();

    /// <summary>Plan lub <c>null</c>, gdy brak planu albo szyfrogram nie przechodzi uwierzytelnienia (podmiana/uszkodzenie) — wtedy plan jest traktowany jako naruszony i nie zostanie wykonany.</summary>
    public async Task<PlanAgenta?> ReadPlanAsync(SesjaAgenta s, CancellationToken cancellationToken)
    {
        if (s.Plan is null)
        {
            return null;
        }

        try
        {
            return AgentJson.Deserialize<PlanAgenta>(await encryptor.DecryptAsync(s.Plan, new EncryptionContext(s.TenantId, PurposePlan, s.Id.Value.ToString()), cancellationToken).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is System.Security.Cryptography.CryptographicException or JsonException or FormatException)
        {
            return null;
        }
    }
}
