using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.PolaWlasne;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.PolaWlasne;

public sealed record DefinicjaPolaDto(
    Guid Id, string TypEncji, string Klucz, string Etykieta, string Typ, bool Wymagane, FieldNode? Domyslna, int Kolejnosc, string? Grupa,
    FieldNode? Opcje, bool Wrazliwe, bool Przeszukiwalne, bool Zarchiwizowana, DateTimeOffset UtworzonoO)
    : Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "pole-wlasne-definicja";

    string Security.IAuditSubject.ResourceId => Id.ToString();

    internal static DefinicjaPolaDto Z(DefinicjaPola d, IFieldNodeParser parser) => new(
        d.Id.Value, d.TypEncji, d.Klucz, d.Etykieta, d.Typ, d.Wymagane, d.DomyslnaJson is null ? null : parser.Parse(d.DomyslnaJson), d.Kolejnosc, d.Grupa,
        d.OpcjeJson is null ? null : parser.Parse(d.OpcjeJson), d.Wrazliwe, d.Przeszukiwalne, d.Zarchiwizowana, d.UtworzonoO);
}

/// <summary>Dane nowej definicji. <c>Domyslna</c> i <c>Opcje</c> to JSON zgodny z typem pola (zob. <c>GET /pola-wlasne/typy</c>).</summary>
public sealed record DefinicjaPolaDane(
    string? TypEncji, string? Klucz, string? Etykieta, string? Typ, bool Wymagane, FieldNode? Domyslna, int? Kolejnosc, string? Grupa,
    FieldNode? Opcje, bool Wrazliwe, bool Przeszukiwalne);

/// <summary>Zmiana definicji. <c>Typ</c>, <c>Klucz</c> i <c>Wrazliwe</c> są opcjonalne — jeśli podane i różne od zapisanych, żądanie jest odrzucane (niezmienne).</summary>
public sealed record DefinicjaPolaZmiana(
    string? Etykieta, bool Wymagane, FieldNode? Domyslna, int? Kolejnosc, string? Grupa, FieldNode? Opcje, bool Przeszukiwalne,
    string? Typ = null, string? Klucz = null, bool? Wrazliwe = null);

public sealed record TypPolaDto(
    string Klucz, string Nazwa, string TypUi, FieldNode SchematOpcji, FieldNode SchematWartosci, IReadOnlyList<string> OperatoryFiltra, bool Sortowalny);

public sealed record RozszerzalnaEncjaDto(string Klucz, string Nazwa);

public sealed record KatalogTypowPolDto(IReadOnlyList<TypPolaDto> Typy, IReadOnlyList<RozszerzalnaEncjaDto> Encje, IReadOnlyList<string> CeleReferencji);

internal static class DefinicjeSupport
{
    public const int MaksymalnaLiczbaDefinicji = 100;

    public static readonly Error NieIstnieje = Error.NotFound("pole_wlasne.nie_istnieje", "Definicja pola nie istnieje.");

    /// <summary>Waliduje opcje i wartość domyślną względem typu; zwraca kanoniczny JSON opcji i domyślnej (lub błąd walidacji).</summary>
    public static async Task<Result<(string? Opcje, string? Domyslna)>> SprawdzAsync(
        CustomFieldRegistry registry, string typ, string key, FieldNode? opcje, FieldNode? domyslna, bool wrazliwe, CancellationToken cancellationToken)
    {
        var fieldType = registry.Type(typ);
        if (fieldType is null)
        {
            return Error.Validation("pole_wlasne.niepoprawne", "Definicja pola jest niepoprawna.", new Dictionary<string, string[]> { ["typ"] = [$"Nieznany typ pola '{typ}'."] });
        }

        var opcjeJson = Present(opcje);
        var domyslnaJson = Present(domyslna);
        var errors = new Dictionary<string, string[]>();
        var opcjeCheck = fieldType.ValidateOptions(opcjeJson, registry);
        if (opcjeCheck.IsFailure)
        {
            errors["opcje"] = [opcjeCheck.Error.Message];
        }
        else if (domyslnaJson is { } d)
        {
            if (wrazliwe)
            {
                errors["domyslna"] = ["Pole wrażliwe nie może mieć wartości domyślnej (definicje nie są szyfrowane)."];
            }
            else
            {
                var normalized = await fieldType.NormalizeAsync(d, new FieldContext(key, opcjeJson, registry), cancellationToken).ConfigureAwait(false);
                if (normalized.IsFailure)
                {
                    errors["domyslna"] = [normalized.Error.Message];
                }
                else
                {
                    domyslnaJson = normalized.Value;
                }
            }
        }

        if (errors.Count > 0)
        {
            return Error.Validation("pole_wlasne.niepoprawne", "Definicja pola jest niepoprawna.", errors);
        }

        return (opcjeJson?.ToJson(), domyslnaJson?.ToJson());
    }

