using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Pomocnik scenariuszy biura (ADR-063): biuro z właścicielem, operatorami i grupami oraz firmy-klienci powiązane z biurem.</summary>
public sealed class BiuroWorld(ApiFactory factory)
{
    public const string Baza = "/api/v1/biuro";

    public AuthApi Api { get; } = new(factory);

    public ApiFactory Factory { get; } = factory;

    public sealed record Czlonek(Guid UserId, string Email, string Token);

    public sealed record Klient(Guid TenantId, string OwnerToken, Guid ZyczeniaRoleId, Guid AccountantRoleId, Guid ViewerRoleId);

    public Guid BiuroId { get; private set; }

    public Czlonek Owner { get; private set; } = null!;

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        return response.Content.Headers.ContentLength == 0 || response.StatusCode == HttpStatusCode.NoContent
            ? default
            : await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
    }

    public async Task<Czlonek> RegisterUserAsync()
    {
        var email = AuthApi.NewEmail();
        var tokens = await Api.RegisterAndLoginAsync(email);
        var id = (await Api.GetJsonAsync("/api/v1/account", tokens.AccessToken)).GetProperty("id").GetGuid();
        return new Czlonek(id, email, tokens.AccessToken);
    }

    public async Task<BiuroWorld> CreateOfficeAsync(string nazwa = "Biuro Testowe")
    {
        Owner = await RegisterUserAsync();
        using var response = await Api.PostAsync(Baza, new { nazwa }, Owner.Token);
        BiuroId = (await JsonAsync(response, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        return this;
    }

    /// <summary>Zaprasza e-mailem operatora z daną rolą i grupami; rejestruje konto, akceptuje zaproszenie.</summary>
    public async Task<Czlonek> AddOperatorAsync(string rola, params Guid[] grupy)
    {
        var user = await RegisterUserAsync();
        using var invite = await Api.PostAsync($"{Baza}/{BiuroId}/zaproszenia", new { email = user.Email, rola, grupy }, Owner.Token);
        await JsonAsync(invite, HttpStatusCode.Created);
        await Factory.DrainOutboxAsync();
        var token = Factory.Emails.TokenFor(user.Email, "zaproszenie do biura");
        using var accept = await Api.PostAsync($"/api/v1/me/zaproszenia-biura/{Uri.EscapeDataString(token)}/akceptuj", null, user.Token);
        await JsonAsync(accept, HttpStatusCode.OK);
        return user;
    }

    public async Task<Guid> CreateGroupAsync(string nazwa)
    {
        using var response = await Api.PostAsync($"{Baza}/{BiuroId}/grupy", new { nazwa, opis = (string?)null }, Owner.Token);
        return (await JsonAsync(response, HttpStatusCode.Created)).GetProperty("id").GetGuid();
    }

    public async Task SetGroupMembersAsync(Guid groupId, params Guid[] userIds)
    {
        using var response = await Api.SendAsync(HttpMethod.Put, $"{Baza}/{BiuroId}/grupy/{groupId}/czlonkowie", new { userIds }, Owner.Token);
        await JsonAsync(response, HttpStatusCode.OK);
    }

    public async Task<Klient> CreateClientAsync(string nazwa = "Klient JDG")
    {
        var user = await Api.RegisterAndLoginAsync();
        var (tenantId, token) = await Api.CreateFirmAsync(user.AccessToken, nazwa);
        return new Klient(
            tenantId, token, Guid.Empty, await Api.RoleIdAsync(token, "Accountant"), await Api.RoleIdAsync(token, "Viewer"));
    }

    /// <summary>Klient zaprasza biuro (sufit ról), biuro akceptuje: powiązanie aktywne. Zwraca id powiązania.</summary>
    public async Task<Guid> LinkByClientInvitationAsync(Klient klient, params Guid[] sufitRoleIds)
    {
        using var invite = await Api.PostAsync("/api/v1/dostep-biura/powiazania", new { biuroId = BiuroId, rolaIds = sufitRoleIds }, klient.OwnerToken);
        var id = (await JsonAsync(invite, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var accept = await Api.PostAsync($"{Baza}/{BiuroId}/powiazania/{id}/akceptuj", null, Owner.Token);
        await JsonAsync(accept, HttpStatusCode.OK);
        return id;
    }

    /// <summary>Biuro prosi, właściciel firmy zatwierdza (sufit ról). Zwraca id powiązania.</summary>
    public async Task<Guid> LinkByOfficeRequestAsync(Klient klient, params Guid[] sufitRoleIds)
    {
        using var request = await Api.PostAsync($"{Baza}/{BiuroId}/powiazania", new { tenantId = klient.TenantId }, Owner.Token);
        var id = (await JsonAsync(request, HttpStatusCode.Created)).GetProperty("id").GetGuid();
        using var approve = await Api.PostAsync($"/api/v1/dostep-biura/powiazania/{id}/zatwierdz", new { rolaIds = sufitRoleIds }, klient.OwnerToken);
        await JsonAsync(approve, HttpStatusCode.OK);
        return id;
    }

    public async Task SetAccessAsync(Klient klient, params (string Typ, Guid PodmiotId, Guid RolaId)[] wpisy)
    {
        using var response = await Api.SendAsync(
            HttpMethod.Put, $"{Baza}/{BiuroId}/klienci/{klient.TenantId}/dostep",
            new { wpisy = wpisy.Select(w => new { podmiotTyp = w.Typ, podmiotId = w.PodmiotId, rolaId = w.RolaId }).ToList() }, Owner.Token);
        await JsonAsync(response, HttpStatusCode.OK);
    }

    /// <summary>Przełącza operatora na klienta (token z <c>tid</c>); zwraca token albo status błędu.</summary>
    public async Task<(HttpStatusCode Status, string? Token)> SwitchAsync(Czlonek op, Guid tenantId)
    {
        using var response = await Api.PostAsync($"{Baza}/{BiuroId}/klienci/{tenantId}/przelacz", null, op.Token);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            return (response.StatusCode, null);
        }

        return (HttpStatusCode.OK, (await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("accessToken").GetString());
    }

    public static object Termin(string tytul = "Termin klienta") =>
        new { tytul, data = "2026-01-10", czestotliwosc = "Brak", interwal = 1, przesuniecie = "Brak", przypomnijDniWczesniej = new[] { 1 }, aktywny = true };
}
