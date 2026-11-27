using Microsoft.IdentityModel.JsonWebTokens;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Domain.Identity;

namespace MojeKpir.Api.Identity;

/// <summary>Bieżący użytkownik z claimów access tokenu (<c>sub</c>, <c>sid</c>, <c>amr</c>); bez mapowania claimów.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private System.Security.Claims.ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public UserId? UserId => ParseGuid(JwtRegisteredClaimNames.Sub) is { } id ? new UserId(id) : null;

    public SesjaId? SessionId => ParseGuid("sid") is { } id ? new SesjaId(id) : null;

    public MojeKpir.Domain.SharedKernel.Primitives.TenantId? TenantId =>
        ParseGuid("tid") is { } id ? new MojeKpir.Domain.SharedKernel.Primitives.TenantId(id) : null;

    public DateTimeOffset? AuthTime =>
        long.TryParse(Principal?.FindFirst("auth_time")?.Value, out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;

    public bool IsApiKey => Principal?.FindFirst("apikey_id") is not null;

    public Guid? ApiKeyId => ParseGuid("apikey_id");

    public IReadOnlyCollection<string> AuthenticationMethods =>
        Principal?.FindAll("amr").Select(c => c.Value).ToArray() ?? [];

    private Guid? ParseGuid(string claim) =>
        Guid.TryParse(Principal?.FindFirst(claim)?.Value, out var value) ? value : null;
}

internal sealed class HttpClientInfo(IHttpContextAccessor accessor) : IClientInfo
{
    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public string? UserAgent => accessor.HttpContext?.Request.Headers.UserAgent.ToString() is { Length: > 0 } ua ? ua : null;
}