    private static FieldNode? Present(FieldNode? value) => value is { Kind: not (FieldKind.Null) } v ? v : null;
}

// ---------- Zapytania ----------

[RequiresPermission("pola-wlasne.odczyt")]
[AllowApiKey]
public sealed record ListaDefinicjiPol(string? TypEncji, bool Zarchiwizowane) : IQuery<IReadOnlyList<DefinicjaPolaDto>>, ITenantScoped;

internal sealed class ListaDefinicjiPolHandler(IDefinicjaPolaRepository definicje, IFieldNodeParser parser)
    : IRequestHandler<ListaDefinicjiPol, Result<IReadOnlyList<DefinicjaPolaDto>>>
{
    public async Task<Result<IReadOnlyList<DefinicjaPolaDto>>> Handle(ListaDefinicjiPol request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<DefinicjaPolaDto>>.Success(
            [.. (await definicje.ListAsync(request.TypEncji, request.Zarchiwizowane, cancellationToken).ConfigureAwait(false)).Select(d => DefinicjaPolaDto.Z(d, parser))]);
}

[RequiresPermission("pola-wlasne.odczyt")]
[AllowApiKey]
public sealed record PobierzDefinicjePola(Guid Id) : IQuery<DefinicjaPolaDto>, ITenantScoped;

internal sealed class PobierzDefinicjePolaHandler(IDefinicjaPolaRepository definicje, IFieldNodeParser parser) : IRequestHandler<PobierzDefinicjePola, Result<DefinicjaPolaDto>>
{
    public async Task<Result<DefinicjaPolaDto>> Handle(PobierzDefinicjePola request, CancellationToken cancellationToken) =>
        await definicje.GetAsync(new DefinicjaPolaId(request.Id), cancellationToken).ConfigureAwait(false) is { } d ? DefinicjaPolaDto.Z(d, parser) : DefinicjeSupport.NieIstnieje;
}

/// <summary>Katalog typów pól (z JSON Schema opcji i wartości) oraz encji, które można rozszerzyć.</summary>
[RequiresPermission("pola-wlasne.odczyt")]
[AllowApiKey]
public sealed record KatalogTypowPol : IQuery<KatalogTypowPolDto>, ITenantScoped;

internal sealed class KatalogTypowPolHandler(CustomFieldRegistry registry, IEnumerable<ICustomFieldReferenceTarget> targets, IFieldNodeParser parser)
    : IRequestHandler<KatalogTypowPol, Result<KatalogTypowPolDto>>
{
    public Task<Result<KatalogTypowPolDto>> Handle(KatalogTypowPol request, CancellationToken cancellationToken) =>
        Task.FromResult(Result<KatalogTypowPolDto>.Success(new KatalogTypowPolDto(
            [.. registry.Types.OrderBy(t => t.Key, StringComparer.Ordinal).Select(t => new TypPolaDto(
                t.Key, t.DisplayName, t.UiHints(null).UiType, parser.Parse(t.OptionsSchemaJson), parser.Parse(t.ValueSchemaJson(null)), t.FilterOperators, t.SortKind != FieldSortKind.None))],
            [.. registry.Hosts.OrderBy(h => h.EntityType, StringComparer.Ordinal).Select(h => new RozszerzalnaEncjaDto(h.EntityType, h.DisplayName))],
            [.. targets.Select(t => t.EntityType).Order(StringComparer.Ordinal)])));
}

// ---------- Komendy ----------

[RequiresPermission("pola-wlasne.zarzadzanie")]
[AllowApiKey]
public sealed record UtworzDefinicjePola(DefinicjaPolaDane Dane) : ICommand<DefinicjaPolaDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzDefinicjePolaValidator : AbstractValidator<UtworzDefinicjePola>
{
    public UtworzDefinicjePolaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        RuleFor(x => x.Dane.TypEncji).NotEmpty().MaximumLength(40).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Klucz).NotEmpty().MaximumLength(DefinicjaPola.MaksymalnaDlugoscKlucza).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Etykieta).NotEmpty().MaximumLength(DefinicjaPola.MaksymalnaDlugoscEtykietyZapisu).When(x => x.Dane is not null);
        RuleFor(x => x.Dane.Typ).NotEmpty().MaximumLength(32).When(x => x.Dane is not null);
    }
}

