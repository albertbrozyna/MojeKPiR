using MojeKpir.Testing;

namespace MojeKpir.Plugins.Tests;

/// <summary>Przygotowuje tymczasowy katalog <c>plugins/</c> z kopią pluginu Hello i uruchamia API z konfiguracją przez zmienne środowiskowe.</summary>
internal sealed class PluginTestHost : IDisposable
{
    private static readonly string[] Keys =
        ["Plugins__Directory", "Plugins__Allowed__0", "Plugins__FailFast"];

    public PluginTestHost()
    {
        Root = Path.Combine(Path.GetTempPath(), "mojekpir-plugins-" + Guid.CreateVersion7().ToString("N"));
        PluginDirectory = Path.Combine(Root, "hello");
        CopyDirectory(Path.Combine(AppContext.BaseDirectory, "plugin-src", "hello"), PluginDirectory);
    }

    public string Root { get; }

    public string PluginDirectory { get; }

    public string DllPath => Path.Combine(PluginDirectory, "MojeKpir.Plugin.Hello.dll");

    public string ManifestPath => Path.Combine(PluginDirectory, "plugin.json");

    public string ReadManifest() => File.ReadAllText(ManifestPath);

    public void WriteManifest(string json) => File.WriteAllText(ManifestPath, json);

    public static string Sha256Of(string path) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)));

    /// <summary>Ustawia konfigurację pluginów (środowisko procesu) i tworzy hosta.</summary>
    public async Task<ApiFactory> StartAsync(string? allowed = "mojekpir.hello", bool failFast = false)
    {
        Environment.SetEnvironmentVariable("Plugins__Directory", Root);
        Environment.SetEnvironmentVariable("Plugins__Allowed__0", allowed);
        Environment.SetEnvironmentVariable("Plugins__FailFast", failFast ? "true" : null);
        var factory = new ApiFactory();
        await factory.InitializeAsync();
        return factory;
    }

    public void Dispose()
    {
        foreach (var key in Keys)
        {
            Environment.SetEnvironmentVariable(key, null);
        }

        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (IOException)
        {
            // Załadowane DLL może być zablokowane do końca procesu (kontekst nie jest kolekcjonowalny) — katalog tymczasowy.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }
}
