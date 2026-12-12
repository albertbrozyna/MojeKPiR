using System.Xml.Linq;

namespace MojeKpir.Architecture.Tests;

/// <summary>
/// Porównuje <c>ProjectReference</c>/<c>PackageReference</c> z plików <c>.csproj</c> z dozwoloną macierzą.
/// Łapie referencje, których NetArchTest nie widzi, gdy żaden typ z nich jeszcze nie korzysta.
/// </summary>
public sealed class ProjectReferenceTests
{
    /// <summary><c>null</c> = dowolne pakiety (podlegają ADR-006); pusty zbiór = żadnych pakietów poza analizatorami.</summary>
    private static readonly Dictionary<string, (string[] Projects, string[]? Packages)> AllowedReferences = new(StringComparer.Ordinal)
    {
        ["MojeKpir.Domain"] = ([], []),
        // Kontrakt rozszerzeń (ADR-045): zero zależności od rdzenia, tylko abstrakcje Microsoft.Extensions.
        ["MojeKpir.Extensions.Abstractions"] = (
            [],
            [
                "Microsoft.Extensions.DependencyInjection.Abstractions",
                "Microsoft.Extensions.Configuration.Abstractions",
            ]),
        ["MojeKpir.Application"] = (
            ["MojeKpir.Domain", "MojeKpir.Extensions.Abstractions"],
            [
                "Microsoft.Extensions.DependencyInjection.Abstractions",
                "Microsoft.Extensions.Logging.Abstractions",
                "Microsoft.Extensions.Options",
                "Microsoft.Extensions.Options.ConfigurationExtensions",
                "Microsoft.Extensions.Configuration.Abstractions",
                "Microsoft.Extensions.Caching.Hybrid",
                "FluentValidation",
                "Riok.Mapperly",
                "Scrutor",
            ]),
        // Moduł agenta AI (ADR-058): osobny assembly (System.Text.Json), zależny tylko od Application/Domain.
        ["MojeKpir.Agent"] = (["MojeKpir.Application", "MojeKpir.Domain"], null),
        ["MojeKpir.Infrastructure"] = (["MojeKpir.Application", "MojeKpir.Domain"], null),
        // Api hostuje agenta AI (ADR-058): współdzielony katalog narzędzi MCP; kierunek odwrotny (Mcp → rdzeń) pozostaje zabroniony.
        ["MojeKpir.Api"] = (["MojeKpir.Application", "MojeKpir.Infrastructure", "MojeKpir.Agent", "MojeKpir.Mcp"], null),
        // Serwer MCP (ADR-052): rozmawia z aplikacją wyłącznie przez publiczne REST API — zero referencji do rdzenia.
        ["MojeKpir.Mcp"] = ([], null),
        ["MojeKpir.Mcp.Server"] = (["MojeKpir.Mcp"], null),
    };

    public static TheoryData<string> SourceProjects => [.. AllowedReferences.Keys];

    [Fact]
    public void KazdyProjektSrc_MaWpisWMacierzy()
    {
        var projects = Directory.EnumerateFiles(Path.Combine(RepositoryRoot.Path, "src"), "*.csproj", SearchOption.AllDirectories)
            .Select(Path.GetFileNameWithoutExtension);

        projects.Where(name => !AllowedReferences.ContainsKey(name!)).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(SourceProjects))]
    public void Projekt_MaTylkoDozwoloneReferencjeProjektow(string project)
    {
        var references = Load(project)
            .Descendants("ProjectReference")
            .Select(element => Path.GetFileNameWithoutExtension(((string?)element.Attribute("Include") ?? string.Empty).Replace('\\', '/')));

        references.Where(reference => !AllowedReferences[project].Projects.Contains(reference)).ShouldBeEmpty();
    }

    [Theory]
    [MemberData(nameof(SourceProjects))]
    public void Projekt_MaTylkoDozwolonePakiety(string project)
    {
        var allowed = AllowedReferences[project].Packages;
        if (allowed is null)
        {
            return;
        }

        var packages = Load(project)
            .Descendants("PackageReference")
            .Select(element => (string?)element.Attribute("Include") ?? (string?)element.Attribute("Update") ?? string.Empty);

        packages.Where(package => !allowed.Contains(package)).ShouldBeEmpty();
    }

    private static XDocument Load(string project) =>
        XDocument.Load(Path.Combine(RepositoryRoot.Path, "src", project, project + ".csproj"));
}
