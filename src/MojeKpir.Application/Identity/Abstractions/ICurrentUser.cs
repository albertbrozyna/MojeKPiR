using MojeKpir.Domain.Identity;

namespace MojeKpir.Application.Identity.Abstractions;

/// <summary>Bieżący uwierzytelniony użytkownik (implementacja w Api z <c>HttpContext</c>).</summary>
public interface ICurrentUser
{
    UserId? UserId { get; }

    SesjaId? SessionId { get; }

    IReadOnlyCollection<string> AuthenticationMethods { get; }
}
