using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class NumeracjaTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static object Seria(string kod = "FV", string[]? typy = null, string wzorzec = "FV/{NR}/{MM}/{RRRR}", string reset = "miesieczny") =>
        new { kod, nazwa = "Faktury", typyDokumentow = typy ?? ["FV"], wzorzec, reset };

    private async Task<(AuthApi Api, string Owner, string Viewer, Guid TenantId)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        return (api, token, viewer.AccessToken, tenantId);
    }

    [Fact]
    public async Task Serie_authz_walidacja_unikalnosc_typu_i_podglad_numeru()
    {
        var (api, owner, viewer, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/serie-numeracji", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/serie-numeracji", viewer)).ShouldBe(HttpStatusCode.OK);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/serie-numeracji", viewer, Seria())).ShouldBe(HttpStatusCode.Forbidden);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/serie-numeracji", owner, Seria(wzorzec: "FV/{MM}"))).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/serie-numeracji", owner, Seria(wzorzec: "FV/{NR}", reset: "roczny"))).ShouldBe(HttpStatusCode.BadRequest);

        using var ok = await api.PostAsync("/api/v1/serie-numeracji", Seria(), owner);
        ok.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = (await ok.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/serie-numeracji", owner, Seria("FV2"))).ShouldBe(HttpStatusCode.Conflict); // typ zajęty
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/serie-numeracji", owner, Seria("FV", ["FK"]))).ShouldBe(HttpStatusCode.Conflict); // kod zajęty

        var podglad = await api.GetJsonAsync($"/api/v1/serie-numeracji/{id}/nastepny-numer?data=2026-03-15", viewer);
        podglad.GetProperty("numer").GetString().ShouldBe("FV/1/03/2026");
        (await api.StatusOfAsync(HttpMethod.Get, $"/api/v1/serie-numeracji/{Guid.CreateVersion7()}/nastepny-numer", owner)).ShouldBe(HttpStatusCode.NotFound);

        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/serie-numeracji/{id}/dezaktywuj", owner)).ShouldBe(HttpStatusCode.NoContent);
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/serie-numeracji", owner, Seria("FV2"))).ShouldBe(HttpStatusCode.Created); // typ wolny po dezaktywacji
    }

    private async Task<string> NadajAsync(Guid tenantId, string typ, DateOnly data, bool zatwierdz = true)
    {
        using var scope = factory.Services.CreateScope();
        var sp = scope.ServiceProvider;
        sp.GetRequiredService<ITenantContext>().Set(new TenantId(tenantId), null);
        var uow = sp.GetRequiredService<IUnitOfWork>();
        await uow.BeginAsync(TestContext.Current.CancellationToken);
        var wynik = await sp.GetRequiredService<INumeracjaService>().NadajNumerAsync(typ, data, TestContext.Current.CancellationToken);
        wynik.IsSuccess.ShouldBeTrue(wynik.IsFailure ? wynik.Error.Message : string.Empty);
        if (zatwierdz)
        {
            await uow.CommitAsync(TestContext.Current.CancellationToken);
        }
        else
        {
            await uow.RollbackAsync(TestContext.Current.CancellationToken);
        }

        return wynik.Value;
    }

    [Fact]
    public async Task Rownolegle_nadawanie_numerow_nie_ma_luk_ani_duplikatow_a_rollback_nie_zostawia_luki()
    {
        var (api, owner, _, tenantId) = await SetupAsync();
        (await api.StatusOfAsync(HttpMethod.Post, "/api/v1/serie-numeracji", owner, Seria(wzorzec: "FV/{NR}/{RRRR}", reset: "roczny"))).ShouldBe(HttpStatusCode.Created);
        var data = new DateOnly(2026, 5, 10);

        var numery = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => Task.Run(() => NadajAsync(tenantId, "FV", data), TestContext.Current.CancellationToken)));
        numery.Order().ShouldBe(Enumerable.Range(1, 50).Select(n => $"FV/{n}/2026").Order());

        _ = await NadajAsync(tenantId, "FV", data, zatwierdz: false); // wycofane — nie zużywa numeru
        (await NadajAsync(tenantId, "FV", data)).ShouldBe("FV/51/2026");
        (await NadajAsync(tenantId, "FV", new DateOnly(2027, 1, 2))).ShouldBe("FV/1/2027"); // reset roczny
    }

    [Fact]
    public async Task Zmiana_wzorca_blokowana_po_wydaniu_numeru_w_okresie_i_izolacja_miedzy_firmami()
    {
        var (api, owner, _, tenantId) = await SetupAsync();
        using var created = await api.PostAsync("/api/v1/serie-numeracji", Seria(wzorzec: "FV/{NR}/{RRRR}", reset: "roczny"), owner);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken)).GetProperty("id").GetGuid();

        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/serie-numeracji/{id}", owner, Seria(wzorzec: "F/{NR}/{RRRR}", reset: "roczny"))).ShouldBe(HttpStatusCode.OK);
        _ = await NadajAsync(tenantId, "FV", DateOnly.FromDateTime(factory.TimeProvider.GetUtcNow().UtcDateTime));
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/serie-numeracji/{id}", owner, Seria(wzorzec: "X/{NR}/{RRRR}", reset: "roczny"))).ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/serie-numeracji/{id}", owner, Seria("FV", ["FV", "FK"], "F/{NR}/{RRRR}", "roczny"))).ShouldBe(HttpStatusCode.OK);

        var inny = await api.RegisterAndLoginAsync();
        var (_, innyToken) = await api.CreateFirmAsync(inny.AccessToken, "Inna");
        (await api.GetJsonAsync("/api/v1/serie-numeracji", innyToken)).GetArrayLength().ShouldBe(0);
        (await api.StatusOfAsync(HttpMethod.Put, $"/api/v1/serie-numeracji/{id}", innyToken, Seria())).ShouldBe(HttpStatusCode.NotFound);
        (await api.StatusOfAsync(HttpMethod.Post, $"/api/v1/serie-numeracji/{id}/dezaktywuj", innyToken)).ShouldBe(HttpStatusCode.NotFound);
    }
}
