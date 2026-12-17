namespace MojeKpir.Extensions;

/// <summary>
/// Wersja kontraktu rozszerzeń. Zmiana MAJOR = zmiana łamiąca (pluginy muszą być przebudowane),
/// MINOR = zmiana wstecznie zgodna (nowe punkty rozszerzeń). Egzekwowane przez <c>PluginLoader</c> (ADR-045).
/// Historia: 1.0 — <c>IModule</c>, manifest (ADR-045); 1.1 — ekrany dodatków <c>IAddonScreenProvider</c> i magazyn <c>IAddonDataStore</c> (ADR-069).
/// </summary>
public static class ExtensionContract
{
    public static readonly Version Version = new(1, 1);

    /// <summary>Nazwa pliku manifestu w katalogu pluginu.</summary>
    public const string ManifestFileName = "plugin.json";
}