internal sealed class UtworzDefinicjePolaHandler(
    IDefinicjaPolaRepository definicje, CustomFieldRegistry registry, ITenantContext tenant, IIdGenerator ids, TimeProvider time, IFieldNodeParser parser)
    : IRequestHandler<UtworzDefinicjePola, Result<DefinicjaPolaDto>>
{
    public async Task<Result<DefinicjaPolaDto>> Handle(UtworzDefinicjePola request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var typEncji = d.TypEncji?.Trim() ?? string.Empty;
        if (registry.Host(typEncji) is null)
        {
            return Error.Validation("pole_wlasne.niepoprawne", "Definicja pola jest niepoprawna.", new Dictionary<string, string[]> { ["typEncji"] = [$"Encja '{typEncji}' nie obsługuje pól własnych."] });
        }

        var klucz = d.Klucz?.Trim() ?? string.Empty;
        var typ = d.Typ?.Trim() ?? string.Empty;
        var sprawdzone = await DefinicjeSupport.SprawdzAsync(registry, typ, klucz, d.Opcje, d.Domyslna, d.Wrazliwe, cancellationToken).ConfigureAwait(false);
        if (sprawdzone.IsFailure)
        {
            return sprawdzone.Error;
        }

        var type = registry.Type(typ)!;
        if (d.Przeszukiwalne && type.FilterOperators.Count == 0 && type.SortKind == FieldSortKind.None)
        {
            return Error.Validation("pole_wlasne.niepoprawne", "Definicja pola jest niepoprawna.", new Dictionary<string, string[]> { ["przeszukiwalne"] = ["Ten typ pola nie obsługuje wyszukiwania."] });
        }

        var istniejace = await definicje.ListAsync(typEncji, null, cancellationToken).ConfigureAwait(false);
        if (istniejace.Any(x => x.Klucz == klucz))
        {
            return Error.Conflict("pole_wlasne.klucz_zajety", "Pole o tym kluczu już istnieje (także zarchiwizowane — klucze nie są ponownie używane).");
        }

        if (istniejace.Count >= DefinicjeSupport.MaksymalnaLiczbaDefinicji)
        {
            return Error.BusinessRule("pole_wlasne.limit", $"Najwyżej {DefinicjeSupport.MaksymalnaLiczbaDefinicji} pól własnych na encję.").WithArgs(("max", DefinicjeSupport.MaksymalnaLiczbaDefinicji));
        }

        var kolejnosc = d.Kolejnosc ?? (istniejace.Count == 0 ? 10 : istniejace.Max(x => x.Kolejnosc) + 10);
        var nowa = DefinicjaPola.Utworz(
            new DefinicjaPolaId(ids.NewId()), tenantId,
            new DaneDefinicjiPola(typEncji, klucz, d.Etykieta ?? string.Empty, typ, d.Wymagane, sprawdzone.Value.Domyslna, kolejnosc, d.Grupa, sprawdzone.Value.Opcje, d.Wrazliwe, d.Przeszukiwalne),
            time.GetUtcNow());
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        definicje.Add(nowa.Value);
        return DefinicjaPolaDto.Z(nowa.Value, parser);
    }
}

