using System.Net;
using System.Text.Json;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

/// <summary>Wygląd interfejsu (ADR-118): wybór zapisany na koncie, domyślna paleta firmy, uprawnienia, walidacja i izolacja.</summary>
public sealed class WygladTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Adres = "/api/v1/wyglad";

    private static (string? Tryb, string? Paleta, string? Firmy, bool Moze) Stan(JsonElement e) =>
        (e.GetProperty("tryb").GetString(), e.GetProperty("paleta").GetString(), e.GetProperty("paletaFirmy").GetString(), e.GetProperty("mozeZmienicFirme").GetBoolean());

    [Fact]
    public async Task Wybor_konta_i_domyslna_paleta_firmy()
    {
        var api = new AuthApi(factory);
        var (tenant, owner) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken);
        var viewer = (await api.AddMemberAsync(factory, owner, tenant, "Viewer")).AccessToken;
        var bezFirmy = (await api.RegisterAndLoginAsync()).AccessToken;
        var (_, inna) = await api.CreateFirmAsync((await api.RegisterAndLoginAsync()).AccessToken, "Inna");
        Task<HttpStatusCode> PutAsync(string adres, object body, string? token) => StatusAsync(api.SendAsync(HttpMethod.Put, adres, body, token));

        (await StatusAsync(api.SendAsync(HttpMethod.Get, Adres, null, null))).ShouldBe(HttpStatusCode.Unauthorized);
        (await PutAsync(Adres, new { tryb = "ciemny" }, null)).ShouldBe(HttpStatusCode.Unauthorized);
        (await PutAsync($"{Adres}/firma", new { paleta = "granat" }, null)).ShouldBe(HttpStatusCode.Unauthorized);
        (await PutAsync($"{Adres}/firma", new { paleta = "granat" }, viewer)).ShouldBe(HttpStatusCode.Forbidden);
        Stan(await api.GetJsonAsync(Adres, owner)).ShouldBe((null, null, null, true));
        Stan(await api.GetJsonAsync(Adres, viewer)).ShouldBe((null, null, null, false));

        foreach (var zle in new object[] { new { tryb = "teczowy" }, new { paleta = "Las" }, new { paleta = "x\n" }, new { paleta = new string('a', 33) } })
        {
            (await PutAsync(Adres, zle, owner)).ShouldBe(HttpStatusCode.BadRequest);
        }

        (await PutAsync($"{Adres}/firma", new { paleta = "<b>" }, owner)).ShouldBe(HttpStatusCode.BadRequest);

        // Wybór jednej osoby nie zmienia wyglądu innym; paleta firmy dotyczy tylko jej członków.
        (await PutAsync(Adres, new { tryb = "ciemny", paleta = "sliwka" }, owner)).ShouldBe(HttpStatusCode.NoContent);
        (await PutAsync(Adres, new { tryb = "jasny", paleta = "sliwka" }, owner)).ShouldBe(HttpStatusCode.NoContent);
        (await PutAsync($"{Adres}/firma", new { paleta = "miedz" }, owner)).ShouldBe(HttpStatusCode.NoContent);
        (await PutAsync($"{Adres}/firma", new { paleta = "granat" }, owner)).ShouldBe(HttpStatusCode.NoContent);
        Stan(await api.GetJsonAsync(Adres, owner)).ShouldBe(("jasny", "sliwka", "granat", true));
        Stan(await api.GetJsonAsync(Adres, viewer)).ShouldBe((null, null, "granat", false));
        Stan(await api.GetJsonAsync(Adres, inna)).ShouldBe((null, null, null, true));
        Stan(await api.GetJsonAsync(Adres, bezFirmy)).ShouldBe((null, null, null, false));

        (await PutAsync(Adres, new { }, owner)).ShouldBe(HttpStatusCode.NoContent);
        (await PutAsync($"{Adres}/firma", new { }, owner)).ShouldBe(HttpStatusCode.NoContent);
        Stan(await api.GetJsonAsync(Adres, owner)).ShouldBe((null, null, null, true));
    }

    private static async Task<HttpStatusCode> StatusAsync(Task<HttpResponseMessage> zadanie)
    {
        using var odpowiedz = await zadanie;
        return odpowiedz.StatusCode;
    }
}
