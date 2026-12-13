using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Shouldly;
using Xunit;

namespace MojeKpir.Testing;

public sealed record Tokens(string AccessToken, string RefreshToken, Guid SessionId);

/// <summary>Pomocnik przepływów uwierzytelniania na <see cref="ApiFactory"/> (e-maile zbierane przez <see cref="CollectingEmailSender"/>).</summary>
public sealed class AuthApi(ApiFactory factory)
{
    public const string Password = "correct horse battery staple";

    public HttpClient Client { get; } = factory.CreateClient();

    public static string NewEmail() => $"user-{Guid.CreateVersion7():N}@example.test";

    public Task<HttpResponseMessage> PostAsync(string path, object? body, string? bearer = null) =>
        SendAsync(HttpMethod.Post, path, body, bearer);

    public async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null, string? bearer = null)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        return await Client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    public async Task RegisterAndConfirmAsync(string email, string password = Password)
    {
        using var register = await PostAsync("/api/v1/auth/register", new { email, password });
        register.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        await factory.DrainOutboxAsync();
        var token = factory.Emails.TokenFor(email, "potwierdź adres");
        using var confirm = await PostAsync("/api/v1/auth/confirm-email", new { email, token });
        confirm.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    public async Task<Tokens> LoginAsync(string email, string password = Password)
    {
        using var response = await PostAsync("/api/v1/auth/login", new { email, password });
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return await ReadTokensAsync(response);
    }

    public async Task<Tokens> RegisterAndLoginAsync(string? email = null)
    {
        email ??= NewEmail();
        await RegisterAndConfirmAsync(email);
        return await LoginAsync(email);
    }

    public static async Task<Tokens> ReadTokensAsync(HttpResponseMessage response)
    {
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return new Tokens(
            json.GetProperty("accessToken").GetString()!,
            json.GetProperty("refreshToken").GetString()!,
            json.GetProperty("sessionId").GetGuid());
    }

    public async Task<HttpStatusCode> AccountStatusAsync(string bearer)
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/account", bearer: bearer);
        return response.StatusCode;
    }
}

public static class TenancyTestExtensions
{
    /// <summary>Tworzy firmę i zwraca token z kontekstem tej firmy (po przełączeniu).</summary>
    public static async Task<(Guid TenantId, string AccessToken)> CreateFirmAsync(this AuthApi api, string accessToken, string name = "Firma testowa")
    {
        using var create = await api.PostAsync("/api/v1/firmy", new { nazwa = name }, accessToken);
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        var tenantId = json.GetProperty("id").GetGuid();
        return (tenantId, await api.SwitchAsync(accessToken, tenantId));
    }

    public static async Task<string> SwitchAsync(this AuthApi api, string accessToken, Guid tenantId)
    {
        using var response = await api.PostAsync("/api/v1/auth/switch-tenant", new { tenantId }, accessToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
        return json.GetProperty("accessToken").GetString()!;
    }

    public static async Task<JsonElement> GetJsonAsync(this AuthApi api, string path, string bearer)
    {
        using var response = await api.SendAsync(HttpMethod.Get, path, bearer: bearer);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    /// <summary>GET bez tokena (endpointy publiczne), oczekuje 200 i zwraca JSON.</summary>
    public static async Task<JsonElement> GetJsonAnonymousAsync(this AuthApi api, string path)
    {
        using var response = await api.SendAsync(HttpMethod.Get, path);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, path);
        return await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public static async Task<HttpStatusCode> StatusOfAsync(this AuthApi api, HttpMethod method, string path, string bearer, object? body = null)
    {
        using var response = await api.SendAsync(method, path, body, bearer);
        return response.StatusCode;
    }

    public static async Task<Guid> RoleIdAsync(this AuthApi api, string bearer, string templateCode)
    {
        var roles = await api.GetJsonAsync("/api/v1/role", bearer);
        return roles.EnumerateArray().Single(r => r.GetProperty("kodSzablonu").ValueKind == JsonValueKind.String
            && r.GetProperty("kodSzablonu").GetString() == templateCode).GetProperty("id").GetGuid();
    }

    /// <summary>Rejestruje użytkownika, zaprasza go do firmy z rolą szablonową, akceptuje zaproszenie; zwraca jego token z kontekstem firmy.</summary>
    public static async Task<(Guid UserId, string AccessToken, string Email)> AddMemberAsync(
        this AuthApi api, ApiFactory factory, string ownerToken, Guid tenantId, string templateCode)
    {
        var email = AuthApi.NewEmail();
        var member = await api.RegisterAndLoginAsync(email);
        var roleId = await api.RoleIdAsync(ownerToken, templateCode);
        using var invite = await api.PostAsync("/api/v1/zaproszenia", new { email, rolaId = roleId }, ownerToken);
        invite.StatusCode.ShouldBe(HttpStatusCode.Created);
        await factory.DrainOutboxAsync();
        var token = factory.Emails.TokenFor(email, "zaproszenie do firmy");
        using var accept = await api.PostAsync($"/api/v1/me/zaproszenia/{Uri.EscapeDataString(token)}/akceptuj", null, member.AccessToken);
        accept.StatusCode.ShouldBe(HttpStatusCode.OK);
        var account = await api.GetJsonAsync("/api/v1/account", member.AccessToken);
        return (account.GetProperty("id").GetGuid(), await api.SwitchAsync(member.AccessToken, tenantId), email);
    }

    /// <summary>Dodaje członka z rolą własną bez żadnych uprawnień (do testów 403); zwraca jego token z kontekstem firmy.</summary>
    public static async Task<(Guid UserId, string AccessToken, string Email)> AddMemberWithoutPermissionsAsync(
        this AuthApi api, ApiFactory factory, string ownerToken, Guid tenantId)
    {
        var member = await api.AddMemberAsync(factory, ownerToken, tenantId, "Viewer");
        using var create = await api.PostAsync("/api/v1/role", new { nazwa = "Bez uprawnień " + Guid.CreateVersion7(), uprawnienia = new List<string>() }, ownerToken);
        create.StatusCode.ShouldBe(HttpStatusCode.Created);
        var emptyRole = (await create.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();
        var viewerRole = await api.RoleIdAsync(ownerToken, "Viewer");
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/czlonkowie/{member.UserId}/role/{emptyRole}", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Delete, $"/api/v1/czlonkowie/{member.UserId}/role/{viewerRole}", ownerToken)).ShouldBe(HttpStatusCode.NoContent);
        return member;
    }
}
