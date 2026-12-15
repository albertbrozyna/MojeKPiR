using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Reguly;
using MojeKpir.Testing;

namespace MojeKpir.Api.IntegrationTests;

public sealed class RulesEndpointTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task<(AuthApi Api, string Token, string ViewerToken)> SetupAsync()
    {
        var api = new AuthApi(factory);
        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, token) = await api.CreateFirmAsync(owner.AccessToken);
        var viewer = await api.AddMemberAsync(factory, token, tenantId, "Viewer");
        return (api, token, viewer.AccessToken);
    }

    [Fact]
    public async Task Reguly_na_dzien_historia_i_katalog_sa_dostepne_dla_wszystkich_rol_ale_nie_anonimowo()
    {
        var (api, owner, viewer) = await SetupAsync();

        foreach (var token in new[] { owner, viewer })
        {
            var onDay = await api.GetJsonAsync("/api/v1/reguly?data=2026-01-01&prefiks=vat.", token);
            var item = onDay.EnumerateArray().Single();
            item.GetProperty("klucz").GetString().ShouldBe("vat.stawki");
            item.GetProperty("status").GetString().ShouldBe("Niezweryfikowana");
            item.GetProperty("zrodlo").GetProperty("akt").GetString()!.ShouldContain("podatku od towarów");
        }

        var history = await api.GetJsonAsync("/api/v1/reguly/vat.stawki/historia", owner);
        history.GetArrayLength().ShouldBe(1);
        var catalog = await api.GetJsonAsync("/api/v1/reguly/katalog", viewer);
        var klucze = catalog.EnumerateArray().Select(d => d.GetProperty("klucz").GetString()).ToList();
        klucze.ShouldContain("ue.panstwa_czlonkowskie");
        klucze.ShouldContain("vat.stawki");
        klucze.ShouldBeUnique();
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/reguly?data=2026-01-01", string.Empty)).ShouldBe(HttpStatusCode.Unauthorized);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/reguly?data=2026-01-01", (await api.RegisterAndLoginAsync()).AccessToken)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Walidacja_i_nieznany_klucz()
    {
        var (api, owner, _) = await SetupAsync();

        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/reguly", owner)).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Get, "/api/v1/reguly/nie.istnieje/historia", owner)).ShouldBe(HttpStatusCode.NotFound);
        var before = await api.GetJsonAsync("/api/v1/reguly?data=2019-12-31&prefiks=ue.", owner);
        before.GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Resolver_wymaga_weryfikacji_w_trybie_produkcyjnym_a_brak_wartosci_to_blad()
    {
        using var scope = factory.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IRuleSetResolver>();

        // Fabryka testowa wyłącza wymóg weryfikacji — wartość niezweryfikowana jest zwracana.
        var relaxed = await resolver.ForAsync(new DateOnly(2026, 1, 1), TestContext.Current.CancellationToken);
        relaxed.Get(RuleKeys.VatStawki).Value.ShouldContain("23");
        relaxed.Get(RuleKeys.PanstwaCzlonkowskieUe).Value.Count.ShouldBe(27);

        var before = await resolver.ForAsync(new DateOnly(2000, 1, 1), TestContext.Current.CancellationToken);
        before.Get(RuleKeys.VatStawki).Error.Code.ShouldBe("regula.brak_wartosci");
    }
}

public sealed class RulesStrictTests : IClassFixture<RulesStrictTests.StrictFactory>
{
    private readonly StrictFactory _factory;

    public RulesStrictTests(StrictFactory factory) => _factory = factory;

    public sealed class StrictFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Reguly:WymagajWeryfikacji"] = "true",
            }));
        }
    }

    [Fact]
    public async Task Niezweryfikowana_regula_jest_bledem_gdy_wymagana_weryfikacja()
    {
        using var scope = _factory.Services.CreateScope();
        var set = await scope.ServiceProvider.GetRequiredService<IRuleSetResolver>().ForAsync(new DateOnly(2026, 1, 1), TestContext.Current.CancellationToken);

        var result = set.Get(RuleKeys.VatStawki);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("regula.niezweryfikowana");
        _ = JsonDocument.Parse("{}");
    }
}
