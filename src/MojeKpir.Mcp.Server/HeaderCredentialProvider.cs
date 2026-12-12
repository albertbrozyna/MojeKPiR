using MojeKpir.Mcp.Api;

namespace MojeKpir.Mcp.Server;

/// <summary>
/// Transport HTTP: poświadczenia pochodzą wyłącznie z nagłówków żądania klienta MCP (<c>X-Api-Key</c> albo <c>Authorization: Bearer</c>),
/// więc wiele osób może używać jednego serwera bez współdzielenia klucza — i bez „otwartego” serwera z kluczem z konfiguracji.
/// </summary>
internal sealed class HeaderCredentialProvider(IHttpContextAccessor accessor) : IApiCredentialProvider
{
    public (string Header, string Value)? GetCredential()
    {
        var headers = accessor.HttpContext?.Request.Headers;
        if (headers is null)
        {
            return null;
        }

        var key = headers["X-Api-Key"].ToString();
        if (!string.IsNullOrWhiteSpace(key))
        {
            return ("X-Api-Key", key.Trim());
        }

        var authorization = headers.Authorization.ToString();
        return authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? ("Authorization", authorization.Trim()) : null;
    }
}
