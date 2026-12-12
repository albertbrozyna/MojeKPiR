using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Idempotency;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Backup;

/// <summary>Opis kopii zapasowej zwracany klientom (bez hasła, klucza i lokalizacji w magazynie).</summary>
public sealed record KopiaZapasowaOdpowiedz(
    Guid Id, string Status, string TrybKlucza, DateTimeOffset UtworzonoO, long? Rozmiar, string? Sha256, string? ManifestSha256, DateTimeOffset? WygasaO,
    DateTimeOffset? PobranoO, string? Blad, DateTimeOffset? ZakonczonoO, IReadOnlyDictionary<string, long>? Wiersze) : IAuditSubject
{
    string IAuditSubject.ResourceType => "kopia-zapasowa";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static KopiaZapasowaOdpowiedz Z(KopiaZapasowaDto k) =>
        new(k.Id, k.Status, k.TrybKlucza, k.UtworzonoO, k.Rozmiar, k.Sha256, k.ManifestSha256, k.WygasaO, k.PobranoO, k.Blad, k.ZakonczonoO, k.Wiersze);
}

public sealed record PrzywrocenieOdpowiedz(
    Guid Id, string Status, DateTimeOffset UtworzonoO, Guid? ZrodloTenantId, string? ManifestSha256, string? Blad, DateTimeOffset? ZakonczonoO,
    IReadOnlyDictionary<string, long>? Wiersze, bool? LancuchAudytuZweryfikowany, long? WpisowAudytu) : IAuditSubject
{
    string IAuditSubject.ResourceType => "przywrocenie";

    string IAuditSubject.ResourceId => Id.ToString();

    internal static PrzywrocenieOdpowiedz Z(OperacjaPrzywrocenia o) =>
        new(o.Id, o.Status, o.UtworzonoO, o.ZrodloTenantId, o.ManifestSha256, o.Blad, o.ZakonczonoO, o.Wiersze, o.LancuchAudytuZweryfikowany, o.WpisowAudytu);
}

/// <summary>Plik kopii do pobrania: strumień zaszyfrowanego archiwum; wywołujący zwalnia strumień.</summary>
public sealed record PlikKopiiDto(Stream Tresc, string Nazwa, long Rozmiar, string Sha256);

internal static class BackupSupport
{
    public const int MinHaslo = 12;
    public const int MaxHaslo = 256;
    public const string PurposeHaslo = "backup-haslo";

    public static EncryptionContext HasloContext(Domain.SharedKernel.Primitives.TenantId tenant, Guid id) => new(tenant, PurposeHaslo, id.ToString());
}

// ---------- Tworzenie kopii ----------

/// <summary>
/// Zleca utworzenie kopii zapasowej całego tenanta (zadanie asynchroniczne). Bez hasła klucz archiwum jest owijany DEK tenanta
/// (odczyt możliwy tylko na tej instancji); z hasłem — klucz z KDF hasła (przenośna kopia).
/// </summary>
[RequiresPermission("backup.utworz")]
[RequiresStepUp]
public sealed record UtworzKopieZapasowa(string? Haslo) : ICommand<KopiaZapasowaOdpowiedz>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class UtworzKopieZapasowaValidator : AbstractValidator<UtworzKopieZapasowa>
{
    public UtworzKopieZapasowaValidator() =>
        RuleFor(x => x.Haslo).MinimumLength(BackupSupport.MinHaslo).MaximumLength(BackupSupport.MaxHaslo).When(x => x.Haslo is not null)
            .WithMessage($"Hasło archiwum musi mieć od {BackupSupport.MinHaslo} do {BackupSupport.MaxHaslo} znaków.");
}

internal sealed class UtworzKopieZapasowaHandler(
    IBackupStore store, IFieldEncryptor encryptor, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time, IOptions<BackupOptions> options)
    : IRequestHandler<UtworzKopieZapasowa, Result<KopiaZapasowaOdpowiedz>>
{
    public async Task<Result<KopiaZapasowaOdpowiedz>> Handle(UtworzKopieZapasowa request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await store.CountActiveBackupsAsync(cancellationToken).ConfigureAwait(false) >= options.Value.MaksAktywnychKopii)
        {
            return BackupErrors.LimitKopii;
        }

        var id = ids.NewId();
        var haslo = request.Haslo is null ? null : await encryptor.EncryptAsync(request.Haslo, BackupSupport.HasloContext(tenantId, id), cancellationToken).ConfigureAwait(false);
        var tryb = request.Haslo is null ? TrybKlucza.KluczTenanta : TrybKlucza.Haslo;
        var now = time.GetUtcNow();
        await store.AddBackupAsync(new NowaKopia(id, tryb, haslo, user.UserId?.Value, now), cancellationToken).ConfigureAwait(false);
        return new KopiaZapasowaOdpowiedz(id, StatusKopii.Oczekuje, tryb, now, null, null, null, null, null, null, null, null);
    }
}

