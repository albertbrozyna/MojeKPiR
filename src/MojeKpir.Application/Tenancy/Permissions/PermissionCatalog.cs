using System.Text.RegularExpressions;

namespace MojeKpir.Application.Tenancy.Permissions;

[Flags]
public enum PermissionTags
{
    None = 0,

    /// <summary>Nie trafia do roli Accountant (administracja firmy).</summary>
    TylkoWlasciciel = 1,

    /// <summary>Trafia do roli Auditor obok uprawnień odczytu.</summary>
    DlaAudytora = 2,
}

/// <summary>Uprawnienie = zasób + akcja (<c>{zasob}.{akcja}</c>); konwencja nazw w ADR-016.</summary>
public sealed record PermissionDefinition(string Zasob, string Akcja, string Opis, PermissionTags Tags = PermissionTags.None)
{
    public const string ReadAction = "odczyt";

    public string Kod => $"{Zasob}.{Akcja}";

    public bool IsRead => Akcja == ReadAction;
}

/// <summary>Moduł deklaruje swoje uprawnienia; <see cref="Modul"/> jest właścicielem zasobów.</summary>
public interface IPermissionProvider
{
    string Modul { get; }

    IEnumerable<PermissionDefinition> Permissions { get; }
}

/// <summary>Katalog budowany przy starcie z providerów modułów; konflikt lub zły format kodu to błąd startu.</summary>
public sealed partial class PermissionCatalog
{
    private readonly Dictionary<string, (PermissionDefinition Definition, string Modul)> _byCode;

    public PermissionCatalog(IEnumerable<IPermissionProvider> providers)
    {
        ArgumentNullException.ThrowIfNull(providers);
        _byCode = new Dictionary<string, (PermissionDefinition, string)>(StringComparer.Ordinal);
        var resourceOwners = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var provider in providers)
        {
            foreach (var definition in provider.Permissions)
            {
                if (!CodeFormat().IsMatch(definition.Kod))
                {
                    throw new InvalidOperationException($"Niepoprawny kod uprawnienia '{definition.Kod}' (moduł {provider.Modul}); format: zasob.akcja (małe litery, cyfry, myślnik).");
                }

                if (resourceOwners.TryGetValue(definition.Zasob, out var owner) && owner != provider.Modul)
                {
                    throw new InvalidOperationException($"Zasób '{definition.Zasob}' należy do modułu {owner}, a deklaruje go także {provider.Modul}.");
                }

                resourceOwners[definition.Zasob] = provider.Modul;
                if (!_byCode.TryAdd(definition.Kod, (definition, provider.Modul)))
                {
                    throw new InvalidOperationException($"Duplikat kodu uprawnienia '{definition.Kod}' (moduł {provider.Modul}).");
                }
            }
        }
    }

    public IReadOnlyCollection<PermissionDefinition> All => _byCode.Values.Select(v => v.Definition).OrderBy(d => d.Kod, StringComparer.Ordinal).ToList();

    public bool Contains(string code) => _byCode.ContainsKey(code);

    public string ModulOf(string code) => _byCode[code].Modul;

    [GeneratedRegex("^[a-z][a-z0-9-]*\\.[a-z][a-z0-9-]*$")]
    private static partial Regex CodeFormat();
}
