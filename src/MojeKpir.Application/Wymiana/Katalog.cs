using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana;

/// <summary>Katalog wymiany: encje widoczne dla użytkownika (z polami, także własnymi) i formaty; encja bez uprawnienia odczytu/zapisu jest niewidoczna.</summary>
[RequiresPermission("wymiana.odczyt")]
[AllowApiKey]
public sealed record KatalogWymiany : IQuery<KatalogWymianyDto>, ITenantScoped;

internal sealed class KatalogWymianyHandler(RejestrEncjiWymiany encje, RejestrFormatowWymiany formaty, ICurrentPermissions permissions, IOptions<WymianaOptions> options)
    : IRequestHandler<KatalogWymiany, Result<KatalogWymianyDto>>
{
    public async Task<Result<KatalogWymianyDto>> Handle(KatalogWymiany request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var wynik = new List<EncjaWymianyDto>();
        foreach (var e in encje.All.OrderBy(e => e.Name, StringComparer.CurrentCulture))
        {
            var import = efektywne?.Has(e.WritePermission) == true;
            var eksport = efektywne?.Has(e.ReadPermission) == true;
            if (!import && !eksport)
            {
                continue;
            }

            var pola = await e.FieldsAsync(cancellationToken).ConfigureAwait(false);
            wynik.Add(new EncjaWymianyDto(
                e.Code, e.Name, import, eksport,
                [.. pola.Select(p => new KolumnaWymianyDto(p.Key, p.Label, p.Type.ToString().ToLowerInvariant(), p.Required, p.IsIdentity, p.Custom, p.Options, p.Hint))],
                [.. e.Filters.Select(f => new FiltrWymianyDto(f.Name, f.Label, f.Type.ToString().ToLowerInvariant(), f.Options))]));
        }

        var o = options.Value;
        return new KatalogWymianyDto(
            wynik,
            [.. formaty.All.Select(f => new FormatWymianyDto(f.Code, f.Name, f.CanRead, f.CanWrite, f.ContentType, f.FileExtension))],
            new LimityWymianyDto(o.MaksRozmiarBajtow, o.MaksWierszy, o.MaksKolumn, o.MaksWierszyEksportuSynchronicznego, o.MaksWierszyEksportu, ReguliWymiany.DozwoloneSeparatory, ReguliWymiany.DozwoloneKodowania));
    }
}

// ---------- Profile mapowań ----------

[RequiresPermission("wymiana.odczyt")]
[AllowApiKey]
public sealed record ListaProfiliWymiany(string? Encja) : IQuery<IReadOnlyList<ProfilWymianyDto>>, ITenantScoped;

internal sealed class ListaProfiliWymianyHandler(IProfilWymianyRepository repo) : IRequestHandler<ListaProfiliWymiany, Result<IReadOnlyList<ProfilWymianyDto>>>
{
    public async Task<Result<IReadOnlyList<ProfilWymianyDto>>> Handle(ListaProfiliWymiany request, CancellationToken cancellationToken) =>
        (await repo.ListAsync(request.Encja, cancellationToken).ConfigureAwait(false)).Select(ProfilWymianyDto.Z).ToList();
}

[RequiresPermission("wymiana.odczyt")]
[AllowApiKey]
public sealed record PobierzProfilWymiany(Guid Id) : IQuery<ProfilWymianyDto>, ITenantScoped;

internal sealed class PobierzProfilWymianyHandler(IProfilWymianyRepository repo) : IRequestHandler<PobierzProfilWymiany, Result<ProfilWymianyDto>>
{
    public async Task<Result<ProfilWymianyDto>> Handle(PobierzProfilWymiany request, CancellationToken cancellationToken) =>
        await repo.GetAsync(new ProfilWymianyId(request.Id), cancellationToken).ConfigureAwait(false) is { } p ? ProfilWymianyDto.Z(p) : WymianaSupport.ProfilNieIstnieje;
}

public sealed class ProfilWymianyDaneValidator : AbstractValidator<ProfilWymianyDane>
{
    public ProfilWymianyDaneValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(ReguliWymiany.MaksNazwaProfilu);
        RuleFor(x => x.Encja).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Format).NotEmpty().MaximumLength(40);
        RuleFor(x => x.Mapowanie).NotNull();
    }
}

internal static class ProfileSupport
{
    /// <summary>Encja i format profilu muszą istnieć, a użytkownik musi móc importować encję; format musi umieć odczyt.</summary>
    public static async Task<Error?> SprawdzAsync(ProfilWymianyDane d, RejestrEncjiWymiany encje, RejestrFormatowWymiany formaty, ICurrentPermissions permissions, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var encja = WymianaSupport.Znajdz(encje, d.Encja.Trim(), efektywne, wymagajZapisu: true);
        if (encja.IsFailure)
        {
            return encja.Error;
        }

        var format = formaty.Find(d.Format.Trim());
        if (format is null)
        {
            return WymianaSupport.FormatNieIstnieje;
        }

        if (!format.CanRead)
        {
            return Error.Validation("wymiana.format_bez_importu", $"Format „{format.Code}” nie obsługuje importu.");
        }

        var pola = (await encja.Value.FieldsAsync(cancellationToken).ConfigureAwait(false)).Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
        var nieznane = d.Mapowanie.Values.Where(v => !pola.Contains(v)).Distinct(StringComparer.Ordinal).ToList();
        return nieznane.Count == 0
            ? null
            : Error.Validation("wymiana.profil.pole", $"Nieznane pola docelowe w mapowaniu: {string.Join(", ", nieznane)}.");
    }
}

