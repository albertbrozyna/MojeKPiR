using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.Akcje;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Akcje;

public interface IDostosowanieAkcjiRepository
{
    void Add(DostosowanieAkcji dostosowanie);

    void Remove(DostosowanieAkcji dostosowanie);

    Task<DostosowanieAkcji?> GetAsync(DostosowanieAkcjiId id, CancellationToken cancellationToken);

    /// <summary>Dostosowania firmy oraz (gdy podano) użytkownika; opcjonalnie dla jednego typu zasobu.</summary>
    Task<IReadOnlyList<DostosowanieAkcji>> ListAsync(Guid? uzytkownikId, string? typZasobu, CancellationToken cancellationToken);

    Task<DostosowanieAkcji?> FindAsync(Guid? uzytkownikId, string typZasobu, string kodAkcji, CancellationToken cancellationToken);

    /// <summary>Wszystkie dostosowania akcji (wszystkich użytkowników tenanta) — do sprzątania po usunięciu akcji własnej.</summary>
    Task<IReadOnlyList<DostosowanieAkcji>> ListForActionAsync(string typZasobu, string kodAkcji, CancellationToken cancellationToken);
}

public interface IAkcjaWlasnaRepository
{
    void Add(AkcjaWlasna akcja);

    void Remove(AkcjaWlasna akcja);

    Task<AkcjaWlasna?> GetAsync(AkcjaWlasnaId id, CancellationToken cancellationToken);

    Task<AkcjaWlasna?> FindByKodAsync(string kod, CancellationToken cancellationToken);

    Task<IReadOnlyList<AkcjaWlasna>> ListAsync(string? typZasobu, bool tylkoWlaczone, CancellationToken cancellationToken);
}

public sealed record DostosowanieAkcjiDto(
    Guid Id, string Zakres, string TypZasobu, string KodAkcji, bool Ukryta, string? Etykieta, int? Kolejnosc, string? Grupa,
    string? Ikona, string? Potwierdzenie, string? Skrot, string? Styl)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "dostosowanie-akcji";

    string Security.IAuditSubject.ResourceId => Id.ToString();

    internal static DostosowanieAkcjiDto Z(DostosowanieAkcji d) => new(
        d.Id.Value, d.UzytkownikId is null ? AkcjeSupport.ZakresFirma : AkcjeSupport.ZakresOsobisty, d.TypZasobu, d.KodAkcji, d.Ukryta, d.Etykieta,
        d.Kolejnosc, d.Grupa, d.Ikona, d.Potwierdzenie, d.Skrot, d.Styl);
}

public sealed record AkcjaWlasnaDto(
    Guid Id, string TypZasobu, string Kod, string Etykieta, string TypHandlera, IReadOnlyDictionary<string, string> Konfiguracja, bool Wlaczona, bool MaSekret)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "akcja-wlasna";

    string Security.IAuditSubject.ResourceId => Id.ToString();

    internal static AkcjaWlasnaDto Z(AkcjaWlasna a) => new(
        a.Id.Value, a.TypZasobu, a.Kod, a.Etykieta, a.TypHandlera, AkcjeSupport.OdczytajKonfiguracje(a.Konfiguracja), a.Wlaczona, a.SekretZaszyfrowany is not null);
}

/// <summary>Sekret podpisu webhooka jest zwracany wyłącznie raz (przy utworzeniu i rotacji); w bazie jest tylko zaszyfrowany.</summary>
public sealed record AkcjaWlasnaZSekretemDto(AkcjaWlasnaDto Akcja, string? Sekret)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "akcja-wlasna";

    string Security.IAuditSubject.ResourceId => Akcja.Id.ToString();
}

public sealed record AkcjaKatalogDto(string Kod, string Etykieta, string? WymaganeUprawnienie, string Zrodlo);

public sealed record TypZasobuAkcjiDto(string Kod, string Nazwa, IReadOnlyList<AkcjaKatalogDto> Akcje);

public sealed record UruchomienieAkcjiDto(Guid WywolanieId);

internal static class AkcjeSupport
{
    public const string ZakresFirma = "firma";
    public const string ZakresOsobisty = "ja";
    public const string PurposeSekret = "akcja-wlasna-sekret";
    public const int MaksAkcjiWlasnych = 50;
    public const int MaksDostosowan = 500;

    public static readonly Error NieIstnieje = Error.NotFound("akcje.dostosowanie_nie_istnieje", "Dostosowanie akcji nie istnieje.");
    public static readonly Error WlasnaNieIstnieje = Error.NotFound("akcje.wlasna_nie_istnieje", "Akcja własna nie istnieje.");
    public static readonly Error BrakUzytkownika = Error.Forbidden("akcje.brak_uzytkownika", "Dostosowania osobiste wymagają zalogowanego użytkownika.");
    public static readonly Error BrakUprawnieniaFirmy = Error.Forbidden("akcje.brak_uprawnienia_firmy", "Dostosowanie akcji firmy wymaga uprawnienia akcje.dostosowanie.");

    public static Security.EncryptionContext Kontekst(MojeKpir.Domain.SharedKernel.Primitives.TenantId tenant, Guid id) => new(tenant, PurposeSekret, id.ToString());

    // Format: klucz=wartość&klucz=wartość (Uri.EscapeDataString) — Application nie używa System.Text.Json (testy architektury).
    public static string Konfiguracja(IReadOnlyDictionary<string, string>? k) =>
        string.Join('&', (k ?? new Dictionary<string, string>()).Select(p => $"{Uri.EscapeDataString(p.Key)}={Uri.EscapeDataString(p.Value)}"));

    public static IReadOnlyDictionary<string, string> OdczytajKonfiguracje(string zapis)
    {
        var wynik = new Dictionary<string, string>();
        foreach (var para in (zapis ?? string.Empty).Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = para.IndexOf('=', StringComparison.Ordinal);
            if (i > 0)
            {
                wynik[Uri.UnescapeDataString(para[..i])] = Uri.UnescapeDataString(para[(i + 1)..]);
            }
        }

        return wynik;
    }

    /// <summary>Czy akcja o danym kodzie istnieje w katalogu typu zasobu (wbudowana z deskryptora albo własna firmy).</summary>
    public static async Task<bool> ZnanaAkcjaAsync(ActionResourceType typ, string kod, IAkcjaWlasnaRepository wlasne, CancellationToken cancellationToken) =>
        typ.Actions.Any(a => a.Code == kod)
        || (kod.StartsWith(AkcjaWlasna.PrefiksKodu, StringComparison.Ordinal) && await wlasne.FindByKodAsync(kod, cancellationToken).ConfigureAwait(false) is { } w && w.TypZasobu == typ.Code);

    public static async Task<bool> MozeFirmeAsync(ICurrentPermissions permissions, CancellationToken cancellationToken) =>
        (await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Has("akcje.dostosowanie") == true;
}

internal sealed class AkcjePermissionProvider : IPermissionProvider
{
    public string Modul => "Akcje";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("akcje", "odczyt", "Podgląd katalogu akcji i dostosowań przycisków"),
        new("akcje", "preferencje", "Własne dostosowania przycisków (widoczne tylko dla użytkownika)"),
        new("akcje", "dostosowanie", "Dostosowanie przycisków firmy i definiowanie akcji własnych (webhook)", PermissionTags.TylkoWlasciciel),
        new("akcje", "uruchamianie", "Uruchamianie akcji własnych firmy"),
    ];
}

internal sealed class AkcjeNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("akcje", "Przyciski i akcje", "/ustawienia/akcje", "tune", "akcje.odczyt", 130, "Ustawienia"),
    ];
}
