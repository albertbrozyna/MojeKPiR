using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Backup;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Identity.Sessions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Identity;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyglad;

namespace MojeKpir.Application.Wyglad;

public interface IWygladRepository
{
    Task<WygladUzytkownika?> UzytkownikaAsync(UserId user, CancellationToken cancellationToken);

    Task<WygladFirmy?> FirmyAsync(CancellationToken cancellationToken);

    void Add(WygladUzytkownika wyglad);

    void Add(WygladFirmy wyglad);

    void Remove(WygladUzytkownika wyglad);

    void Remove(WygladFirmy wyglad);
}

/// <summary>Wybór użytkownika (<c>null</c> = nie wybrał), domyślna paleta bieżącej firmy i to, czy użytkownik może ją zmienić.</summary>
public sealed record WygladDto(string? Tryb, string? Paleta, string? PaletaFirmy, bool MozeZmienicFirme);

public sealed record PobierzWyglad : IQuery<WygladDto>;

internal sealed class PobierzWygladHandler(ICurrentUser user, IWygladRepository repo, ICurrentPermissions permissions) : IRequestHandler<PobierzWyglad, Result<WygladDto>>
{
    public async Task<Result<WygladDto>> Handle(PobierzWyglad request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var wlasny = await repo.UzytkownikaAsync(userId, cancellationToken).ConfigureAwait(false);

        // Bez firmy albo członkostwa nie ma czego czytać: palety cudzej firmy nie pokazujemy.
        var uprawnienia = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var firmy = uprawnienia is null ? null : await repo.FirmyAsync(cancellationToken).ConfigureAwait(false);
        return new WygladDto(wlasny?.Tryb, wlasny?.Paleta, firmy?.Paleta, uprawnienia?.Has(UstawWygladFirmy.Uprawnienie) == true);
    }
}

/// <summary>Zapisuje cały wybór użytkownika; puste oba pola kasują go.</summary>
public sealed record UstawWyglad(string? Tryb, string? Paleta) : ICommand;

internal sealed class UstawWygladHandler(ICurrentUser user, IWygladRepository repo, IIdGenerator ids) : IRequestHandler<UstawWyglad, Result>
{
    public async Task<Result> Handle(UstawWyglad request, CancellationToken cancellationToken)
    {
        if (user.UserId is not { } userId)
        {
            return IdentityErrors.NotAuthenticated;
        }

        var obecny = await repo.UzytkownikaAsync(userId, cancellationToken).ConfigureAwait(false);
        if (request is { Tryb: null, Paleta: null })
        {
            if (obecny is not null)
            {
                repo.Remove(obecny);
            }

            return Result.Success();
        }

        if (obecny is not null)
        {
            return obecny.Zmien(request.Tryb, request.Paleta);
        }

        var nowy = WygladUzytkownika.Utworz(new WygladUzytkownikaId(ids.NewId()), userId, request.Tryb, request.Paleta);
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        repo.Add(nowy.Value);
        return Result.Success();
    }
}

/// <summary>Domyślna paleta firmy; <c>null</c> ją usuwa. To samo uprawnienie co układy interfejsu całej firmy.</summary>
[RequiresPermission(Uprawnienie)]
public sealed record UstawWygladFirmy(string? Paleta) : ICommand, ITenantScoped, IAuditSubject
{
    internal const string Uprawnienie = "uklady.firma";

    string IAuditSubject.ResourceType => "wyglad-firmy";

    string IAuditSubject.ResourceId => "firma";
}

internal sealed class UstawWygladFirmyHandler(ITenantContext tenant, IWygladRepository repo, IIdGenerator ids) : IRequestHandler<UstawWygladFirmy, Result>
{
    public async Task<Result> Handle(UstawWygladFirmy request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var obecny = await repo.FirmyAsync(cancellationToken).ConfigureAwait(false);
        if (request.Paleta is null)
        {
            if (obecny is not null)
            {
                repo.Remove(obecny);
            }

            return Result.Success();
        }

        if (obecny is not null)
        {
            return obecny.Zmien(request.Paleta);
        }

        var nowy = WygladFirmy.Utworz(new WygladFirmyId(ids.NewId()), tenantId, request.Paleta);
        if (nowy.IsFailure)
        {
            return nowy.Error;
        }

        repo.Add(nowy.Value);
        return Result.Success();
    }
}

/// <summary>Domyślna paleta firmy; wybór użytkownika (<c>wyglad_uzytkownika</c>) należy do konta i nie przechodzi z kopią firmy.</summary>
internal sealed class WygladBackup : IBackupContributor
{
    public string Module => "wyglad";

    public int ContractVersion => 1;

    public int Order => 31;

    public IReadOnlyList<BackupTable> Tables { get; } = [new("wyglad_firmy")];
}
