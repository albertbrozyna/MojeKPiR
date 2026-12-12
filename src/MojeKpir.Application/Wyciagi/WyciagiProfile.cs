using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi;

// Profile mapowania CSV: bank = dane (profil per firma), bez kodu.

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record ListaProfiliCsv : IQuery<IReadOnlyList<ProfilCsvDto>>, ITenantScoped;

internal sealed class ListaProfiliCsvHandler(IProfilCsvRepository repo) : IRequestHandler<ListaProfiliCsv, Result<IReadOnlyList<ProfilCsvDto>>>
{
    public async Task<Result<IReadOnlyList<ProfilCsvDto>>> Handle(ListaProfiliCsv request, CancellationToken cancellationToken) =>
        (await repo.ListAsync(cancellationToken).ConfigureAwait(false)).Select(ProfilCsvDto.Z).ToList();
}

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record PobierzProfilCsv(Guid Id) : IQuery<ProfilCsvDto>, ITenantScoped;

internal sealed class PobierzProfilCsvHandler(IProfilCsvRepository repo) : IRequestHandler<PobierzProfilCsv, Result<ProfilCsvDto>>
{
    public async Task<Result<ProfilCsvDto>> Handle(PobierzProfilCsv request, CancellationToken cancellationToken) =>
        await repo.GetAsync(new ProfilCsvId(request.Id), cancellationToken).ConfigureAwait(false) is { } p ? ProfilCsvDto.Z(p) : WyciagiSupport.ProfilNieIstnieje;
}

internal sealed class ProfilCsvDaneValidator : AbstractValidator<ProfilCsvDane>
{
    public ProfilCsvDaneValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(ReguliWyciagow.MaksNazwaProfilu);
        RuleFor(x => x.Mapowanie).NotNull();
    }
}

[RequiresPermission("wyciagi.import")]
public sealed record UtworzProfilCsv(ProfilCsvDane Dane) : ICommand<ProfilCsvDto>, ITenantScoped;

public sealed class UtworzProfilCsvValidator : AbstractValidator<UtworzProfilCsv>
{
    public UtworzProfilCsvValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new ProfilCsvDaneValidator());
}

internal sealed class UtworzProfilCsvHandler(IProfilCsvRepository repo, ITenantContext tenant, IIdGenerator ids, TimeProvider time, IOptions<WyciagiOptions> options)
    : IRequestHandler<UtworzProfilCsv, Result<ProfilCsvDto>>
{
    public async Task<Result<ProfilCsvDto>> Handle(UtworzProfilCsv request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var istniejace = await repo.ListAsync(cancellationToken).ConfigureAwait(false);
        if (istniejace.Count >= options.Value.MaksProfili)
        {
            return Error.BusinessRule("wyciagi.profil.limit", $"Najwyżej {options.Value.MaksProfili} profili CSV.");
        }

        if (istniejace.Any(p => string.Equals(p.Nazwa, request.Dane.Nazwa.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Conflict("wyciagi.profil.duplikat", "Profil o tej nazwie już istnieje.");
        }

        var profil = ProfilCsv.Utworz(new ProfilCsvId(ids.NewId()), tenantId, request.Dane.Nazwa, request.Dane.Mapowanie, time.GetUtcNow());
        if (profil.IsFailure)
        {
            return profil.Error;
        }

        repo.Add(profil.Value);
        return ProfilCsvDto.Z(profil.Value);
    }
}

[RequiresPermission("wyciagi.import")]
public sealed record ZmienProfilCsv(Guid Id, ProfilCsvDane Dane) : ICommand<ProfilCsvDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "profil-csv";

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienProfilCsvValidator : AbstractValidator<ZmienProfilCsv>
{
    public ZmienProfilCsvValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new ProfilCsvDaneValidator());
}

internal sealed class ZmienProfilCsvHandler(IProfilCsvRepository repo) : IRequestHandler<ZmienProfilCsv, Result<ProfilCsvDto>>
{
    public async Task<Result<ProfilCsvDto>> Handle(ZmienProfilCsv request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new ProfilCsvId(request.Id), cancellationToken).ConfigureAwait(false) is not { } profil)
        {
            return WyciagiSupport.ProfilNieIstnieje;
        }

        var inne = (await repo.ListAsync(cancellationToken).ConfigureAwait(false)).Any(p => p.Id != profil.Id && string.Equals(p.Nazwa, request.Dane.Nazwa.Trim(), StringComparison.OrdinalIgnoreCase));
        if (inne)
        {
            return Error.Conflict("wyciagi.profil.duplikat", "Profil o tej nazwie już istnieje.");
        }

        var wynik = profil.Zmien(request.Dane.Nazwa, request.Dane.Mapowanie);
        return wynik.IsFailure ? wynik.Error : ProfilCsvDto.Z(profil);
    }
}

[RequiresPermission("wyciagi.import")]
public sealed record UsunProfilCsv(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "profil-csv";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunProfilCsvHandler(IProfilCsvRepository repo) : IRequestHandler<UsunProfilCsv, Result>
{
    public async Task<Result> Handle(UsunProfilCsv request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new ProfilCsvId(request.Id), cancellationToken).ConfigureAwait(false) is not { } profil)
        {
            return WyciagiSupport.ProfilNieIstnieje;
        }

        repo.Remove(profil);
        return Result.Success();
    }
}