[RequiresPermission("pola-wlasne.zarzadzanie")]
[AllowApiKey]
public sealed record ZmienDefinicjePola(Guid Id, DefinicjaPolaZmiana Dane) : ICommand<DefinicjaPolaDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "pole-wlasne-definicja";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienDefinicjePolaValidator : AbstractValidator<ZmienDefinicjePola>
{
    public ZmienDefinicjePolaValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class ZmienDefinicjePolaHandler(IDefinicjaPolaRepository definicje, CustomFieldRegistry registry, IFieldNodeParser parser)
    : IRequestHandler<ZmienDefinicjePola, Result<DefinicjaPolaDto>>
{
    public async Task<Result<DefinicjaPolaDto>> Handle(ZmienDefinicjePola request, CancellationToken cancellationToken)
    {
        if (await definicje.GetAsync(new DefinicjaPolaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } definicja)
        {
            return DefinicjeSupport.NieIstnieje;
        }

        var d = request.Dane;
        var sprawdzone = await DefinicjeSupport.SprawdzAsync(registry, definicja.Typ, definicja.Klucz, d.Opcje, d.Domyslna, definicja.Wrazliwe, cancellationToken).ConfigureAwait(false);
        if (sprawdzone.IsFailure)
        {
            return sprawdzone.Error;
        }

        var type = registry.Type(definicja.Typ)!;
        if (d.Przeszukiwalne && type.FilterOperators.Count == 0 && type.SortKind == FieldSortKind.None)
        {
            return Error.Validation("pole_wlasne.niepoprawne", "Definicja pola jest niepoprawna.", new Dictionary<string, string[]> { ["przeszukiwalne"] = ["Ten typ pola nie obsługuje wyszukiwania."] });
        }

        var wynik = definicja.Zmien(new DaneDefinicjiPola(
            definicja.TypEncji, d.Klucz ?? definicja.Klucz, d.Etykieta ?? string.Empty, d.Typ ?? definicja.Typ, d.Wymagane, sprawdzone.Value.Domyslna,
            d.Kolejnosc ?? definicja.Kolejnosc, d.Grupa, sprawdzone.Value.Opcje, d.Wrazliwe ?? definicja.Wrazliwe, d.Przeszukiwalne));
        return wynik.IsFailure ? wynik.Error : DefinicjaPolaDto.Z(definicja, parser);
    }
}

[RequiresPermission("pola-wlasne.zarzadzanie")]
[AllowApiKey]
public sealed record ArchiwizujDefinicjePola(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "pole-wlasne-definicja";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class ArchiwizujDefinicjePolaHandler(IDefinicjaPolaRepository definicje) : IRequestHandler<ArchiwizujDefinicjePola, Result>
{
    public async Task<Result> Handle(ArchiwizujDefinicjePola request, CancellationToken cancellationToken) =>
        await definicje.GetAsync(new DefinicjaPolaId(request.Id), cancellationToken).ConfigureAwait(false) is { } d ? d.Archiwizuj() : DefinicjeSupport.NieIstnieje;
}

[RequiresPermission("pola-wlasne.zarzadzanie")]
[AllowApiKey]
public sealed record PrzywrocDefinicjePola(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "pole-wlasne-definicja";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzywrocDefinicjePolaHandler(IDefinicjaPolaRepository definicje) : IRequestHandler<PrzywrocDefinicjePola, Result>
{
    public async Task<Result> Handle(PrzywrocDefinicjePola request, CancellationToken cancellationToken) =>
        await definicje.GetAsync(new DefinicjaPolaId(request.Id), cancellationToken).ConfigureAwait(false) is { } d ? d.Przywroc() : DefinicjeSupport.NieIstnieje;
}

/// <summary>Ustawia kolejność wskazanych (aktywnych) definicji tej encji zgodnie z listą (10, 20, 30, …); pozostałe zostają bez zmian.</summary>
[RequiresPermission("pola-wlasne.zarzadzanie")]
[AllowApiKey]
public sealed record PrzestawDefinicjePol(string TypEncji, IReadOnlyList<Guid> Ids) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "pole-wlasne-definicja";

    string Security.IAuditSubject.ResourceId => TypEncji;
}

public sealed class PrzestawDefinicjePolValidator : AbstractValidator<PrzestawDefinicjePol>
{
    public PrzestawDefinicjePolValidator()
    {
        RuleFor(x => x.TypEncji).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Ids).NotNull().NotEmpty().Must(i => i.Count <= DefinicjeSupport.MaksymalnaLiczbaDefinicji && i.Distinct().Count() == i.Count)
            .WithMessage("Lista identyfikatorów nie może zawierać duplikatów (maks. 100).");
    }
}

internal sealed class PrzestawDefinicjePolHandler(IDefinicjaPolaRepository definicje) : IRequestHandler<PrzestawDefinicjePol, Result>
{
    public async Task<Result> Handle(PrzestawDefinicjePol request, CancellationToken cancellationToken)
    {
        var wszystkie = (await definicje.ListAsync(request.TypEncji, false, cancellationToken).ConfigureAwait(false)).ToDictionary(d => d.Id.Value);
        if (request.Ids.Any(id => !wszystkie.ContainsKey(id)))
        {
            return Error.Validation("pole_wlasne.kolejnosc", "Lista zawiera nieznane lub zarchiwizowane definicje tej encji.").WithKey("pole_wlasne.kolejnosc.lista");
        }

        var kolejnosc = 10;
        foreach (var id in request.Ids)
        {
            var wynik = wszystkie[id].UstawKolejnosc(kolejnosc);
            if (wynik.IsFailure)
            {
                return wynik;
            }

            kolejnosc += 10;
        }

        return Result.Success();
    }
}

// ---------- Uprawnienia ----------

internal sealed class PolaWlasnePermissionProvider : IPermissionProvider
{
    public string Modul => "PolaWlasne";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("pola-wlasne", "odczyt", "Podgląd definicji pól własnych"),
        new("pola-wlasne", "zarzadzanie", "Tworzenie, zmiana i archiwizacja definicji pól własnych"),
    ];
}
