using MojeKpir.Mcp.Abstractions;
using MojeKpir.Mcp.Catalog;

namespace MojeKpir.Mcp.Tests;

/// <summary>Pokrycie kontraktu OpenAPI: każda operacja ma narzędzie albo udokumentowane wykluczenie (nic nie „wypada” po cichu).</summary>
public sealed class CatalogTests
{
    private static readonly OpenApiSnapshot Snapshot = OpenApiSnapshot.LoadEmbedded();

    [Fact]
    public void KazdaOperacjaOpenApi_MaNarzedzieAlboWykluczenieZUzasadnieniem()
    {
        var registry = McpTestHost.Registry();
        var covered = registry.Tools.SelectMany(tool => tool.Descriptor.CoversOperations).ToHashSet(StringComparer.Ordinal);

        var uncovered = Snapshot.Operations
            .Where(operation => !covered.Contains(operation.Key) && McpExclusions.Find(operation) is null)
            .Select(operation => operation.Key);

        uncovered.ShouldBeEmpty("Nowy endpoint: dodaj narzędzie (generator pokrywa JSON automatycznie) albo wykluczenie z uzasadnieniem w McpExclusions.");
    }

    [Fact]
    public void WykluczeniaWskazujaIstniejaceOperacjeIMajaUzasadnienie()
    {
        foreach (var exclusion in McpExclusions.All)
        {
            exclusion.Reason.Length.ShouldBeGreaterThan(20);
            Snapshot.Operations.Any(exclusion.Matches).ShouldBeTrue($"Martwe wykluczenie: {exclusion.Method} {exclusion.PathPattern}");
        }
    }

    [Fact]
    public void WykluczoneOperacjeNieMajaWygenerowanegoNarzedzia()
    {
        var generated = new OpenApiToolProvider().GetTools(new McpToolBuildContext(Snapshot, new Configuration.McpOptions()))
            .SelectMany(tool => tool.Descriptor.CoversOperations).ToHashSet(StringComparer.Ordinal);

        Snapshot.Operations.Where(operation => McpExclusions.Find(operation) is not null).Select(operation => operation.Key)
            .Where(generated.Contains).ShouldBeEmpty();
    }

    [Fact]
    public void NazwyNarzedzi_SaUnikalneIPoprawne_aSchematyMajaTypObject()
    {
        var tools = McpTestHost.Registry().Tools;

        tools.Count.ShouldBeGreaterThan(80);
        tools.Select(tool => tool.Descriptor.Name).Distinct().Count().ShouldBe(tools.Count);
        foreach (var descriptor in tools.Select(tool => tool.Descriptor))
        {
            ToolNaming.IsValid(descriptor.Name).ShouldBeTrue(descriptor.Name);
            ((string?)descriptor.InputSchema["type"]).ShouldBe("object");
            descriptor.Description.Length.ShouldBeGreaterThan(10);
        }
    }

    [Fact]
    public void ZapisyIDestrukcyjne_SaOznaczone_aGetyToOdczyt()
    {
        var byName = McpTestHost.Registry().Tools.ToDictionary(tool => tool.Descriptor.Name, tool => tool.Descriptor);

        byName["get_kontrahenci"].Kind.ShouldBe(McpToolKind.Read);
        byName["post_kontrahenci"].Kind.ShouldBe(McpToolKind.Write);
        byName["post_kontrahenci_by_id_archiwizuj"].Kind.ShouldBe(McpToolKind.Destructive);
        byName["delete_role_by_id"].Kind.ShouldBe(McpToolKind.Destructive);
        byName["post_audyt_weryfikacja"].Kind.ShouldBe(McpToolKind.Read);
        byName["post_firma_stan_poczatkowy_zatwierdz"].Kind.ShouldBe(McpToolKind.Destructive);
        byName.Values.Where(descriptor => descriptor.Kind == McpToolKind.Destructive)
            .ShouldAllBe(descriptor => ((RequiredJson(descriptor)).Contains("confirm")));
        byName.Values.Where(descriptor => descriptor.Name.StartsWith("get_", StringComparison.Ordinal))
            .ShouldAllBe(descriptor => descriptor.Kind == McpToolKind.Read);
    }

    [Fact]
    public void ArgumentyZarezerwowane_NieKolidujaZParametramiAPI()
    {
        var reserved = new[] { "body", "confirm", "idempotencyKey" };

        Snapshot.Operations.SelectMany(operation => operation.Parameters)
            .Where(parameter => parameter.In != "header" && reserved.Contains(parameter.Name))
            .ShouldBeEmpty();
    }

    [Fact]
    public void NazwyGenerowane_SaCzytelne()
    {
        var names = McpTestHost.Registry().Tools.Select(tool => tool.Descriptor.Name).ToHashSet();

        names.ShouldContain("get_kontrahenci_by_id");
        names.ShouldContain("delete_kontrahenci_by_id_rachunki_by_rachunek_id");
        names.ShouldContain("describe_app");
        names.ShouldContain("list_actions");
        names.ShouldContain("list_custom_field_definitions");
        names.ShouldContain("attachment_upload");
        names.ShouldContain("attachment_download");
        names.ShouldContain("get_agent_guide");
        names.ShouldNotContain("post_klucze_api");
        names.ShouldNotContain("post_auth_login");
    }

    private static string RequiredJson(McpToolDescriptor descriptor) => descriptor.InputSchema["required"]!.ToJsonString();
}
