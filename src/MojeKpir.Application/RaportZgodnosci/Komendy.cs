using System.Globalization;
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
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.RaportZgodnosci;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.RaportZgodnosci;

/// <summary>Opis zlecenia pakietu zgodności (bez pliku, klucza podpisu i kodów wewnętrznych).</summary>
public sealed record RaportZgodnosciOdpowiedz(
    Guid Id, DateOnly Od, DateOnly Do, IReadOnlyList<string> Sekcje, string Status, string? Blad, bool Kompletny, string? NazwaPliku, long? Rozmiar, string? Sha256,
    string? ManifestSha256, string? HashGlowyAudytu, bool? LancuchAudytuPoprawny, int? LiczbaPlikow, DateTimeOffset UtworzonoO, DateTimeOffset? ZakonczonoO, DateTimeOffset? WygasaO)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => "raport-zgodnosci";

    string IAuditSubject.ResourceId => Id.ToString();

    public static RaportZgodnosciOdpowiedz Z(ZlecenieRaportuZgodnosci z) => new(
        z.Id.Value, z.DataOd, z.DataDo, z.Sekcje, z.Status.ToString(), z.Blad, z.Kompletny, z.NazwaPliku, z.Rozmiar, z.Sha256, z.ManifestSha256, z.HashGlowyAudytu,
        z.Status == StatusRaportuZgodnosci.Gotowy ? z.LancuchAudytuPoprawny : null, z.Status == StatusRaportuZgodnosci.Gotowy ? z.LiczbaPlikow : null, z.UtworzonoO, z.ZakonczonoO, z.WygasaO);
}

public sealed record SekcjaRaportuZgodnosciDto(string Kod, string Nazwa, string? WymaganeUprawnienie, bool Dostepna);

public sealed record ProblemWeryfikacjiDto(string Kod, string? Szczegol);

public sealed record WeryfikacjaRaportuZgodnosciOdpowiedz(
    bool Poprawny, bool PodpisPoprawny, int SprawdzonoPlikow, Guid? RaportId, IReadOnlyList<ProblemWeryfikacjiDto> Problemy)
{
    internal static WeryfikacjaRaportuZgodnosciOdpowiedz Z(WynikWeryfikacjiPakietu w, Guid? raportId) => new(
        w.Ok, w.PodpisPoprawny, w.SprawdzonoPlikow, raportId,
        [.. w.Problemy.Select(p => p.IndexOf(':', StringComparison.Ordinal) is var i and > 0 ? new ProblemWeryfikacjiDto(p[..i], p[(i + 1)..]) : new ProblemWeryfikacjiDto(p, null))]);
}

/// <summary>Plik pakietu do pobrania (bufor w pamięci — rozmiar ograniczony <see cref="RaportZgodnosciOptions.MaksRozmiarBajtow"/>).</summary>
public sealed record PlikRaportuZgodnosciDto(string Nazwa, byte[] Tresc, string Sha256);

internal static class RaportZgodnosciSupport
{
    public const string PurposeKlucz = "raport-zgodnosci-klucz";

    public const string Generuj = "raport-zgodnosci.generuj";

    public const string Przegladaj = "raport-zgodnosci.przegladaj";

    public static EncryptionContext KluczContext(Domain.SharedKernel.Primitives.TenantId tenant, Guid id) => new(tenant, PurposeKlucz, id.ToString());

    public static Error NieIstnieje => Error.NotFound("raport_zgodnosci.nie_istnieje", "Raport zgodności nie istnieje.");

    public static Error Niegotowy => Error.BusinessRule("raport_zgodnosci.niegotowy", "Raport zgodności nie jest gotowy (albo zakończył się błędem lub wygasł).");
}

// ---------- Katalog sekcji ----------

[RequiresPermission(RaportZgodnosciSupport.Przegladaj)]
public sealed record SekcjeRaportuZgodnosci : IQuery<IReadOnlyList<SekcjaRaportuZgodnosciDto>>, ITenantScoped;

