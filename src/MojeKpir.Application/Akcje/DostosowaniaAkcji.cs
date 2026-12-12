using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Akcje;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Akcje;

public sealed record DostosowanieAkcjiDane(
    bool Ukryta, string? Etykieta, int? Kolejnosc, string? Grupa, string? Ikona, string? Potwierdzenie, string? Skrot, string? Styl)
{
    internal DaneDostosowania DoDomeny() => new(Ukryta, Etykieta, Kolejnosc, Grupa, Ikona, Potwierdzenie, Skrot, Styl);
}

// ---------- Katalog ----------

[RequiresPermission("akcje.odczyt")]
[AllowApiKey]
public sealed record KatalogAkcji(string? TypZasobu) : IQuery<IReadOnlyList<TypZasobuAkcjiDto>>, ITenantScoped;

internal sealed class KatalogAkcjiHandler(ActionResourceTypes typy, IAkcjaWlasnaRepository wlasne)
    : IRequestHandler<KatalogAkcji, Result<IReadOnlyList<TypZasobuAkcjiDto>>>
{
    public async Task<Result<IReadOnlyList<TypZasobuAkcjiDto>>> Handle(KatalogAkcji request, CancellationToken cancellationToken)
    {
        var typ = request.TypZasobu is null ? null : typy.Find(request.TypZasobu);
        if (request.TypZasobu is not null && typ is null)
        {
            return Error.NotFound("akcje.typ_nieznany", "Nieznany typ zasobu.");
        }

        var wlasneAkcje = await wlasne.ListAsync(typ?.Code, false, cancellationToken).ConfigureAwait(false);
        var wynik = new List<TypZasobuAkcjiDto>();
        foreach (var t in typ is null ? typy.All : [typ])
        {
            var akcje = t.Actions.Select(a => new AkcjaKatalogDto(a.Code, a.DefaultLabel, a.RequiredPermission, "wbudowana"))
                .Concat(wlasneAkcje.Where(w => w.TypZasobu == t.Code).Select(w => new AkcjaKatalogDto(w.Kod, w.Etykieta, "akcje.uruchamianie", "wlasna")))
                .OrderBy(a => a.Kod, StringComparer.Ordinal)
                .ToList();
            wynik.Add(new TypZasobuAkcjiDto(t.Code, t.DisplayName, akcje));
        }

        return wynik.OrderBy(t => t.Kod, StringComparer.Ordinal).ToList();
    }
}

// ---------- Dostosowania ----------

[RequiresPermission("akcje.odczyt")]
[AllowApiKey]
public sealed record ListaDostosowanAkcji(string? TypZasobu) : IQuery<IReadOnlyList<DostosowanieAkcjiDto>>, ITenantScoped;

internal sealed class ListaDostosowanAkcjiHandler(IDostosowanieAkcjiRepository repo, ITenantContext tenant)
    : IRequestHandler<ListaDostosowanAkcji, Result<IReadOnlyList<DostosowanieAkcjiDto>>>
{
    public async Task<Result<IReadOnlyList<DostosowanieAkcjiDto>>> Handle(ListaDostosowanAkcji request, CancellationToken cancellationToken)
    {
        var lista = await repo.ListAsync(tenant.User?.Value, request.TypZasobu, cancellationToken).ConfigureAwait(false);
        return lista.OrderBy(d => d.TypZasobu, StringComparer.Ordinal).ThenBy(d => d.KodAkcji, StringComparer.Ordinal).Select(DostosowanieAkcjiDto.Z).ToList();
    }
}

[RequiresPermission("akcje.preferencje")]
[AllowApiKey]
public sealed record UtworzDostosowanieAkcji(string Zakres, string TypZasobu, string KodAkcji, DostosowanieAkcjiDane Dane) : ICommand<DostosowanieAkcjiDto>, ITenantScoped;

public sealed class UtworzDostosowanieAkcjiValidator : AbstractValidator<UtworzDostosowanieAkcji>
{
    public UtworzDostosowanieAkcjiValidator()
    {
        RuleFor(x => x.Zakres).Must(z => z is AkcjeSupport.ZakresFirma or AkcjeSupport.ZakresOsobisty).WithMessage("Zakres: firma lub ja.");
        RuleFor(x => x.TypZasobu).NotEmpty().MaximumLength(ReguliAkcji.MaksKod);
        RuleFor(x => x.KodAkcji).NotEmpty().MaximumLength(ReguliAkcji.MaksKod);
        RuleFor(x => x.Dane).NotNull();
    }
}

