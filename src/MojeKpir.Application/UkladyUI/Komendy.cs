using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.UkladyUI;

namespace MojeKpir.Application.UkladyUI;

/// <summary>Wspólna ścieżka walidacji i serializacji treści układu względem katalogu zasobu.</summary>
internal static class UkladKomendy
{
    public static async Task<Result<(IUkladZasob Zasob, string Json)>> PrzygotujAsync(
        UkladZasoby zasoby, PermissionCatalog uprawnienia, ICurrentPermissions permissions, IUkladSerializer serializer, string klucz, UkladModel? model, CancellationToken cancellationToken)
    {
        if (zasoby.Find(klucz) is not { } zasob)
        {
            return Error.Validation("uklady.zasob_nieznany", "Nieznany zasób układu.");
        }

        if ((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Has(zasob.WymaganeUprawnienie) != true)
        {
            return UkladySupport.BrakUprawnieniaZasobu;
        }

        var katalog = await zasob.KatalogAsync(UkladySupport.PelnyKontekst(uprawnienia), cancellationToken).ConfigureAwait(false);
        var wynik = UkladWalidator.Waliduj(model, zasob.Rodzaj, katalog);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var json = UkladJson.ToJson(serializer, model!);
        return json.IsFailure ? json.Error : (zasob, json.Value);
    }

    public static async Task DezaktywujInneAsync(IUkladInterfejsuRepository repo, UkladInterfejsu u, CancellationToken cancellationToken)
    {
        foreach (var inny in await repo.ListZakresAsync(u.UzytkownikId, u.Zasob, cancellationToken).ConfigureAwait(false))
        {
            if (inny.Id != u.Id)
            {
                inny.UstawAktywnosc(false);
            }
        }
    }
}

// ---------- Utworzenie ----------

[RequiresPermission(UkladySupport.UprawnieniePreferencje)]
public sealed record UtworzUklad(string Zasob, string Zakres, string Nazwa, UkladModel Uklad, bool Aktywuj = true) : ICommand<UkladDto>, ITenantScoped;

public sealed class UtworzUkladValidator : AbstractValidator<UtworzUklad>
{
    public UtworzUkladValidator()
    {
        RuleFor(x => x.Zasob).NotEmpty().MaximumLength(ReguliUkladow.MaksKlucz);
        RuleFor(x => x.Zakres).Must(z => z is UkladySupport.ZakresFirma or UkladySupport.ZakresOsobisty).WithMessage("Zakres: firma lub ja.");
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(ReguliUkladow.MaksNazwa);
        RuleFor(x => x.Uklad).NotNull();
    }
}

internal sealed class UtworzUkladHandler(
    IUkladInterfejsuRepository repo, UkladZasoby zasoby, PermissionCatalog uprawnienia, ICurrentPermissions permissions, IUkladSerializer serializer,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UtworzUklad, Result<UkladDto>>
{
    public async Task<Result<UkladDto>> Handle(UtworzUklad request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var wlasciciel = await UkladySupport.WlascicielAsync(request.Zakres, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        var przygotowany = await UkladKomendy.PrzygotujAsync(zasoby, uprawnienia, permissions, serializer, request.Zasob, request.Uklad, cancellationToken).ConfigureAwait(false);
        if (przygotowany.IsFailure)
        {
            return przygotowany.Error;
        }

        var istniejace = await repo.ListZakresAsync(wlasciciel.Value, przygotowany.Value.Zasob.Klucz, cancellationToken).ConfigureAwait(false);
        if (istniejace.Count >= ReguliUkladow.MaksUkladowNaZasob)
        {
            return Error.BusinessRule("uklady.limit", $"Najwyżej {ReguliUkladow.MaksUkladowNaZasob} układów na zasób w jednym zakresie.");
        }

        var teraz = time.GetUtcNow();
        var wynik = UkladInterfejsu.Utworz(
            new UkladInterfejsuId(ids.NewId()), new UkladInterfejsuWersjaId(ids.NewId()), tenantId, wlasciciel.Value, przygotowany.Value.Zasob.Klucz, request.Nazwa,
            przygotowany.Value.Json, request.Uklad.WersjaSchematu, request.Aktywuj, tenant.User?.Value, teraz);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var (uklad, migawka) = wynik.Value;
        if (request.Aktywuj)
        {
            await UkladKomendy.DezaktywujInneAsync(repo, uklad, cancellationToken).ConfigureAwait(false);
        }

        repo.Add(uklad);
        repo.AddWersja(migawka);
        return UkladySupport.Dto(uklad, serializer);
    }
}

// ---------- Zmiana ----------

[RequiresPermission(UkladySupport.UprawnieniePreferencje)]
public sealed record ZmienUklad(Guid Id, string Nazwa, UkladModel Uklad, int OczekiwanaWersja) : ICommand<UkladDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "uklad-interfejsu";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienUkladValidator : AbstractValidator<ZmienUklad>
{
    public ZmienUkladValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(ReguliUkladow.MaksNazwa);
        RuleFor(x => x.Uklad).NotNull();
        RuleFor(x => x.OczekiwanaWersja).GreaterThanOrEqualTo(1);
    }
}

internal sealed class ZmienUkladHandler(
    IUkladInterfejsuRepository repo, UkladZasoby zasoby, PermissionCatalog uprawnienia, ICurrentPermissions permissions, IUkladSerializer serializer,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZmienUklad, Result<UkladDto>>
{
    public async Task<Result<UkladDto>> Handle(ZmienUklad request, CancellationToken cancellationToken)
    {
        var u = await UkladySupport.ZaladujDoZmianyAsync(repo, zasoby, request.Id, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (u.IsFailure)
        {
            return u.Error;
        }

        var przygotowany = await UkladKomendy.PrzygotujAsync(zasoby, uprawnienia, permissions, serializer, u.Value.Zasob, request.Uklad, cancellationToken).ConfigureAwait(false);
        if (przygotowany.IsFailure)
        {
            return przygotowany.Error;
        }

        var migawka = u.Value.Zmien(new UkladInterfejsuWersjaId(ids.NewId()), request.OczekiwanaWersja, request.Nazwa, przygotowany.Value.Json, request.Uklad.WersjaSchematu, tenant.User?.Value, time.GetUtcNow());
        if (migawka.IsFailure)
        {
            return migawka.Error;
        }

        await UkladySupport.DodajDoHistoriiAsync(repo, u.Value, migawka.Value, cancellationToken).ConfigureAwait(false);
        return UkladySupport.Dto(u.Value, serializer);
    }
}

// ---------- Aktywacja / reset ----------

[RequiresPermission(UkladySupport.UprawnieniePreferencje)]
public sealed record AktywujUklad(Guid Id) : ICommand<UkladDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "uklad-interfejsu";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class AktywujUkladHandler(IUkladInterfejsuRepository repo, UkladZasoby zasoby, ICurrentPermissions permissions, IUkladSerializer serializer, ITenantContext tenant)
    : IRequestHandler<AktywujUklad, Result<UkladDto>>
{
    public async Task<Result<UkladDto>> Handle(AktywujUklad request, CancellationToken cancellationToken)
    {
        var u = await UkladySupport.ZaladujDoZmianyAsync(repo, zasoby, request.Id, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (u.IsFailure)
        {
            return u.Error;
        }

        await UkladKomendy.DezaktywujInneAsync(repo, u.Value, cancellationToken).ConfigureAwait(false);
        u.Value.UstawAktywnosc(true);
        return UkladySupport.Dto(u.Value, serializer);
    }
}

/// <summary>„Przywróć domyślny”: dezaktywuje aktywny układ zakresu (historia zostaje); rozwiązywanie wraca do układu firmy lub systemowego.</summary>
[RequiresPermission(UkladySupport.UprawnieniePreferencje)]
public sealed record ZresetujUklad(string Zasob, string Zakres) : ICommand, ITenantScoped;

public sealed class ZresetujUkladValidator : AbstractValidator<ZresetujUklad>
{
    public ZresetujUkladValidator()
    {
        RuleFor(x => x.Zasob).NotEmpty().MaximumLength(ReguliUkladow.MaksKlucz);
        RuleFor(x => x.Zakres).Must(z => z is UkladySupport.ZakresFirma or UkladySupport.ZakresOsobisty).WithMessage("Zakres: firma lub ja.");
    }
}

internal sealed class ZresetujUkladHandler(IUkladInterfejsuRepository repo, UkladZasoby zasoby, ICurrentPermissions permissions, ITenantContext tenant)
    : IRequestHandler<ZresetujUklad, Result>
{
    public async Task<Result> Handle(ZresetujUklad request, CancellationToken cancellationToken)
    {
        if (zasoby.Find(request.Zasob) is not { } zasob)
        {
            return UkladySupport.ZasobNieznany;
        }

        var wlasciciel = await UkladySupport.WlascicielAsync(request.Zakres, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        if ((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Has(zasob.WymaganeUprawnienie) != true)
        {
            return UkladySupport.BrakUprawnieniaZasobu;
        }

        foreach (var u in await repo.ListZakresAsync(wlasciciel.Value, zasob.Klucz, cancellationToken).ConfigureAwait(false))
        {
            u.UstawAktywnosc(false);
        }

        return Result.Success();
    }
}

// ---------- Przywracanie wersji ----------

[RequiresPermission(UkladySupport.UprawnieniePreferencje)]
public sealed record PrzywrocWersjeUkladu(Guid Id, int Numer) : ICommand<UkladDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "uklad-interfejsu";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzywrocWersjeUkladuHandler(
    IUkladInterfejsuRepository repo, UkladZasoby zasoby, PermissionCatalog uprawnienia, ICurrentPermissions permissions, IUkladSerializer serializer,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<PrzywrocWersjeUkladu, Result<UkladDto>>
{
    public async Task<Result<UkladDto>> Handle(PrzywrocWersjeUkladu request, CancellationToken cancellationToken)
    {
        var u = await UkladySupport.ZaladujDoZmianyAsync(repo, zasoby, request.Id, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (u.IsFailure)
        {
            return u.Error;
        }

        var wersje = await repo.ListWersjeAsync(u.Value.Id, cancellationToken).ConfigureAwait(false);
        if (wersje.FirstOrDefault(w => w.Numer == request.Numer) is not { } zrodlo)
        {
            return UkladySupport.WersjaNieIstnieje;
        }

        // Katalog mógł się zmienić od zapisu wersji (usunięte pole własne) — przywracana treść przechodzi tę samą walidację co zapis.
        var przygotowany = await UkladKomendy.PrzygotujAsync(zasoby, uprawnienia, permissions, serializer, u.Value.Zasob, UkladJson.Parse(serializer, zrodlo.Tresc), cancellationToken).ConfigureAwait(false);
        if (przygotowany.IsFailure)
        {
            return Error.BusinessRule("uklady.przywrocenie_niemozliwe", "Wersji nie można przywrócić — odwołuje się do pól, których już nie ma lub których nie można ukryć.");
        }

        var migawka = u.Value.Przywroc(new UkladInterfejsuWersjaId(ids.NewId()), zrodlo, tenant.User?.Value, time.GetUtcNow());
        if (migawka.IsFailure)
        {
            return migawka.Error;
        }

        await UkladySupport.DodajDoHistoriiAsync(repo, u.Value, migawka.Value, cancellationToken).ConfigureAwait(false);
        return UkladySupport.Dto(u.Value, serializer);
    }
}

// ---------- Usunięcie ----------

[RequiresPermission(UkladySupport.UprawnieniePreferencje)]
public sealed record UsunUklad(Guid Id) : ICommand, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "uklad-interfejsu";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunUkladHandler(IUkladInterfejsuRepository repo, UkladZasoby zasoby, ICurrentPermissions permissions, ITenantContext tenant)
    : IRequestHandler<UsunUklad, Result>
{
    public async Task<Result> Handle(UsunUklad request, CancellationToken cancellationToken)
    {
        var u = await UkladySupport.ZaladujDoZmianyAsync(repo, zasoby, request.Id, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (u.IsFailure)
        {
            return u.Error;
        }

        u.Value.OznaczUsuniety();
        repo.RemoveWersje(await repo.ListWersjeAsync(u.Value.Id, cancellationToken).ConfigureAwait(false));
        repo.Remove(u.Value);
        return Result.Success();
    }
}

// ---------- Udostępnienie (użytkownik → firma) ----------

/// <summary>Kopiuje układ osobisty jako nowy układ firmy (wymaga <c>uklady.firma</c>); układ osobisty zostaje bez zmian.</summary>
[RequiresPermission(UkladySupport.UprawnieniePreferencje)]
public sealed record UdostepnijUkladFirmie(Guid Id, bool Aktywuj = true) : ICommand<UkladDto>, ITenantScoped, Security.IAuditSubject
{
    string Security.IAuditSubject.ResourceType => "uklad-interfejsu";

    string Security.IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UdostepnijUkladFirmieHandler(
    IUkladInterfejsuRepository repo, UkladZasoby zasoby, PermissionCatalog uprawnienia, ICurrentPermissions permissions, IUkladSerializer serializer,
    ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UdostepnijUkladFirmie, Result<UkladDto>>
{
    public async Task<Result<UkladDto>> Handle(UdostepnijUkladFirmie request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var wlasciciel = await UkladySupport.WlascicielAsync(UkladySupport.ZakresFirma, permissions, tenant, cancellationToken).ConfigureAwait(false);
        if (wlasciciel.IsFailure)
        {
            return wlasciciel.Error;
        }

        var zrodlo = await UkladySupport.ZaladujDoOdczytuAsync(repo, request.Id, tenant, cancellationToken).ConfigureAwait(false);
        if (zrodlo.IsFailure)
        {
            return zrodlo.Error;
        }

        var przygotowany = await UkladKomendy.PrzygotujAsync(zasoby, uprawnienia, permissions, serializer, zrodlo.Value.Zasob, UkladJson.Parse(serializer, zrodlo.Value.Tresc), cancellationToken).ConfigureAwait(false);
        if (przygotowany.IsFailure)
        {
            return przygotowany.Error;
        }

        if ((await repo.ListZakresAsync(null, zrodlo.Value.Zasob, cancellationToken).ConfigureAwait(false)).Count >= ReguliUkladow.MaksUkladowNaZasob)
        {
            return Error.BusinessRule("uklady.limit", $"Najwyżej {ReguliUkladow.MaksUkladowNaZasob} układów na zasób w jednym zakresie.");
        }

        var wynik = UkladInterfejsu.Utworz(
            new UkladInterfejsuId(ids.NewId()), new UkladInterfejsuWersjaId(ids.NewId()), tenantId, null, zrodlo.Value.Zasob, zrodlo.Value.Nazwa,
            przygotowany.Value.Json, zrodlo.Value.WersjaSchematu, request.Aktywuj, tenant.User?.Value, time.GetUtcNow());
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var (uklad, migawka) = wynik.Value;
        if (request.Aktywuj)
        {
            await UkladKomendy.DezaktywujInneAsync(repo, uklad, cancellationToken).ConfigureAwait(false);
        }

        repo.Add(uklad);
        repo.AddWersja(migawka);
        return UkladySupport.Dto(uklad, serializer);
    }
}
