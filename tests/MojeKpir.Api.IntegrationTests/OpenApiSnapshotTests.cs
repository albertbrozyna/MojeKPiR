namespace MojeKpir.Api.IntegrationTests;

/// <summary>Snapshot kontraktu API: zmiana API wymaga zaktualizowania docs/api/openapi-v1.json (UPDATE_SNAPSHOTS=1).</summary>
public sealed class OpenApiSnapshotTests(OpenApiTests.DevelopmentApiFactory factory) : IClassFixture<OpenApiTests.DevelopmentApiFactory>
{
    [Fact]
    public async Task OpenApi_odpowiadaSnapshotowi()
    {
        using var client = factory.CreateClient();
        var actual = (await client.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative), TestContext.Current.CancellationToken))
            .ReplaceLineEndings("\n").TrimEnd() + "\n";

        var path = Path.Combine(FindRoot(), "docs", "api", "openapi-v1.json");
        if (Environment.GetEnvironmentVariable("UPDATE_SNAPSHOTS") == "1" || !File.Exists(path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllTextAsync(path, actual, TestContext.Current.CancellationToken);
        }

        var expected = (await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken)).ReplaceLineEndings("\n");
        actual.ShouldBe(expected, "Kontrakt API się zmienił — zaktualizuj docs/api/openapi-v1.json (UPDATE_SNAPSHOTS=1).");
    }

    private static string FindRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MojeKpir.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Nie znaleziono katalogu głównego repozytorium.");
    }
}
