namespace MojeKpir.Application.Identity.Sessions;

public sealed record TokenPair(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken, Guid SessionId) : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "sesja";

    string Security.IAuditSubject.ResourceId => SessionId.ToString();
}
