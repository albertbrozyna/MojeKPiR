using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests.Identity;

internal sealed record Tokens(string AccessToken, string RefreshToken, Guid SessionId);

/// <summary>Pomocnik przepływów uwierzytelniania na <see cref="ApiFactory"/> (e-maile zbierane przez <see cref="CollectingEmailSender"/>).</summary>
internal sealed class AuthApi(ApiFactory factory)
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
