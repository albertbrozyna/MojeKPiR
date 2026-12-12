using System.Text.Json.Nodes;
using MojeKpir.Mcp.Configuration;

namespace MojeKpir.Mcp.Tests;

/// <summary>Etap 14a: przegląd serwera MCP — ucieczka przez dowiązanie katalogu i niepoprawne typy argumentów.</summary>
public sealed class HardeningTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "mcp-hardening-" + Guid.CreateVersion7().ToString("N"));

    public HardeningTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Dowiazanie_katalogu_wewnatrz_korzenia_nie_pozwala_wyjsc_poza_korzen()
    {
        var allowed = Directory.CreateDirectory(Path.Combine(_root, "dozwolone")).FullName;
        var secret = Directory.CreateDirectory(Path.Combine(_root, "sekret")).FullName;
        await File.WriteAllTextAsync(Path.Combine(secret, "haslo.txt"), "tajne", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(allowed, "ok.txt"), "ok", TestContext.Current.CancellationToken);
        Directory.CreateSymbolicLink(Path.Combine(allowed, "link"), secret);
        var rootLink = Path.Combine(_root, "korzen-link");
        Directory.CreateSymbolicLink(rootLink, allowed);
        var api = new FakeApi();
        var invoker = McpTestHost.Invoker(api, new McpOptions { AllowWrite = true, UploadRoots = [allowed, rootLink] });
        var id = Guid.CreateVersion7();

        async Task<bool> IsError(string path) => (await McpTestHost.CallAsync(
            invoker, "attachment_upload", $$"""{"attachmentId":"{{id}}","fileName":"f.txt","path":{{JsonValue.Create(path)!.ToJsonString()}}}""")).IsError;

        (await IsError(Path.Combine(allowed, "link", "haslo.txt"))).ShouldBeTrue();
        (await IsError(Path.Combine(allowed, "link", "..", "sekret", "haslo.txt"))).ShouldBeTrue();
        (await IsError(Path.Combine(allowed, "ok.txt"))).ShouldBeFalse();
        (await IsError(Path.Combine(rootLink, "ok.txt"))).ShouldBeFalse();
        api.Uploads.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("""{"id":123}""")]
    [InlineData("""{"id":"0197a7e0-0000-7000-8000-000000000001","wersja":"abc"}""")]
    [InlineData("""{"id":"0197a7e0-0000-7000-8000-000000000001","wersja":{"x":1}}""")]
    [InlineData("""{"id":["a"]}""")]
    public async Task Niepoprawne_typy_argumentow_daja_blad_narzedzia_a_nie_wyjatek(string arguments)
    {
        var invoker = McpTestHost.Invoker(new FakeApi(), new McpOptions());

        var result = await McpTestHost.CallAsync(invoker, "attachment_download", arguments);

        result.IsError.ShouldBeTrue();
    }
}