[RequiresPermission("wymiana.import")]
[AllowApiKey]
public sealed record UtworzProfilWymiany(ProfilWymianyDane Dane) : ICommand<ProfilWymianyDto>, ITenantScoped;

public sealed class UtworzProfilWymianyValidator : AbstractValidator<UtworzProfilWymiany>
{
    public UtworzProfilWymianyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new ProfilWymianyDaneValidator());
}

internal sealed class UtworzProfilWymianyHandler(
    IProfilWymianyRepository repo, RejestrEncjiWymiany encje, RejestrFormatowWymiany formaty, ICurrentPermissions permissions, ITenantContext tenant, Abstractions.Persistence.IIdGenerator ids,
    TimeProvider time, IOptions<WymianaOptions> options) : IRequestHandler<UtworzProfilWymiany, Result<ProfilWymianyDto>>
{
    public async Task<Result<ProfilWymianyDto>> Handle(UtworzProfilWymiany request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await ProfileSupport.SprawdzAsync(request.Dane, encje, formaty, permissions, cancellationToken).ConfigureAwait(false) is { } blad)
        {
            return blad;
        }

        var istniejace = await repo.ListAsync(null, cancellationToken).ConfigureAwait(false);
        if (istniejace.Count >= options.Value.MaksProfili)
        {
            return Error.BusinessRule("wymiana.profil.limit", $"Najwyżej {options.Value.MaksProfili} profili wymiany.");
        }

        if (istniejace.Any(p => string.Equals(p.Nazwa, request.Dane.Nazwa.Trim(), StringComparison.OrdinalIgnoreCase) && p.Encja == request.Dane.Encja.Trim()))
        {
            return Error.Conflict("wymiana.profil.duplikat", "Profil o tej nazwie dla tej encji już istnieje.");
        }

        var profil = ProfilWymiany.Utworz(
            new ProfilWymianyId(ids.NewId()), tenantId, request.Dane.Nazwa, request.Dane.Encja, request.Dane.Format, request.Dane.Opcje ?? new OpcjeFormatu(), request.Dane.Mapowanie, time.GetUtcNow());
        if (profil.IsFailure)
        {
            return profil.Error;
        }

        repo.Add(profil.Value);
        return ProfilWymianyDto.Z(profil.Value);
    }
}

[RequiresPermission("wymiana.import")]
[AllowApiKey]
public sealed record ZmienProfilWymiany(Guid Id, ProfilWymianyDane Dane) : ICommand<ProfilWymianyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "profil-wymiany";

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienProfilWymianyValidator : AbstractValidator<ZmienProfilWymiany>
{
    public ZmienProfilWymianyValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new ProfilWymianyDaneValidator());
}

internal sealed class ZmienProfilWymianyHandler(IProfilWymianyRepository repo, RejestrEncjiWymiany encje, RejestrFormatowWymiany formaty, ICurrentPermissions permissions)
    : IRequestHandler<ZmienProfilWymiany, Result<ProfilWymianyDto>>
{
    public async Task<Result<ProfilWymianyDto>> Handle(ZmienProfilWymiany request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new ProfilWymianyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } profil)
        {
            return WymianaSupport.ProfilNieIstnieje;
        }

        if (await ProfileSupport.SprawdzAsync(request.Dane, encje, formaty, permissions, cancellationToken).ConfigureAwait(false) is { } blad)
        {
            return blad;
        }

        var inne = (await repo.ListAsync(null, cancellationToken).ConfigureAwait(false))
            .Any(p => p.Id != profil.Id && p.Encja == request.Dane.Encja.Trim() && string.Equals(p.Nazwa, request.Dane.Nazwa.Trim(), StringComparison.OrdinalIgnoreCase));
        if (inne)
        {
            return Error.Conflict("wymiana.profil.duplikat", "Profil o tej nazwie dla tej encji już istnieje.");
        }

        var wynik = profil.Zmien(request.Dane.Nazwa, request.Dane.Encja, request.Dane.Format, request.Dane.Opcje ?? new OpcjeFormatu(), request.Dane.Mapowanie);
        return wynik.IsFailure ? wynik.Error : ProfilWymianyDto.Z(profil);
    }
}

[RequiresPermission("wymiana.import")]
[AllowApiKey]
public sealed record UsunProfilWymiany(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "profil-wymiany";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunProfilWymianyHandler(IProfilWymianyRepository repo) : IRequestHandler<UsunProfilWymiany, Result>
{
    public async Task<Result> Handle(UsunProfilWymiany request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new ProfilWymianyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } profil)
        {
            return WymianaSupport.ProfilNieIstnieje;
        }

        repo.Remove(profil);
        return Result.Success();
    }
}
