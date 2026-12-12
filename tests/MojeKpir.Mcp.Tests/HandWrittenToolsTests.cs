using System.Text;
using System.Text.Json.Nodes;
using MojeKpir.Mcp.Api;
using MojeKpir.Mcp.Configuration;

namespace MojeKpir.Mcp.Tests;

public sealed class HandWrittenToolsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("mcp-upload-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task DescribeApp_ZbieraKontekstUprawnieniaINawigacje_IPodajeTrybZapisu()
    {
        var api = new FakeApi(call => FakeApi.Json(200, $$"""{"path":"{{call.Path}}"}"""));
        var invoker = McpTestHost.Invoker(api, new McpOptions());

        var result = await McpTestHost.CallAsync(invoker, "describe_app");

        result.IsError.ShouldBeFalse();
        api.Calls.Select(call => call.Path).ShouldBe(["/me/kontekst", "/me/uprawnienia", "/me/nawigacja"]);
        result.Text.ShouldContain("\"allowWrite\":false");
    }

    [Fact]
    public async Task ListActions_ZnanyZasobZIdentyfikatorem_ZwracaAkcjeRekordu()
    {
        var api = new FakeApi(call => call.Path == "/akcje/katalog"
            ? FakeApi.Json(200, """[{"kod":"edytuj"}]""")
            : FakeApi.Json(200, """{"id":"x","_actions":[{"code":"archiwizuj","enabled":false,"reason":"Brak uprawnienia."}]}"""));
        var invoker = McpTestHost.Invoker(api, new McpOptions());
        var id = Guid.CreateVersion7();

        var result = await McpTestHost.CallAsync(invoker, "list_actions", $$"""{"resource":"kontrahent","resourceId":"{{id}}"}""");

        result.Text.ShouldContain("akcjeRekordu");
        result.Text.ShouldContain("Brak uprawnienia.");
        api.Calls[0].Query!["typZasobu"].ShouldBe("kontrahent");
        api.Calls[1].Path.ShouldBe($"/kontrahenci/{id:D}");
        (await McpTestHost.CallAsync(invoker, "list_actions", $$"""{"resource":"nieznany","resourceId":"{{id}}"}""")).IsError.ShouldBeTrue();
    }

    [Fact]
    public async Task ListCustomFieldDefinitions_ZwracaDefinicjeITypy()
    {
        var api = new FakeApi(call => FakeApi.Json(200, call.Path.EndsWith("typy", StringComparison.Ordinal) ? """["tekst","liczba"]""" : """[{"klucz":"branza"}]"""));
        var invoker = McpTestHost.Invoker(api, new McpOptions());

        var result = await McpTestHost.CallAsync(invoker, "list_custom_field_definitions", """{"typEncji":"kontrahent"}""");

        result.Text.ShouldContain("branza");
        result.Text.ShouldContain("liczba");
        api.Calls[0].Query!["typEncji"].ShouldBe("kontrahent");
    }

    [Fact]
    public async Task Przewodnik_ZwracaSpisISekcje_BezWolaniaAPI()
    {
        var api = new FakeApi();
        var invoker = McpTestHost.Invoker(api, new McpOptions());

        var toc = await McpTestHost.CallAsync(invoker, "get_agent_guide");
        var missing = await McpTestHost.CallAsync(invoker, "get_agent_guide", """{"section":"zzz-brak-takiej"}""");

        toc.Text.ShouldContain("Sekcje przewodnika");
        toc.Text.ShouldNotStartWith("<untrusted-data");
        missing.IsError.ShouldBeTrue();
        api.Calls.ShouldBeEmpty();
    }

    [Fact]
    public async Task Upload_Base64_PrzesylaPlikZPolamiWlascicielaPrzedPlikiem()
    {
        var api = new FakeApi();
        var invoker = McpTestHost.Invoker(api, new McpOptions { AllowWrite = true });
        var owner = Guid.CreateVersion7();
        var content = Convert.ToBase64String(Encoding.UTF8.GetBytes("%PDF-1.4 test"));

        var result = await McpTestHost.CallAsync(invoker, "attachment_upload", $$"""{"wlascicielTyp":"kontrahent","wlascicielId":"{{owner}}","fileName":"a.pdf","contentBase64":"{{content}}"}""");

        result.IsError.ShouldBeFalse();
        var upload = api.Uploads.ShouldHaveSingleItem();
        upload.Path.ShouldBe("/zalaczniki");
        upload.Fields["wlascicielTyp"].ShouldBe("kontrahent");
        Encoding.UTF8.GetString(upload.Content).ShouldBe("%PDF-1.4 test");
    }

    [Fact]
    public async Task Upload_NowaWersja_IdzieNaSciezkeWersji()
    {
        var api = new FakeApi();
        var invoker = McpTestHost.Invoker(api, new McpOptions { AllowWrite = true });
        var id = Guid.CreateVersion7();

        await McpTestHost.CallAsync(invoker, "attachment_upload", $$"""{"attachmentId":"{{id}}","fileName":"b.txt","contentBase64":"{{Convert.ToBase64String("x"u8)}}"}""");

        api.Uploads.ShouldHaveSingleItem().Path.ShouldBe($"/zalaczniki/{id:D}/wersje");
    }

    [Fact]
    public async Task Upload_PowyzejLimitu_JestOdrzucony()
    {
        var api = new FakeApi();
        var invoker = McpTestHost.Invoker(api, new McpOptions { AllowWrite = true, MaxUploadBytes = 10 });
        var big = Convert.ToBase64String(new byte[100]);

        var result = await McpTestHost.CallAsync(invoker, "attachment_upload", $$"""{"attachmentId":"{{Guid.CreateVersion7()}}","fileName":"b.bin","contentBase64":"{{big}}"}""");

        result.IsError.ShouldBeTrue();
        result.Text.ShouldContain("limit");
        api.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task Upload_ZeSciezki_TylkoZDozwolonychKatalogow_BezUcieczkiDowiazaniem()
    {
        var allowed = Path.Combine(_root, "ok");
        Directory.CreateDirectory(allowed);
        await File.WriteAllTextAsync(Path.Combine(allowed, "f.txt"), "tresc", TestContext.Current.CancellationToken);
        var outside = Path.Combine(_root, "poza.txt");
        await File.WriteAllTextAsync(outside, "sekret", TestContext.Current.CancellationToken);
        File.CreateSymbolicLink(Path.Combine(allowed, "link.txt"), outside);
        var api = new FakeApi();
        var invoker = McpTestHost.Invoker(api, new McpOptions { AllowWrite = true, UploadRoots = [allowed] });
        var id = Guid.CreateVersion7();

        string Args(string path) => $$"""{"attachmentId":"{{id}}","fileName":"f.txt","path":{{JsonValue.Create(path)!.ToJsonString()}}}""";

        (await McpTestHost.CallAsync(invoker, "attachment_upload", Args(Path.Combine(allowed, "f.txt")))).IsError.ShouldBeFalse();
        (await McpTestHost.CallAsync(invoker, "attachment_upload", Args(outside))).IsError.ShouldBeTrue();
        (await McpTestHost.CallAsync(invoker, "attachment_upload", Args(Path.Combine(allowed, "..", "poza.txt")))).IsError.ShouldBeTrue();
        (await McpTestHost.CallAsync(invoker, "attachment_upload", Args(Path.Combine(allowed, "link.txt")))).IsError.ShouldBeTrue();
        api.Uploads.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Upload_ZeSciezki_DomyslnieWylaczony()
    {
        var invoker = McpTestHost.Invoker(new FakeApi(), new McpOptions { AllowWrite = true });

        var result = await McpTestHost.CallAsync(invoker, "attachment_upload", $$"""{"attachmentId":"{{Guid.CreateVersion7()}}","fileName":"f","path":"/etc/passwd"}""");

        result.IsError.ShouldBeTrue();
    }

    [Fact]
    public async Task Download_MalyPlik_ZwracaBase64_DuzyTylkoMetadane()
    {
        var id = Guid.CreateVersion7();
        var small = new FakeApi(_ => new ApiResponse(200, "text/plain", "abc"u8.ToArray()));
        var big = new FakeApi(_ => new ApiResponse(200, "application/pdf", new byte[5000]));

        var ok = await McpTestHost.CallAsync(McpTestHost.Invoker(small, new McpOptions()), "attachment_download", $$"""{"id":"{{id}}"}""");
        var tooBig = await McpTestHost.CallAsync(McpTestHost.Invoker(big, new McpOptions { MaxDownloadBytes = 100 }), "attachment_download", $$"""{"id":"{{id}}","wersja":2}""");

        ok.Text.ShouldContain(Convert.ToBase64String("abc"u8));
        tooBig.Text.ShouldNotContain("contentBase64");
        tooBig.Text.ShouldContain("przekracza limit");
        big.Calls[0].Query!["wersja"].ShouldBe("2");
    }
}
