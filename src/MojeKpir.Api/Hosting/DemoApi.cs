using System.Net.Http.Headers;
using System.Text.Json;
using MojeKpir.Application.Demo;

namespace MojeKpir.Api.Hosting;

/// <summary>Klient HTTP publicznego API dla danych demo (JSON po stronie Api; Application nie zna serializacji).</summary>
internal sealed class DemoApi(HttpClient client, string accessToken) : IDemoApi
{
    private const int MaksymalnieProb = 6;
    private const string KonfliktZapisu = "\"concurrency.conflict\"";

    public async Task<Guid> PostAsync(string path, object? body, CancellationToken cancellationToken)
    {
        for (var proba = 1; ; proba++)
        {
            try
            {
                return IdOf(await SendAsync(HttpMethod.Post, path, body is null ? null : JsonContent.Create(body), accessToken, client, cancellationToken).ConfigureAwait(false));
            }
            catch (DemoSeedException ex) when (proba < MaksymalnieProb && ex.Message.Contains(KonfliktZapisu, StringComparison.Ordinal))
            {
                // Zdarzenia przetwarzane w tle (rozrachunki, zapisy KPiR) mogą dotknąć tych samych rekordów; nic nie zapisano, więc ponowienie jest bezpieczne.
                await Task.Delay(TimeSpan.FromMilliseconds(500 * proba), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public async Task<Guid> PutAsync(string path, object body, CancellationToken cancellationToken) =>
        IdOf(await SendAsync(HttpMethod.Put, path, JsonContent.Create(body), accessToken, client, cancellationToken).ConfigureAwait(false));

    public Task<int> CountAsync(string path, string arrayProperty, CancellationToken cancellationToken) =>
        CountAsync(HttpMethod.Get, path, null, arrayProperty, cancellationToken);

    public Task<int> PostCountAsync(string path, string arrayProperty, CancellationToken cancellationToken) =>
        CountAsync(HttpMethod.Post, path, JsonContent.Create(new { }), arrayProperty, cancellationToken);

    private async Task<int> CountAsync(HttpMethod method, string path, HttpContent? content, string arrayProperty, CancellationToken cancellationToken)
    {
        var json = await SendAsync(method, path, content, accessToken, client, cancellationToken).ConfigureAwait(false);
        return json.ValueKind == JsonValueKind.Object && json.TryGetProperty(arrayProperty, out var array) && array.ValueKind == JsonValueKind.Array ? array.GetArrayLength() : 0;
    }

    public async Task<Guid> UploadAsync(string path, IReadOnlyDictionary<string, string> fields, string fileField, string fileName, string contentType, byte[] content, CancellationToken cancellationToken)
    {
        using var form = new MultipartFormDataContent("demo-" + Guid.CreateVersion7().ToString("N"));
        foreach (var (name, value) in fields)
        {
            form.Add(new StringContent(value), name);
        }

        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, fileField, fileName);
        return IdOf(await SendAsync(HttpMethod.Post, path, form, accessToken, client, cancellationToken).ConfigureAwait(false));
    }

    internal static async Task<JsonElement> SendAsync(HttpMethod method, string path, HttpContent? content, string? bearer, HttpClient client, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        if (bearer is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
        }

        using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new DemoSeedException($"{method} {path} -> {(int)response.StatusCode}: {(text.Length > 300 ? text[..300] : text)}"
                + (response.StatusCode == System.Net.HttpStatusCode.Forbidden ? ". Jeśli to wymóg MFA, uruchom instancję demo z Security:RequireMfaForPrivilegedRoles=false." : string.Empty));
        }

        return string.IsNullOrWhiteSpace(text) ? default : JsonDocument.Parse(text).RootElement.Clone();
    }

    private static Guid IdOf(JsonElement json) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty("id", out var id) && id.TryGetGuid(out var guid) ? guid : Guid.Empty;
}

internal sealed class DemoApiFactory : IDemoApiFactory
{
    public async Task<(IDemoApi Api, Guid TenantId)> OpenAsync(HttpClient client, string email, string password, string tenantName, CancellationToken cancellationToken)
    {
        var login = await DemoApi.SendAsync(HttpMethod.Post, "/api/v1/auth/login", JsonContent.Create(new { email, password }), null, client, cancellationToken).ConfigureAwait(false);
        var token = login.GetProperty("accessToken").GetString()!;
        var firm = await DemoApi.SendAsync(HttpMethod.Post, "/api/v1/firmy", JsonContent.Create(new { nazwa = tenantName }), token, client, cancellationToken).ConfigureAwait(false);
        var tenantId = firm.GetProperty("id").GetGuid();
        var switched = await DemoApi.SendAsync(HttpMethod.Post, "/api/v1/auth/switch-tenant", JsonContent.Create(new { tenantId }), token, client, cancellationToken).ConfigureAwait(false);
        return (new DemoApi(client, switched.GetProperty("accessToken").GetString()!), tenantId);
    }
}
