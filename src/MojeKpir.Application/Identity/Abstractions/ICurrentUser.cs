using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Bieżący uwierzytelniony użytkownik (implementacja w Api z <c>HttpContext</c>).</summary>
public interface ICurrentUser
{
    UserId? UserId { get; }

    SesjaId? SessionId { get; }

    /// <summary>Tenant z claimu <c>tid</c> (wybrany przez przełączenie firmy).</summary>
    MojeKpir.Domain.SharedKernel.Primitives.TenantId? TenantId { get; }

    IReadOnlyCollection<string> AuthenticationMethods { get; }

    /// <summary>Chwila ostatniego silnego uwierzytelnienia (claim <c>auth_time</c>); <c>null</c> dla kluczy API.</summary>
    DateTimeOffset? AuthTime { get; }

    /// <summary>Żądanie uwierzytelnione kluczem API (nie sesją użytkownika).</summary>
    bool IsApiKey { get; }

    Guid? ApiKeyId { get; }
}
