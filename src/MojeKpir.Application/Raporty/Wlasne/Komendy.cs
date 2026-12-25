using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Raporty;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SharedKernel.Tlumaczenia;

namespace MojeKpir.Application.Raporty;

/// <summary>Zapisuje nowy raport osobisty (<c>ja</c>) albo firmowy (<c>firma</c>, wymaga <c>raporty.firmowe</c>).</summary>
[RequiresPermission(RaportyWlasneSupport.UprawnienieWlasne)]
public sealed record UtworzRaportWlasny(string Zakres, RaportWlasnyDane Dane) : ICommand<RaportWlasnyDto>, ITenantScoped;

public sealed class RaportWlasnyDaneValidator : AbstractValidator<RaportWlasnyDane>
{
    public RaportWlasnyDaneValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty();
        RuleFor(x => x.Definicja).NotNull();
    }
}

public sealed class UtworzRaportWlasnyValidator : AbstractValidator<UtworzRaportWlasny>
{
    public UtworzRaportWlasnyValidator()
    {
        RuleFor(x => x.Zakres).Must(z => z is ZakresyRaportow.Firma or ZakresyRaportow.Osobisty).WithMessage("Zakres: firma lub ja.");
        RuleFor(x => x.Dane).NotNull().SetValidator(new RaportWlasnyDaneValidator());
    }
}

internal sealed class UtworzRaportWlasnyHandler(IRaportWlasnyRepository repo, RaportyWlasneSupport support, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UtworzRaportWlasny, Result<RaportWlasnyDto>>
{
    public async Task<Result<RaportWlasnyDto>> Handle(UtworzRaportWlasny request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var wlasciciel = await support.WlascicielAsync(request.Zakres, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        var tresc = await support.TrescAsync(request.Dane.Nazwa, request.Dane.Opis, request.Dane.Definicja, cancellationToken).ConfigureAwait(false);
        if (tresc.IsFailure)
        {
            return tresc.Error;
        }

        var nowy = RaportWlasny.Utworz(new RaportWlasnyId(ids.NewId()), new RaportWlasnyWersjaId(ids.NewId()), tenantId, wlasciciel.Value, tresc.Value, support.Uzytkownik, time.GetUtcNow());
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        repo.Add(nowy.Value.Raport, nowy.Value.Migawka);
        return await support.DtoAsync(nowy.Value.Raport, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Zapisuje nową wersję raportu; stara zostaje w historii.</summary>
[RequiresPermission(RaportyWlasneSupport.UprawnienieWlasne)]
public sealed record ZmienRaportWlasny(Guid Id, RaportWlasnyDane Dane, int OczekiwanaWersja) : ICommand<RaportWlasnyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RaportyWlasneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienRaportWlasnyValidator : AbstractValidator<ZmienRaportWlasny>
{
    public ZmienRaportWlasnyValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new RaportWlasnyDaneValidator());
        RuleFor(x => x.OczekiwanaWersja).GreaterThanOrEqualTo(1);
    }
}

internal sealed class ZmienRaportWlasnyHandler(IRaportWlasnyRepository repo, RaportyWlasneSupport support, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZmienRaportWlasny, Result<RaportWlasnyDto>>
{
    public async Task<Result<RaportWlasnyDto>> Handle(ZmienRaportWlasny request, CancellationToken cancellationToken)
    {
        var r = await support.ZaladujAsync(request.Id, doZmiany: true, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        var tresc = await support.TrescAsync(request.Dane.Nazwa, request.Dane.Opis, request.Dane.Definicja, cancellationToken).ConfigureAwait(false);
        if (tresc.IsFailure)
        {
            return tresc.Error;
        }

        var migawka = r.Value.Zmien(new RaportWlasnyWersjaId(ids.NewId()), request.OczekiwanaWersja, tresc.Value, support.Uzytkownik, time.GetUtcNow());
        if (migawka.IsFailure)
        {
            return migawka.Error;
        }

        await repo.AddWersjaAsync(migawka.Value, cancellationToken).ConfigureAwait(false);
        return await support.DtoAsync(r.Value, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Przywraca wersję z historii jako nową; treść przechodzi te same kontrole co zapis.</summary>
[RequiresPermission(RaportyWlasneSupport.UprawnienieWlasne)]
public sealed record PrzywrocWersjeRaportu(Guid Id, int Numer) : ICommand<RaportWlasnyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RaportyWlasneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzywrocWersjeRaportuHandler(IRaportWlasnyRepository repo, RaportyWlasneSupport support, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<PrzywrocWersjeRaportu, Result<RaportWlasnyDto>>
{
    public async Task<Result<RaportWlasnyDto>> Handle(PrzywrocWersjeRaportu request, CancellationToken cancellationToken)
    {
        var r = await support.ZaladujAsync(request.Id, doZmiany: true, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        if ((await repo.WersjeAsync(r.Value.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(w => w.Numer == request.Numer) is not { } wersja)
        {
            return Error.NotFound("raporty.wersja_nie_istnieje", "Wersja raportu nie istnieje.");
        }

        var tresc = await support.TrescAsync(LocalizedText.Parse(wersja.Nazwa).Values, null, support.Definicja(wersja.Definicja), cancellationToken).ConfigureAwait(false);
        if (tresc.IsFailure)
        {
            return tresc.Error;
        }

        var migawka = r.Value.Przywroc(new RaportWlasnyWersjaId(ids.NewId()), wersja, support.Uzytkownik, time.GetUtcNow());
        if (migawka.IsFailure)
        {
            return migawka.Error;
        }

        await repo.AddWersjaAsync(migawka.Value, cancellationToken).ConfigureAwait(false);
        return await support.DtoAsync(r.Value, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Kopiuje raport osobisty jako firmowy; osobisty zostaje bez zmian.</summary>
[RequiresPermission(RaportyWlasneSupport.UprawnienieFirmowe)]
public sealed record UdostepnijRaportFirmie(Guid Id) : ICommand<RaportWlasnyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RaportyWlasneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UdostepnijRaportFirmieHandler(RaportyWlasneSupport support, IRequestHandler<UtworzRaportWlasny, Result<RaportWlasnyDto>> utworz)
    : IRequestHandler<UdostepnijRaportFirmie, Result<RaportWlasnyDto>>
{
    public async Task<Result<RaportWlasnyDto>> Handle(UdostepnijRaportFirmie request, CancellationToken cancellationToken)
    {
        var r = await support.ZaladujAsync(request.Id, doZmiany: false, cancellationToken).ConfigureAwait(false);
        return r.IsFailure
            ? r.Error
            : await utworz.Handle(
                new UtworzRaportWlasny(
                    ZakresyRaportow.Firma, new RaportWlasnyDane(LocalizedText.Parse(r.Value.Nazwa).Values, LocalizedText.Parse(r.Value.Opis).Values, support.Definicja(r.Value.Definicja))),
                cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Usuwa raport z historią.</summary>
[RequiresPermission(RaportyWlasneSupport.UprawnienieWlasne)]
public sealed record UsunRaportWlasny(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => RaportyWlasneSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunRaportWlasnyHandler(IRaportWlasnyRepository repo, RaportyWlasneSupport support) : IRequestHandler<UsunRaportWlasny, Result>
{
    public async Task<Result> Handle(UsunRaportWlasny request, CancellationToken cancellationToken)
    {
        var r = await support.ZaladujAsync(request.Id, doZmiany: true, cancellationToken).ConfigureAwait(false);
        if (r.IsFailure)
        {
            return r.Error;
        }

        await repo.RemoveAsync(r.Value, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
