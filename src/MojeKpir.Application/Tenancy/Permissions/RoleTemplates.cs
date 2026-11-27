namespace MojeKpir.Application.Tenancy.Permissions;

/// <summary>Szablon roli systemowej; uprawnienia wyliczane z katalogu wg konwencji (ADR-016).</summary>
public interface IRoleTemplate
{
    string Kod { get; }

    string Nazwa { get; }

    string Opis { get; }

    IReadOnlyCollection<string> Select(PermissionCatalog catalog);
}

public static class SystemRoles
{
    public const string Owner = "Owner";
    public const string Accountant = "Accountant";
    public const string Viewer = "Viewer";
    public const string Auditor = "Auditor";
}

internal sealed class OwnerTemplate : IRoleTemplate
{
    public string Kod => SystemRoles.Owner;

    public string Nazwa => "Właściciel";

    public string Opis => "Pełny dostęp do firmy.";

    public IReadOnlyCollection<string> Select(PermissionCatalog catalog) => catalog.All.Select(d => d.Kod).ToList();
}

internal sealed class AccountantTemplate : IRoleTemplate
{
    public string Kod => SystemRoles.Accountant;

    public string Nazwa => "Księgowy";

    public string Opis => "Wszystko poza administracją firmy.";

    public IReadOnlyCollection<string> Select(PermissionCatalog catalog) =>
        catalog.All.Where(d => !d.Tags.HasFlag(PermissionTags.TylkoWlasciciel)).Select(d => d.Kod).ToList();
}

internal sealed class ViewerTemplate : IRoleTemplate
{
    public string Kod => SystemRoles.Viewer;

    public string Nazwa => "Podgląd";

    public string Opis => "Wyłącznie odczyt (bez uprawnień tylko dla właściciela).";

    public IReadOnlyCollection<string> Select(PermissionCatalog catalog) => catalog.All.Where(d => d.IsRead && !d.Tags.HasFlag(PermissionTags.TylkoWlasciciel)).Select(d => d.Kod).ToList();
}

internal sealed class AuditorTemplate : IRoleTemplate
{
    public string Kod => SystemRoles.Auditor;

    public string Nazwa => "Audytor";

    public string Opis => "Odczyt oraz uprawnienia audytorskie.";

    public IReadOnlyCollection<string> Select(PermissionCatalog catalog) =>
        catalog.All.Where(d => (d.IsRead && !d.Tags.HasFlag(PermissionTags.TylkoWlasciciel)) || d.Tags.HasFlag(PermissionTags.DlaAudytora)).Select(d => d.Kod).ToList();
}

/// <summary>Uprawnienia rdzenia (członkostwa i role); firma.utworz jest globalne (każdy zalogowany) i nie występuje w katalogu.</summary>
internal sealed class TenancyPermissionProvider : IPermissionProvider
{
    public string Modul => "Tenancy";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("czlonkowie", "odczyt", "Podgląd członków firmy"),
        new("czlonkowie", "zapros", "Zapraszanie członków", PermissionTags.TylkoWlasciciel),
        new("czlonkowie", "zarzadzaj", "Zawieszanie, przywracanie i usuwanie członków", PermissionTags.TylkoWlasciciel),
        new("czlonkowie", "przypisz-role", "Przypisywanie ról członkom", PermissionTags.TylkoWlasciciel),
        new("role", "odczyt", "Podgląd ról i katalogu uprawnień"),
        new("role", "utworz", "Tworzenie ról", PermissionTags.TylkoWlasciciel),
        new("role", "edytuj", "Edycja ról i ich uprawnień", PermissionTags.TylkoWlasciciel),
        new("role", "usun", "Usuwanie ról", PermissionTags.TylkoWlasciciel),
        new("klucze-api", "odczyt", "Podgląd kluczy API", PermissionTags.TylkoWlasciciel),
        new("klucze-api", "zarzadzaj", "Tworzenie i odwoływanie kluczy API", PermissionTags.TylkoWlasciciel),
    ];
}
