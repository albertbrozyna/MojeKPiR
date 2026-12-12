using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Testing;

namespace MojeKpir.Architecture.Tests.Extensibility;

/// <summary>
/// Dowód rozszerzalności (SPEC §9.9): moduł w osobnym assembly, włączony wyłącznie przez konfigurację
/// (<c>Modules:ExtraAssemblies</c> + <c>Modules:Enabled</c>), bez edycji żadnego pliku w <c>src/</c>.
///
/// Zmienne środowiskowe ustawiane są przed zbudowaniem hosta, bo <c>ModuleCatalog.Create</c> czyta konfigurację
/// synchronicznie w Program.cs, zanim WebApplicationFactory zdąży nadpisać ją przez ConfigureAppConfiguration
/// (ten kanał działa dopiero po Build() — działa dla DbContext/Quartz, nie dla wyboru assembly modułów).
/// Ta klasa jest jedynym testem w projekcie korzystającym z ApiFactory, więc proces nie jest współdzielony z innymi.
/// </summary>
public sealed class ExtensibilityTests
{
    [Fact]
    public async Task Sample_endpoint_responds_and_pipeline_validation_and_actions_work()
    {
        Environment.SetEnvironmentVariable("Modules__ExtraAssemblies__0", "MojeKpir.Extensibility.SampleModule");
        Environment.SetEnvironmentVariable("Modules__Enabled__0", "Sample");
        try
        {
            await using var factory = new ApiFactory();
            await factory.InitializeAsync();
            using var client = factory.CreateClient();

            using var ok = await client.GetAsync(new Uri("/api/v1/sample/ping?text=hej", UriKind.Relative), TestContext.Current.CancellationToken);
            ok.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await ok.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);
            body.GetProperty("data").GetProperty("text").GetString().ShouldBe("hej");
            body.GetProperty("_actions").EnumerateArray().Select(a => a.GetProperty("id").GetString()).ShouldContain("sample.echo");

            var catalog = factory.Services.GetRequiredService<MojeKpir.Application.Tenancy.Permissions.PermissionCatalog>();
            catalog.Contains("probka.odczyt").ShouldBeTrue();
            catalog.ModulOf("probka.edytuj").ShouldBe("Sample");
            var templates = factory.Services.GetRequiredService<IEnumerable<MojeKpir.Application.Tenancy.Permissions.IRoleTemplate>>().ToDictionary(t => t.Kod);
            templates["Owner"].Select(catalog).ShouldContain("probka.usun");
            templates["Accountant"].Select(catalog).ShouldNotContain("probka.usun");
            templates["Viewer"].Select(catalog).ShouldContain("probka.odczyt");

            using var bad = await client.GetAsync(new Uri("/api/v1/sample/ping?text=", UriKind.Relative), TestContext.Current.CancellationToken);
            bad.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }
        finally
        {
            Environment.SetEnvironmentVariable("Modules__ExtraAssemblies__0", null);
            Environment.SetEnvironmentVariable("Modules__Enabled__0", null);
        }
    }

    [Fact]
    public async Task Sample_module_adds_a_report_visible_in_catalog_and_executable_without_src_changes()
    {
        Environment.SetEnvironmentVariable("Modules__ExtraAssemblies__0", "MojeKpir.Extensibility.SampleModule");
        Environment.SetEnvironmentVariable("Modules__Enabled__0", "Sample");
        try
        {
            await using var factory = new ApiFactory();
            await factory.InitializeAsync();
            using var scope = factory.Services.CreateScope();
            var catalog = scope.ServiceProvider.GetRequiredService<MojeKpir.Application.Raporty.ReportCatalog>();
            var report = catalog.Find("testowy.raport");
            report.ShouldNotBeNull();
            catalog.Find("kontrahenci.lista").ShouldNotBeNull();

            var values = MojeKpir.Application.Raporty.ReportParameterBinder.Bind(report.Parameters, new Dictionary<string, string?> { ["ile"] = "3" });
            values.IsSuccess.ShouldBeTrue();
            var result = await report.ExecuteAsync(values.Value, new MojeKpir.Application.Raporty.ReportRunContext(100, _ => true), TestContext.Current.CancellationToken);
            result.Value.Rows.Count.ShouldBe(3);
            MojeKpir.Application.Raporty.ReportParameterBinder.Bind(report.Parameters, new Dictionary<string, string?> { ["ile"] = "99" }).IsFailure.ShouldBeTrue();
        }
        finally
        {
            Environment.SetEnvironmentVariable("Modules__ExtraAssemblies__0", null);
            Environment.SetEnvironmentVariable("Modules__Enabled__0", null);
        }
    }

    [Fact]
    public void No_file_in_src_mentions_the_sample_module()
    {
        var srcDir = Path.Combine(RepositoryRoot.Path, "src");
        var offending = Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => File.ReadAllText(f).Contains("Sample", StringComparison.Ordinal))
            .ToList();

        offending.ShouldBeEmpty();
    }
}