internal sealed class SekcjeRaportuZgodnosciHandler(RejestrSekcjiZgodnosci rejestr, ICurrentPermissions permissions, ITranslator translator)
    : IRequestHandler<SekcjeRaportuZgodnosci, Result<IReadOnlyList<SekcjaRaportuZgodnosciDto>>>
{
    public async Task<Result<IReadOnlyList<SekcjaRaportuZgodnosciDto>>> Handle(SekcjeRaportuZgodnosci request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var dostepne = efektywne is null ? [] : rejestr.Available(efektywne.Has);
        return Result<IReadOnlyList<SekcjaRaportuZgodnosciDto>>.Success(
            [.. rejestr.All.Select(s => new SekcjaRaportuZgodnosciDto(s.Code, translator.T(s.LabelKey), s.RequiredPermission, dostepne.Contains(s)))]);
    }
}

// ---------- Zlecenie ----------

/// <summary>
/// Zleca wygenerowanie pakietu dowodowego dla kontroli za okres (zadanie w tle). Wymaga świeżego silnego uwierzytelnienia. Pakiet obejmuje wyłącznie sekcje, do których
/// zlecający ma uprawnienia (brak <c>Sekcje</c> = wszystkie dostępne); wskazanie sekcji niedostępnej jest błędem.
/// </summary>
[RequiresPermission(RaportZgodnosciSupport.Generuj)]
[RequiresStepUp]
public sealed record ZlecRaportZgodnosci(DateOnly Od, DateOnly Do, IReadOnlyList<string>? Sekcje) : ICommand<RaportZgodnosciOdpowiedz>, ITenantScoped, IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class ZlecRaportZgodnosciValidator : AbstractValidator<ZlecRaportZgodnosci>
{
    public ZlecRaportZgodnosciValidator()
    {
        RuleFor(x => x.Do).GreaterThanOrEqualTo(x => x.Od).WithMessage("Data końcowa nie może być wcześniejsza niż początkowa.");
        RuleFor(x => x.Sekcje).Must(s => s is null || (s.Count is > 0 and <= ReguliRaportuZgodnosci.MaksSekcji)).WithMessage("Lista sekcji jest pusta albo zbyt długa.");
        RuleForEach(x => x.Sekcje).Must(k => ReguliRaportuZgodnosci.KodSekcji.IsMatch(k)).WithMessage("Niepoprawny kod sekcji.");
    }
}

