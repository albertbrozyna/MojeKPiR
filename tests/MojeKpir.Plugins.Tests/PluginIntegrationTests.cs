using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Api.Tenancy;
using MojeKpir.Application.Plugins;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Testing;

namespace MojeKpir.Plugins.Tests;

/// <summary>
/// Plugin jako osobne DLL w katalogu <c>plugins/</c> (ADR-045): ładowanie, allow-lista, suma SHA-256, authz i behaviory.
/// Testy w jednej klasie biegną sekwencyjnie (zmienne środowiskowe są globalne dla procesu).
/// </summary>
public sealed class PluginIntegrationTests
{
    private const string Get = "/api/v1/hello/powitanie?imie=Ala";
    private const string Put = "/api/v1/hello/powitanie";

    private static string WithSha(string manifest, string sha) =>
        manifest.Replace("\"version\": \"1.0.0\",", $"\"version\": \"1.0.0\",\n  \"sha256\": \"{sha}\",", StringComparison.Ordinal);

    private static IEnumerable<RouteEndpoint> HelloEndpoints(ApiFactory factory) =>
        factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.Contains("/hello/", StringComparison.Ordinal) == true);

    [Fact]
    public async Task Dozwolony_plugin_z_poprawna_suma_dziala_i_podlega_authz()
    {
        using var host = new PluginTestHost();
        host.WriteManifest(WithSha(host.ReadManifest(), PluginTestHost.Sha256Of(host.DllPath)));
        await using var factory = await host.StartAsync();
        var api = new AuthApi(factory);

        factory.Services.GetRequiredService<PluginRegistry>().Reports.ShouldHaveSingleItem().Loaded.ShouldBeTrue();
        var catalog = factory.Services.GetRequiredService<PermissionCatalog>();
        catalog.Contains("hello.odczyt").ShouldBeTrue();
        catalog.ModulOf("hello.edytuj").ShouldBe("Hello");

        // 401: brak tokena.
        using var anonymous = await factory.CreateClient().GetAsync(new Uri(Get, UriKind.Relative), TestContext.Current.CancellationToken);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var owner = await api.RegisterAndLoginAsync();
        var (tenantId, ownerToken) = await api.CreateFirmAsync(owner.AccessToken);

        // 200: właściciel i widz (hello.odczyt) — uprawnienia pluginu są w szablonach ról.
        var viewer = await api.AddMemberAsync(factory, ownerToken, tenantId, "Viewer");
        (await api.GetJsonAsync(Get, ownerToken)).GetProperty("tekst").GetString().ShouldBe("Witaj, Ala!");
        (await api.StatusOfAsync(HttpMethod.Get, Get, viewer.AccessToken)).ShouldBe(HttpStatusCode.OK);

        // 403: zła rola (widz nie ma hello.edytuj), członek bez uprawnień nie ma nawet odczytu.
        (await api.StatusOfAsync(HttpMethod.Put, Put, viewer.AccessToken, new { tekst = "x" })).ShouldBe(HttpStatusCode.Forbidden);
        var none = await api.AddMemberWithoutPermissionsAsync(factory, ownerToken, tenantId);
        (await api.StatusOfAsync(HttpMethod.Get, Get, none.AccessToken)).ShouldBe(HttpStatusCode.Forbidden);

        // Walidacja (FluentValidation z pipeline'u rdzenia) i happy path komendy.
        (await api.StatusOfAsync(HttpMethod.Put, Put, ownerToken, new { tekst = "" })).ShouldBe(HttpStatusCode.BadRequest);
        (await api.StatusOfAsync(HttpMethod.Put, Put, ownerToken, new { tekst = "Cześć" })).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Plugin_dostarcza_wlasny_katalog_tlumaczen_ladowany_do_katalogu_rdzenia()
    {
        using var host = new PluginTestHost();
        await using var factory = await host.StartAsync();
        var api = new AuthApi(factory);

        // Katalog frontendu zawiera klucze pluginu obok kluczy rdzenia (skan zasobów i18n.* assembly pluginu).
        var en = await api.GetJsonAnonymousAsync("/api/v1/tlumaczenia/en");
        en.GetProperty("komunikaty").GetProperty("hello.powitanie").GetString().ShouldBe("Hello, {imie}!");
        en.GetProperty("komunikaty").GetProperty("auth.unauthenticated").GetString().ShouldNotBeNullOrEmpty();
        var pl = await api.GetJsonAnonymousAsync("/api/v1/tlumaczenia/pl");
        pl.GetProperty("komunikaty").GetProperty("hello.powitanie").GetString().ShouldBe("Witaj, {imie}!");

        // Tekst z handlera pluginu idzie przez ITranslator w języku żądania.
        var owner = await api.RegisterAndLoginAsync();
        var (_, token) = await api.CreateFirmAsync(owner.AccessToken);
        (await api.GetJsonAsync(Get, token)).GetProperty("tekst").GetString().ShouldBe("Witaj, Ala!");
        api.Client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en");
        (await api.GetJsonAsync(Get, token)).GetProperty("tekst").GetString().ShouldBe("Hello, Ala!");
    }

    [Fact]
    public async Task Endpointy_pluginu_maja_uprawnienie_zgodnie_z_manifestem_bezpieczenstwa_rdzenia()
    {
        using var host = new PluginTestHost();
        await using var factory = await host.StartAsync();

        var endpoints = HelloEndpoints(factory).ToList();
        endpoints.Count.ShouldBe(2);
        EndpointManifest.Violations(endpoints).ShouldBeEmpty();
    }

    [Fact]
    public void Endpoint_pluginu_bez_RequirePermission_lamie_regule_manifestu()
    {
        var builder = new RouteEndpointBuilder(_ => Task.CompletedTask, Microsoft.AspNetCore.Routing.Patterns.RoutePatternFactory.Parse("api/v1/zly/endpoint"), 0);
        builder.Metadata.Add(new AuthorizeAttribute()); // sam RequireAuthorization nie wystarcza — brak RequirePermission

        EndpointManifest.Violations([(RouteEndpoint)builder.Build()]).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Plugin_poza_lista_Allowed_nie_jest_ladowany()
    {
        using var host = new PluginTestHost();
        await using var factory = await host.StartAsync(allowed: "inny.plugin");

        var report = factory.Services.GetRequiredService<PluginRegistry>().Reports.ShouldHaveSingleItem();
        report.Loaded.ShouldBeFalse();
        report.Rejection!.ShouldContain("Plugins:Allowed");
        HelloEndpoints(factory).ShouldBeEmpty();
        factory.Services.GetRequiredService<PermissionCatalog>().Contains("hello.odczyt").ShouldBeFalse();
    }

    [Fact]
    public async Task Plugin_z_podmieniona_biblioteka_jest_odrzucany_przez_SHA256()
    {
        using var host = new PluginTestHost();
        host.WriteManifest(WithSha(host.ReadManifest(), PluginTestHost.Sha256Of(host.DllPath)));
        await File.AppendAllTextAsync(host.DllPath, "tampered", TestContext.Current.CancellationToken);
        await using var factory = await host.StartAsync();

        var report = factory.Services.GetRequiredService<PluginRegistry>().Reports.ShouldHaveSingleItem();
        report.Loaded.ShouldBeFalse();
        report.Rejection!.ShouldContain("SHA-256");
        HelloEndpoints(factory).ShouldBeEmpty();
    }

    [Fact]
    public async Task Plugin_z_sha256_jest_ladowany_ze_zweryfikowanych_bajtow_a_nie_ponownie_z_dysku()
    {
        // Zamknięcie okna TOCTOU: między sprawdzeniem sumy a załadowaniem plik na dysku mógłby zostać podmieniony.
        using var host = new PluginTestHost();
        host.WriteManifest(WithSha(host.ReadManifest(), PluginTestHost.Sha256Of(host.DllPath)));
        await using var factory = await host.StartAsync();

        var report = factory.Services.GetRequiredService<PluginRegistry>().Reports.ShouldHaveSingleItem();
        report.Loaded.ShouldBeTrue(report.Rejection);
        report.Assembly!.Location.ShouldBeEmpty();
    }

    [Fact]
    public async Task Niezgodna_wersja_kontraktu_lub_uprawnienia_spoza_manifestu_powoduja_odrzucenie_bez_zatrzymania_hosta()
    {
        using var host = new PluginTestHost();
        host.WriteManifest(host.ReadManifest().Replace("\"min\": \"1.0\"", "\"min\": \"2.0\"", StringComparison.Ordinal));
        await using (var factory = await host.StartAsync())
        {
            factory.Services.GetRequiredService<PluginRegistry>().Reports.ShouldHaveSingleItem().Rejection!.ShouldContain("kontraktu");
        }

        host.WriteManifest(host.ReadManifest().Replace("\"min\": \"2.0\"", "\"min\": \"1.0\"", StringComparison.Ordinal)
            .Replace(", \"hello.edytuj\"", string.Empty, StringComparison.Ordinal));
        await using var second = await host.StartAsync();
        second.Services.GetRequiredService<PluginRegistry>().Reports.ShouldHaveSingleItem().Rejection!.ShouldContain("niezadeklarowane");
    }

    [Fact]
    public async Task FailFast_zamienia_odrzucenie_pluginu_w_wyjatek_startu()
    {
        using var host = new PluginTestHost();
        host.WriteManifest("{ to nie jest json");

        await Should.ThrowAsync<Exception>(async () =>
        {
            await using var factory = await host.StartAsync(failFast: true);
            _ = factory.Services;
        });
    }

    [Fact]
    public void Manifest_parsuje_sie_i_waliduje()
    {
        var (manifest, error) = MojeKpir.Extensions.Plugins.PluginManifest.TryParse(
            JsonSerializer.Serialize(new { id = "A B", name = "n", version = "1.0", contractVersion = new { min = "1.0" }, entryAssembly = "x.dll" }));
        manifest.ShouldNotBeNull();
        error.ShouldNotBeNull();
    }
}

/// <summary>Ta sama reguła co manifest bezpieczeństwa rdzenia (Security.Tests): chroniony endpoint API musi mieć <c>RequirePermission</c>.</summary>
internal static class EndpointManifest
{
    public static IEnumerable<string> Violations(IEnumerable<RouteEndpoint> endpoints) =>
        endpoints
            .Where(e => e.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .Where(e => e.Metadata.GetMetadata<RequirePermissionMetadata>() is null)
            .Select(e => e.RoutePattern.RawText ?? "?");
}