// ---------- Odczyt ----------

[RequiresPermission("backup.odczyt")]
public sealed record ListaKopiiZapasowych(int? Limit) : IQuery<IReadOnlyList<KopiaZapasowaOdpowiedz>>, ITenantScoped;

internal sealed class ListaKopiiZapasowychHandler(IBackupStore store) : IRequestHandler<ListaKopiiZapasowych, Result<IReadOnlyList<KopiaZapasowaOdpowiedz>>>
{
    public async Task<Result<IReadOnlyList<KopiaZapasowaOdpowiedz>>> Handle(ListaKopiiZapasowych request, CancellationToken cancellationToken)
    {
        var lista = await store.ListBackupsAsync(Math.Clamp(request.Limit ?? 50, 1, 200), cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<KopiaZapasowaOdpowiedz>>.Success([.. lista.Select(KopiaZapasowaOdpowiedz.Z)]);
    }
}

[RequiresPermission("backup.odczyt")]
public sealed record PobierzKopieZapasowa(Guid Id) : IQuery<KopiaZapasowaOdpowiedz>, ITenantScoped;

internal sealed class PobierzKopieZapasowaHandler(IBackupStore store) : IRequestHandler<PobierzKopieZapasowa, Result<KopiaZapasowaOdpowiedz>>
{
    public async Task<Result<KopiaZapasowaOdpowiedz>> Handle(PobierzKopieZapasowa request, CancellationToken cancellationToken) =>
        await store.GetBackupAsync(request.Id, cancellationToken).ConfigureAwait(false) is { } kopia ? KopiaZapasowaOdpowiedz.Z(kopia) : BackupErrors.NieIstnieje;
}

/// <summary>Pobranie pliku kopii: step-up, pobranie jednorazowe (domyślnie), krótka ważność, zapis w audycie.</summary>
[RequiresPermission("backup.utworz")]
[RequiresStepUp]
public sealed record PobierzPlikKopii(Guid Id) : ICommand<PlikKopiiDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "kopia-zapasowa";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PobierzPlikKopiiHandler(
    IBackupStore store, IBackupSink sink, ITenantContext tenant, TimeProvider time, IOptions<BackupOptions> options)
    : IRequestHandler<PobierzPlikKopii, Result<PlikKopiiDto>>
{
    public async Task<Result<PlikKopiiDto>> Handle(PobierzPlikKopii request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var kopia = await store.GetBackupAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (kopia is null)
        {
            return BackupErrors.NieIstnieje;
        }

        var now = time.GetUtcNow();
        if (kopia.Status != StatusKopii.Gotowy || kopia.WygasaO is { } wygasa && wygasa <= now)
        {
            return BackupErrors.NiegotowaDoPobrania;
        }

        if (!await store.MarkDownloadedAsync(request.Id, options.Value.JednorazowePobranie, now, cancellationToken).ConfigureAwait(false))
        {
            return BackupErrors.JuzPobrana;
        }

        var strumien = await sink.OpenReadAsync(tenantId, "backup", request.Id, cancellationToken).ConfigureAwait(false);
        if (strumien is null)
        {
            return Error.Failure("backup.brak_pliku_w_magazynie", "Plik kopii jest niedostępny w magazynie.");
        }

        return new PlikKopiiDto(strumien, $"kopia-{request.Id:N}.mkbk", kopia.Rozmiar ?? 0, kopia.Sha256 ?? string.Empty);
    }
}

// ---------- Restore ----------

/// <summary>
/// Zleca przywrócenie archiwum do bieżącej (pustej) firmy: wszystkie identyfikatory są nadawane na nowo, a <c>tenant_id</c> pochodzi z kontekstu.
/// <c>Archiwum</c> to strumień z żądania (zwalnia go wywołujący).
/// </summary>
[RequiresPermission("backup.przywroc")]
[RequiresStepUp]
public sealed record PrzywrocKopieZapasowa(string? Haslo, Stream? Archiwum) : ICommand<PrzywrocenieOdpowiedz>, ITenantScoped;

public sealed class PrzywrocKopieZapasowaValidator : AbstractValidator<PrzywrocKopieZapasowa>
{
    public PrzywrocKopieZapasowaValidator()
    {
        RuleFor(x => x.Haslo).MaximumLength(BackupSupport.MaxHaslo).When(x => x.Haslo is not null);
        RuleFor(x => x.Archiwum).NotNull().WithMessage("Brak pliku archiwum w żądaniu.");
    }
}

internal sealed class PrzywrocKopieZapasowaHandler(
    IBackupStore store, IBackupSink sink, IFieldEncryptor encryptor, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time, IOptions<BackupOptions> options)
    : IRequestHandler<PrzywrocKopieZapasowa, Result<PrzywrocenieOdpowiedz>>
{
    public async Task<Result<PrzywrocenieOdpowiedz>> Handle(PrzywrocKopieZapasowa request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (user.UserId is null)
        {
            return Error.Unauthorized("auth.unauthenticated", "Wymagane uwierzytelnienie.");
        }

        if (await store.AnyRestoreInProgressAsync(cancellationToken).ConfigureAwait(false))
        {
            return BackupErrors.RestoreWToku;
        }

        var id = ids.NewId();
        try
        {
            await using var ograniczony = new LimitedReadStream(request.Archiwum!, options.Value.MaksRozmiarBajtow);
            await sink.WriteAsync(tenantId, "restore", id, ograniczony, cancellationToken).ConfigureAwait(false);
        }
        catch (BackupLimitException)
        {
            await sink.DeleteAsync(tenantId, "restore", id, CancellationToken.None).ConfigureAwait(false);
            return BackupErrors.ZaDuze;
        }

        var haslo = string.IsNullOrEmpty(request.Haslo) ? null : await encryptor.EncryptAsync(request.Haslo, BackupSupport.HasloContext(tenantId, id), cancellationToken).ConfigureAwait(false);
        var now = time.GetUtcNow();
        await store.AddRestoreAsync(new NowyRestore(id, haslo, user.UserId.Value.Value, now), cancellationToken).ConfigureAwait(false);
        return new PrzywrocenieOdpowiedz(id, StatusKopii.Oczekuje, now, null, null, null, null, null, null, null);
    }
}

[RequiresPermission("backup.przywroc")]
public sealed record PobierzPrzywrocenie(Guid Id) : IQuery<PrzywrocenieOdpowiedz>, ITenantScoped;

internal sealed class PobierzPrzywrocenieHandler(IBackupStore store) : IRequestHandler<PobierzPrzywrocenie, Result<PrzywrocenieOdpowiedz>>
{
    public async Task<Result<PrzywrocenieOdpowiedz>> Handle(PobierzPrzywrocenie request, CancellationToken cancellationToken) =>
        await store.GetRestoreAsync(request.Id, cancellationToken).ConfigureAwait(false) is { } o ? PrzywrocenieOdpowiedz.Z(o) : BackupErrors.RestoreNieIstnieje;
}

internal sealed class BackupPermissionProvider : IPermissionProvider
{
    public string Modul => "Backup";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("backup", "odczyt", "Podgląd listy i stanu kopii zapasowych oraz operacji przywracania", PermissionTags.TylkoWlasciciel),
        new("backup", "utworz", "Tworzenie i pobieranie kopii zapasowej firmy (eksport wszystkich danych)", PermissionTags.TylkoWlasciciel),
        new("backup", "przywroc", "Przywracanie kopii zapasowej do pustej firmy", PermissionTags.TylkoWlasciciel),
        new("rodo", "eksport", "Eksport danych osobowych kontrahenta (RODO art. 15/20)", PermissionTags.TylkoWlasciciel),
        new("rodo", "anonimizuj", "Anonimizacja danych osobowych kontrahenta (RODO)", PermissionTags.TylkoWlasciciel),
        new("usuniecie-firmy", "zarzadzaj", "Zlecanie, anulowanie i podgląd usunięcia firmy", PermissionTags.TylkoWlasciciel),
    ];
}