internal sealed class ZlecRaportZgodnosciHandler(
    IRaportZgodnosciRepository repo, RejestrSekcjiZgodnosci rejestr, ICurrentPermissions permissions, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time,
    IOptions<RaportZgodnosciOptions> options) : IRequestHandler<ZlecRaportZgodnosci, Result<RaportZgodnosciOdpowiedz>>
{
    public async Task<Result<RaportZgodnosciOdpowiedz>> Handle(ZlecRaportZgodnosci request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var o = options.Value;
        if (request.Do >= request.Od.AddYears(o.MaksLatOkresu))
        {
            return Error.Validation(
                "raport_zgodnosci.okres_za_dlugi", $"Okres raportu nie może przekraczać {o.MaksLatOkresu} lat.", new Dictionary<string, string[]> { ["do"] = [$"max {o.MaksLatOkresu.ToString(CultureInfo.InvariantCulture)}"] });
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        if (efektywne is null)
        {
            return Error.Forbidden("tenancy.brak_uprawnien", "Brak uprawnień.");
        }

        var dostepne = rejestr.Available(efektywne.Has).Select(s => s.Code).ToList();
        var wybrane = request.Sekcje is { Count: > 0 } zadane ? [.. zadane] : dostepne;
        var niedostepne = wybrane.Where(k => !dostepne.Contains(k)).ToList();
        if (niedostepne.Count > 0)
        {
            return Error.Validation(
                "raport_zgodnosci.sekcja_niedostepna", "Wskazana sekcja nie istnieje albo brakuje uprawnień do niej.", new Dictionary<string, string[]> { ["sekcje"] = [.. niedostepne] });
        }

        if (wybrane.Count == 0)
        {
            return Error.Validation("raport_zgodnosci.brak_sekcji", "Brak sekcji dostępnych dla bieżących uprawnień.");
        }

        if (await repo.CountActiveAsync(cancellationToken).ConfigureAwait(false) >= o.MaksAktywnychZlecen)
        {
            return Error.BusinessRule("raport_zgodnosci.limit_zlecen", "Poczekaj na zakończenie poprzednich zleceń raportu zgodności.");
        }

        var uporzadkowane = rejestr.All.Where(s => wybrane.Contains(s.Code)).Select(s => s.Code).ToList();
        var utworzone = ZlecenieRaportuZgodnosci.Utworz(new ZlecenieRaportuZgodnosciId(ids.NewId()), tenantId, request.Od, request.Do, uporzadkowane, user.UserId?.Value, time.GetUtcNow());
        if (utworzone.IsFailure)
        {
            return utworzone.Error;
        }

        repo.Add(utworzone.Value);
        return RaportZgodnosciOdpowiedz.Z(utworzone.Value);
    }
}

// ---------- Odczyt ----------

[RequiresPermission(RaportZgodnosciSupport.Przegladaj)]
public sealed record ListaRaportowZgodnosci(int? Limit) : IQuery<IReadOnlyList<RaportZgodnosciOdpowiedz>>, ITenantScoped;

internal sealed class ListaRaportowZgodnosciHandler(IRaportZgodnosciRepository repo) : IRequestHandler<ListaRaportowZgodnosci, Result<IReadOnlyList<RaportZgodnosciOdpowiedz>>>
{
    public async Task<Result<IReadOnlyList<RaportZgodnosciOdpowiedz>>> Handle(ListaRaportowZgodnosci request, CancellationToken cancellationToken) =>
        Result<IReadOnlyList<RaportZgodnosciOdpowiedz>>.Success(await repo.ListAsync(Math.Clamp(request.Limit ?? 50, 1, 200), cancellationToken).ConfigureAwait(false));
}

[RequiresPermission(RaportZgodnosciSupport.Przegladaj)]
public sealed record PobierzRaportZgodnosci(Guid Id) : IQuery<RaportZgodnosciOdpowiedz>, ITenantScoped;

internal sealed class PobierzRaportZgodnosciHandler(IRaportZgodnosciRepository repo) : IRequestHandler<PobierzRaportZgodnosci, Result<RaportZgodnosciOdpowiedz>>
{
    public async Task<Result<RaportZgodnosciOdpowiedz>> Handle(PobierzRaportZgodnosci request, CancellationToken cancellationToken) =>
        await repo.GetSummaryAsync(new ZlecenieRaportuZgodnosciId(request.Id), cancellationToken).ConfigureAwait(false) is { } r ? r : RaportZgodnosciSupport.NieIstnieje;
}

/// <summary>Pobranie pakietu: step-up i wpis w audycie (to kompletna dokumentacja firmy).</summary>
[RequiresPermission(RaportZgodnosciSupport.Generuj)]
[RequiresStepUp]
public sealed record PobierzPlikRaportuZgodnosci(Guid Id) : ICommand<PlikRaportuZgodnosciDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "raport-zgodnosci";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PobierzPlikRaportuZgodnosciHandler(IRaportZgodnosciRepository repo) : IRequestHandler<PobierzPlikRaportuZgodnosci, Result<PlikRaportuZgodnosciDto>>
{
    public async Task<Result<PlikRaportuZgodnosciDto>> Handle(PobierzPlikRaportuZgodnosci request, CancellationToken cancellationToken)
    {
        if (await repo.GetAsync(new ZlecenieRaportuZgodnosciId(request.Id), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return RaportZgodnosciSupport.NieIstnieje;
        }

        return z is { Status: StatusRaportuZgodnosci.Gotowy, Tresc: { } tresc }
            ? new PlikRaportuZgodnosciDto(z.NazwaPliku ?? $"raport-zgodnosci-{z.Id.Value:N}.zip", tresc, z.Sha256 ?? string.Empty)
            : RaportZgodnosciSupport.Niegotowy;
    }
}

// ---------- Weryfikacja ----------

/// <summary>Weryfikuje zapisany pakiet: podpis HMAC manifestu i SHA-256 każdego pliku (wykrywa każdą zmianę treści).</summary>
[RequiresPermission(RaportZgodnosciSupport.Przegladaj)]
public sealed record WeryfikujRaportZgodnosci(Guid Id) : IQuery<WeryfikacjaRaportuZgodnosciOdpowiedz>, ITenantScoped;

internal sealed class WeryfikujRaportZgodnosciHandler(
    IRaportZgodnosciRepository repo, IFieldEncryptor encryptor, ITenantContext tenant, IRaportZgodnosciJson json, IOptions<RaportZgodnosciOptions> options)
    : IRequestHandler<WeryfikujRaportZgodnosci, Result<WeryfikacjaRaportuZgodnosciOdpowiedz>>
{
    public async Task<Result<WeryfikacjaRaportuZgodnosciOdpowiedz>> Handle(WeryfikujRaportZgodnosci request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        if (await repo.GetAsync(new ZlecenieRaportuZgodnosciId(request.Id), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return RaportZgodnosciSupport.NieIstnieje;
        }

        if (z is not { Status: StatusRaportuZgodnosci.Gotowy, Tresc: { } tresc, KluczPodpisuZaszyfrowany: { } klucz })
        {
            return RaportZgodnosciSupport.Niegotowy;
        }

        var key = Convert.FromBase64String(await encryptor.DecryptAsync(klucz, RaportZgodnosciSupport.KluczContext(tenantId, request.Id), cancellationToken).ConfigureAwait(false));
        return WeryfikacjaRaportuZgodnosciOdpowiedz.Z(WeryfikatorPakietuZgodnosci.Verify(tresc, key, json, options.Value.MaksRozmiarBajtow * 2), z.Id.Value);
    }
}

/// <summary>
/// Weryfikuje przesłany plik pakietu (np. kopię przekazaną kontrolerowi): identyfikator raportu pochodzi z manifestu, klucz podpisu z zapisu w tej firmie —
/// pakiet innej firmy (albo niewygenerowany tu) nie przejdzie weryfikacji.
/// </summary>
[RequiresPermission(RaportZgodnosciSupport.Przegladaj)]
public sealed record WeryfikujPlikRaportuZgodnosci(byte[]? Plik) : IQuery<WeryfikacjaRaportuZgodnosciOdpowiedz>, ITenantScoped;

public sealed class WeryfikujPlikRaportuZgodnosciValidator : AbstractValidator<WeryfikujPlikRaportuZgodnosci>
{
    public WeryfikujPlikRaportuZgodnosciValidator() => RuleFor(x => x.Plik).NotNull().NotEmpty().WithMessage("Brak pliku pakietu w żądaniu.");
}

internal sealed class WeryfikujPlikRaportuZgodnosciHandler(
    IRaportZgodnosciRepository repo, IFieldEncryptor encryptor, ITenantContext tenant, IRaportZgodnosciJson json, IOptions<RaportZgodnosciOptions> options)
    : IRequestHandler<WeryfikujPlikRaportuZgodnosci, Result<WeryfikacjaRaportuZgodnosciOdpowiedz>>
{
    public async Task<Result<WeryfikacjaRaportuZgodnosciOdpowiedz>> Handle(WeryfikujPlikRaportuZgodnosci request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var plik = request.Plik!;
        var manifest = WeryfikatorPakietuZgodnosci.ReadManifest(plik, json);
        if (manifest is null || manifest.TenantId != tenantId.Value)
        {
            return Error.Validation("raport_zgodnosci.nieznany_pakiet", "Plik nie jest pakietem raportu zgodności tej firmy.");
        }

        if (await repo.GetAsync(new ZlecenieRaportuZgodnosciId(manifest.RaportId), cancellationToken).ConfigureAwait(false) is not { KluczPodpisuZaszyfrowany: { } klucz })
        {
            return Error.Validation("raport_zgodnosci.nieznany_pakiet", "Plik nie jest pakietem raportu zgodności tej firmy.");
        }

        var key = Convert.FromBase64String(await encryptor.DecryptAsync(klucz, RaportZgodnosciSupport.KluczContext(tenantId, manifest.RaportId), cancellationToken).ConfigureAwait(false));
        return WeryfikacjaRaportuZgodnosciOdpowiedz.Z(WeryfikatorPakietuZgodnosci.Verify(plik, key, json, options.Value.MaksRozmiarBajtow * 2), manifest.RaportId);
    }
}