internal sealed class UtworzDostosowanieAkcjiHandler(
    IDostosowanieAkcjiRepository repo, IAkcjaWlasnaRepository wlasne, ActionResourceTypes typy, ICurrentPermissions permissions, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<UtworzDostosowanieAkcji, Result<DostosowanieAkcjiDto>>
{
    public async Task<Result<DostosowanieAkcjiDto>> Handle(UtworzDostosowanieAkcji request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var uzytkownik = await ZakresSupport.UzytkownikAsync(request.Zakres, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (uzytkownik.IsFailure)
        {
            return uzytkownik.Error;
        }

        if (typy.Find(request.TypZasobu) is not { } typ)
        {
            return Error.Validation("akcje.typ_nieznany", "Nieznany typ zasobu.");
        }

        if (!await AkcjeSupport.ZnanaAkcjaAsync(typ, request.KodAkcji, wlasne, cancellationToken).ConfigureAwait(false))
        {
            return Error.Validation("akcje.nieznana_akcja", "Akcja nie istnieje w katalogu tego typu zasobu.");
        }

        if (await repo.FindAsync(uzytkownik.Value, typ.Code, request.KodAkcji, cancellationToken).ConfigureAwait(false) is not null)
        {
            return Error.Conflict("akcje.dostosowanie_istnieje", "Dostosowanie tej akcji w tym zakresie już istnieje — zmień je.");
        }

        if ((await repo.ListAsync(uzytkownik.Value, null, cancellationToken).ConfigureAwait(false)).Count >= AkcjeSupport.MaksDostosowan)
        {
            return Error.BusinessRule("akcje.limit_dostosowan", $"Najwyżej {AkcjeSupport.MaksDostosowan} dostosowań.");
        }

        var nowe = DostosowanieAkcji.Utworz(new DostosowanieAkcjiId(ids.NewId()), tenantId, uzytkownik.Value, typ.Code, request.KodAkcji, request.Dane.DoDomeny());
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        repo.Add(nowe.Value);
        return DostosowanieAkcjiDto.Z(nowe.Value);
    }
}

[RequiresPermission("akcje.preferencje")]
[AllowApiKey]
public sealed record ZmienDostosowanieAkcji(Guid Id, DostosowanieAkcjiDane Dane) : ICommand<DostosowanieAkcjiDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "dostosowanie-akcji";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienDostosowanieAkcjiValidator : AbstractValidator<ZmienDostosowanieAkcji>
{
    public ZmienDostosowanieAkcjiValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class ZmienDostosowanieAkcjiHandler(IDostosowanieAkcjiRepository repo, ICurrentPermissions permissions, ITenantContext tenant)
    : IRequestHandler<ZmienDostosowanieAkcji, Result<DostosowanieAkcjiDto>>
{
    public async Task<Result<DostosowanieAkcjiDto>> Handle(ZmienDostosowanieAkcji request, CancellationToken cancellationToken)
    {
        var d = await ZakresSupport.ZaladujAsync(repo, request.Id, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (d.IsFailure)
        {
            return d.Error;
        }

        var wynik = d.Value.Zmien(request.Dane.DoDomeny());
        return wynik.IsFailure ? wynik.Error : DostosowanieAkcjiDto.Z(d.Value);
    }
}

[RequiresPermission("akcje.preferencje")]
[AllowApiKey]
public sealed record UsunDostosowanieAkcji(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "dostosowanie-akcji";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunDostosowanieAkcjiHandler(IDostosowanieAkcjiRepository repo, ICurrentPermissions permissions, ITenantContext tenant)
    : IRequestHandler<UsunDostosowanieAkcji, Result>
{
    public async Task<Result> Handle(UsunDostosowanieAkcji request, CancellationToken cancellationToken)
    {
        var d = await ZakresSupport.ZaladujAsync(repo, request.Id, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (d.IsFailure)
        {
            return d.Error;
        }

        d.Value.OznaczUsuniete();
        repo.Remove(d.Value);
        return Result.Success();
    }
}

internal static class ZakresSupport
{
    /// <summary>Wyznacza właściciela dostosowania: <c>null</c> dla firmy (wymaga <c>akcje.dostosowanie</c>), id użytkownika dla zakresu osobistego.</summary>
    public static async Task<Result<Guid?>> UzytkownikAsync(string zakres, ICurrentPermissions permissions, ITenantContext tenant, CancellationToken cancellationToken)
    {
        if (zakres == AkcjeSupport.ZakresFirma)
        {
            return await AkcjeSupport.MozeFirmeAsync(permissions, cancellationToken).ConfigureAwait(false)
                ? Result<Guid?>.Success(null)
                : AkcjeSupport.BrakUprawnieniaFirmy;
        }

        return tenant.User is { } user ? Result<Guid?>.Success(user.Value) : AkcjeSupport.BrakUzytkownika;
    }

    /// <summary>Ładuje dostosowanie, które bieżący użytkownik może zmieniać (własne albo firmowe z uprawnieniem); cudze osobiste = 404.</summary>
    public static async Task<Result<DostosowanieAkcji>> ZaladujAsync(
        IDostosowanieAkcjiRepository repo, Guid id, ICurrentPermissions permissions, ITenantContext tenant, CancellationToken cancellationToken)
    {
        var d = await repo.GetAsync(new DostosowanieAkcjiId(id), cancellationToken).ConfigureAwait(false);
        if (d is null || (d.UzytkownikId is { } wlasciciel && wlasciciel != tenant.User?.Value))
        {
            return AkcjeSupport.NieIstnieje;
        }

        if (d.UzytkownikId is null && !await AkcjeSupport.MozeFirmeAsync(permissions, cancellationToken).ConfigureAwait(false))
        {
            return AkcjeSupport.BrakUprawnieniaFirmy;
        }

        return d;
    }
}

/// <summary>
/// Stosuje dostosowania po filtrze uprawnień i stanu: ukrywa, zmienia etykietę, ikonę, grupę, potwierdzenie, skrót, styl i kolejność.
/// Nie dotyka <c>Enabled</c>, <c>Method</c> ani <c>Href</c>. Dostosowanie użytkownika zastępuje dostosowanie firmy dla tej samej akcji.
/// Kolejność: klucz = <c>Order</c> albo (indeks × 10) gdy brak; sortowanie stabilne.
/// </summary>
internal sealed class DostosowaniaActionCustomizer(IDostosowanieAkcjiRepository repo, ITenantContext tenant) : IActionCustomizer
{
    public async Task<IReadOnlyList<ResourceAction>> CustomizeAsync(string resourceType, IReadOnlyList<ResourceAction> actions, CancellationToken cancellationToken)
    {
        if (actions.Count == 0 || tenant.Current is null)
        {
            return actions;
        }

        var wiersze = await repo.ListAsync(tenant.User?.Value, resourceType, cancellationToken).ConfigureAwait(false);
        if (wiersze.Count == 0)
        {
            return actions;
        }

        var wynik = new List<(ResourceAction Akcja, int Klucz)>();
        for (var i = 0; i < actions.Count; i++)
        {
            var a = actions[i];
            var d = wiersze.FirstOrDefault(w => w.KodAkcji == a.Id && w.UzytkownikId is not null && w.UzytkownikId == tenant.User?.Value)
                    ?? wiersze.FirstOrDefault(w => w.KodAkcji == a.Id && w.UzytkownikId is null);
            if (d is null)
            {
                wynik.Add((a, i * 10));
                continue;
            }

            if (d.Ukryta)
            {
                continue;
            }

            var zmieniona = a with
            {
                Label = d.Etykieta ?? a.Label,
                Group = d.Grupa ?? a.Group,
                Icon = d.Ikona ?? a.Icon,
                Confirm = d.Potwierdzenie ?? a.Confirm,
                Shortcut = d.Skrot ?? a.Shortcut,
                Style = d.Styl ?? a.Style,
                Order = d.Kolejnosc ?? a.Order,
            };
            wynik.Add((zmieniona, d.Kolejnosc ?? (i * 10)));
        }

        return [.. wynik.OrderBy(w => w.Klucz).Select(w => w.Akcja)];
    }
}
