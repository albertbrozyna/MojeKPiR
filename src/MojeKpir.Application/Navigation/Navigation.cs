using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Navigation;

/// <summary>Pozycja menu SPA (backend-driven UI, ADR-044): kod stabilny, ścieżka SPA, wymagane uprawnienie (null = każdy członek firmy).</summary>
public sealed record NavigationItem(string Kod, string Etykieta, string Sciezka, string? Ikona, string? WymaganeUprawnienie, int Kolejnosc, string Grupa);

/// <summary>Moduł deklaruje swoje pozycje menu — nowy moduł dokłada pozycję bez edycji SPA ani rdzenia.</summary>
public interface INavigationProvider
{
    IEnumerable<NavigationItem> Items { get; }
}

/// <summary>Katalog pozycji ze wszystkich modułów; filtrowanie po uprawnieniach użytkownika.</summary>
public sealed class NavigationCatalog(IEnumerable<INavigationProvider> providers)
{
    private readonly IReadOnlyList<NavigationItem> _items = [.. providers.SelectMany(p => p.Items).OrderBy(i => i.Grupa, StringComparer.Ordinal).ThenBy(i => i.Kolejnosc)];

    public IReadOnlyList<NavigationItem> All => _items;

    public IReadOnlyList<NavigationItem> For(EffectivePermissions? permissions) =>
        [.. _items.Where(i => permissions is not null && (i.WymaganeUprawnienie is null || permissions.Has(i.WymaganeUprawnienie)))];

    /// <summary>Jak <see cref="For(EffectivePermissions?)"/>, z etykietami przetłumaczonymi (klucz z katalogu, np. dodatku — ADR-064/069; zwykły tekst bez zmian).</summary>
    public IReadOnlyList<NavigationItem> For(EffectivePermissions? permissions, Tlumaczenia.ITranslator translator) =>
        [.. For(permissions).Select(i => i with { Etykieta = translator.Label(i.Etykieta) })];
}

internal sealed class CoreNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items =>
    [
        new("czlonkowie", "Członkowie", "/ustawienia/czlonkowie", "users", "czlonkowie.odczyt", 50, "Ustawienia"),
        new("role", "Role i uprawnienia", "/ustawienia/role", "shield", "role.odczyt", 60, "Ustawienia"),
        new("klucze-api", "Klucze API", "/ustawienia/klucze-api", "key", "klucze-api.odczyt", 70, "Ustawienia"),
        new("audyt", "Dziennik audytu", "/ustawienia/audyt", "history", "audyt.przegladaj", 80, "Ustawienia"),
    ];
}

public sealed record NavigationDto(string ContractVersion, IReadOnlyList<NavigationItem> Items);

public sealed record NawigacjaUzytkownika : IQuery<NavigationDto>;

internal sealed class NawigacjaUzytkownikaHandler(NavigationCatalog catalog, ICurrentPermissions permissions, Tlumaczenia.ITranslator translator)
    : IRequestHandler<NawigacjaUzytkownika, Result<NavigationDto>>
{
    public const string ContractVersion = "1";

    public async Task<Result<NavigationDto>> Handle(NawigacjaUzytkownika request, CancellationToken cancellationToken) =>
        new NavigationDto(ContractVersion, catalog.For(await permissions.GetAsync(cancellationToken).ConfigureAwait(false), translator));
}

public sealed record KontekstFirmyDto(Guid Id, string Nazwa);

public sealed record KontekstDto(
    string ContractVersion,
    Guid UserId,
    string Email,
    bool EmailConfirmed,
    string Channel,
    IReadOnlyCollection<string> AuthenticationMethods,
    DateTimeOffset? AuthTime,
    KontekstFirmyDto? ActiveFirm,
    IReadOnlyList<KontekstFirmyDto> Firms,
    bool MfaEnabled,
    bool MfaRequired,
    IReadOnlyList<NavigationItem> Navigation,
    IReadOnlyDictionary<string, bool> Features);

/// <summary>Kontekst UI: użytkownik, aktywna firma, firmy, wymagania MFA, menu przefiltrowane uprawnieniami, flagi funkcji, wersja kontraktu.</summary>
public sealed record KontekstUzytkownika : IQuery<KontekstDto>;

internal sealed class KontekstUzytkownikaHandler(
    ICurrentUser user,
    IIdentityGateway identity,
    ITenantRepository tenants,
    ICurrentPermissions permissions,
    NavigationCatalog navigation,
    Identity.Mfa.IMfaRepository mfa,
    Identity.Mfa.IPrivilegedRoleChecker privileged,
    Tlumaczenia.ITranslator translator) : IRequestHandler<KontekstUzytkownika, Result<KontekstDto>>
{
    public async Task<Result<KontekstDto>> Handle(KontekstUzytkownika request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId || await identity.GetAccountAsync(userId, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        var firms = (await tenants.ListForUserAsync(userId, cancellationToken).ConfigureAwait(false))
            .Where(f => f.Czlonkostwo == Domain.Tenancy.StatusCzlonkostwa.Aktywne && f.Status == Domain.Tenancy.StatusTenanta.Aktywny)
            .Select(f => new KontekstFirmyDto(f.TenantId, f.Nazwa))
            .ToList();
        var active = user.TenantId is { } tenantId ? firms.FirstOrDefault(f => f.Id == tenantId.Value) : null;
        var effective = active is null ? null : await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var enabled = await mfa.IsEnabledAsync(userId, cancellationToken).ConfigureAwait(false);
        var required = await privileged.HasPrivilegedRoleAnywhereAsync(userId, cancellationToken).ConfigureAwait(false);
        return new KontekstDto(
            NawigacjaUzytkownikaHandler.ContractVersion,
            userId.Value,
            account.Email,
            account.EmailConfirmed,
            user.IsApiKey ? "apikey" : "session",
            user.AuthenticationMethods,
            user.AuthTime,
            active,
            firms,
            enabled,
            required && !enabled,
            navigation.For(effective, translator),
            new Dictionary<string, bool>());
    }
}
