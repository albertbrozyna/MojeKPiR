using FluentValidation;
using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Opis certyfikatu Offline. Samego certyfikatu ani klucza API nie zwraca nigdy.</summary>
public sealed record CertyfikatOfflineDto(string NumerSeryjny, string? Podmiot, string Odcisk, DateTimeOffset? WazneOd, DateTimeOffset? WazneDo, bool Wazny);

public sealed record KomunikatKsefDto(
    Guid Id, string Rodzaj, DateOnly Od, DateOnly? Do, string Podstawa, bool Trwa, bool Uniewazniony, DateTimeOffset WprowadzonoO, bool MoznaUniewaznic) : IAuditSubject
{
    string IAuditSubject.ResourceType => KsefOfflineSupport.TypKomunikatu;

    string IAuditSubject.ResourceId => Id.ToString();

    internal static KomunikatKsefDto Z(KomunikatKsef k) =>
        new(k.Id.Value, k.Rodzaj.ToString(), k.Od, k.Do, k.Podstawa, k is { Uniewazniony: false, Do: null }, k.Uniewazniony, k.WprowadzonoO, !k.Uniewazniony);
}

/// <summary>
/// Stan trybów offline firmy. <paramref name="Wlaczona"/> — operator programu włączył wysyłkę do KSeF, a więc i dosyłanie; <paramref name="Zdarzenie"/> — trwające zdarzenie
/// o najdalszych skutkach, <c>null</c> — KSeF działa zwyczajnie.
/// </summary>
public sealed record StanOfflineDto(bool Wlaczona, bool Atrapa, string? Srodowisko, CertyfikatOfflineDto? Certyfikat, string? Zdarzenie) : IAuditSubject
{
    string IAuditSubject.ResourceType => KsefOfflineSupport.TypStanu;

    string IAuditSubject.ResourceId => Srodowisko ?? "-";
}

/// <summary>Plik certyfikatu i klucza — Base64.</summary>
public sealed record CertyfikatOfflineDane(
    [property: Wrazliwe] string? Certyfikat, [property: Wrazliwe] string? Klucz = null, [property: Wrazliwe] string? Haslo = null)
{
    public override string ToString() => nameof(CertyfikatOfflineDane);
}

public sealed record KomunikatKsefDane(string? Rodzaj, DateOnly? Od, DateOnly? Do, string? Podstawa);

public sealed record KoniecKomunikatuDane(DateOnly? Do);

internal sealed class StanOffline(IKsefRepository ksef, IKsefOfflineRepository offline, IBusinessCalendar kalendarz, TimeProvider time, IOptions<KsefOptions> options)
{
    public async Task<StanOfflineDto> PobierzAsync(CancellationToken ct)
    {
        var srodowisko = (await ksef.PolaczenieAsync(ct).ConfigureAwait(false))?.Srodowisko;
        var certyfikat = srodowisko is { } s ? await offline.CertyfikatAsync(s, ct).ConfigureAwait(false) : null;
        return await ZbudujAsync(srodowisko, certyfikat, ct).ConfigureAwait(false);
    }

    public async Task<StanOfflineDto> ZbudujAsync(SrodowiskoKsef? srodowisko, CertyfikatOfflineKsef? c, CancellationToken ct)
    {
        var zdarzenie = (await offline.KomunikatyAsync(ct).ConfigureAwait(false)).Where(k => k.Do is null && k.Obejmuje(kalendarz.Today())).MaxBy(k => k.Rodzaj)?.Rodzaj;
        return new StanOfflineDto(
            options.Value.WysylkaWlaczona, options.Value.Atrapa, srodowisko?.ToString(),
            c is null ? null : new CertyfikatOfflineDto(c.NumerSeryjny, c.Opis.Podmiot, c.Opis.Odcisk, c.Opis.WazneOd, c.Opis.WazneDo, c.Wazny(time.GetUtcNow()).IsSuccess), zdarzenie?.ToString());
    }
}

[RequiresPermission("ksef.odczyt")]
public sealed record PobierzStanOffline : IQuery<StanOfflineDto>, ITenantScoped;

internal sealed class PobierzStanOfflineHandler(StanOffline stan) : IRequestHandler<PobierzStanOffline, Result<StanOfflineDto>>
{
    public async Task<Result<StanOfflineDto>> Handle(PobierzStanOffline request, CancellationToken cancellationToken) => await stan.PobierzAsync(cancellationToken).ConfigureAwait(false);
}

// ---------- Certyfikat ----------

[RequiresPermission("ksef.konfiguracja")]
[RequiresStepUp]
public sealed record UstawCertyfikatOffline(CertyfikatOfflineDane Dane) : ICommand<StanOfflineDto>, ITenantScoped;

public sealed class UstawCertyfikatOfflineValidator : AbstractValidator<UstawCertyfikatOffline>
{
    private const int MaksPliku = 65536;

    public UstawCertyfikatOfflineValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Certyfikat).NotEmpty().MaximumLength(MaksPliku).Must(Base64).WithErrorCode("ksef.plik_poswiadczenia").WithMessage("Nie udało się odczytać pliku.")
                .OverridePropertyName("certyfikat");
            RuleFor(x => x.Dane.Klucz).MaximumLength(MaksPliku).Must(Base64).WithErrorCode("ksef.plik_poswiadczenia").WithMessage("Nie udało się odczytać pliku.").OverridePropertyName("klucz");
            RuleFor(x => x.Dane.Haslo).MaximumLength(256).OverridePropertyName("haslo");
        });
    }

    private static bool Base64(string? tekst) => string.IsNullOrEmpty(tekst) || System.Buffers.Text.Base64.IsValid(tekst);
}

internal sealed class UstawCertyfikatOfflineHandler(
    IKsefRepository ksef, IKsefOfflineRepository offline, ISejfCertyfikatuOffline sejf, StanOffline stan, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<UstawCertyfikatOffline, Result<StanOfflineDto>>
{
    public async Task<Result<StanOfflineDto>> Handle(UstawCertyfikatOffline request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        // Certyfikat należy do środowiska, w którym go wydano — bierzemy je z połączenia firmy.
        if (await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false) is not { Srodowisko: var srodowisko })
        {
            return KsefWysylkaSupport.BrakPolaczenia;
        }

        var certyfikat = await offline.CertyfikatAsync(srodowisko, cancellationToken).ConfigureAwait(false);
        var id = certyfikat?.Id ?? new CertyfikatOfflineKsefId(ids.NewId());
        var d = request.Dane;
        var zabezpieczony = await sejf.ZabezpieczAsync(
            new DaneCertyfikatuOffline(Convert.FromBase64String(d.Certyfikat!), string.IsNullOrEmpty(d.Klucz) ? null : Convert.FromBase64String(d.Klucz), d.Haslo), tenantId, id, cancellationToken)
            .ConfigureAwait(false);
        if (zabezpieczony.IsFailure)
        {
            return zabezpieczony.Error;
        }

        if (certyfikat is null)
        {
            certyfikat = CertyfikatOfflineKsef.Utworz(id, tenantId, srodowisko);
            offline.Add(certyfikat);
        }

        var (numer, szyfrogram, opis) = zabezpieczony.Value;
        var wynik = certyfikat.Ustaw(numer, szyfrogram, opis, time.GetUtcNow());
        return wynik.IsFailure ? wynik.Error : await stan.ZbudujAsync(srodowisko, certyfikat, cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Usuwa certyfikat z programu. Wystawione faktury zachowują KOD II.</summary>
[RequiresPermission("ksef.konfiguracja")]
[RequiresStepUp]
public sealed record UsunCertyfikatOffline : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KsefOfflineSupport.TypStanu;

    string IAuditSubject.ResourceId => "certyfikat";
}

internal sealed class UsunCertyfikatOfflineHandler(IKsefRepository ksef, IKsefOfflineRepository offline) : IRequestHandler<UsunCertyfikatOffline, Result>
{
    public async Task<Result> Handle(UsunCertyfikatOffline request, CancellationToken cancellationToken)
    {
        if (await ksef.PolaczenieAsync(cancellationToken).ConfigureAwait(false) is not { } p
            || await offline.CertyfikatAsync(p.Srodowisko, cancellationToken).ConfigureAwait(false) is not { } certyfikat)
        {
            return KsefOfflineSupport.BrakCertyfikatu;
        }

        offline.Remove(certyfikat);
        return Result.Success();
    }
}

// ---------- Komunikaty (niedostępność, tryb awaryjny, awaria całkowita) ----------

[RequiresPermission("ksef.odczyt")]
public sealed record KomunikatyKsef : IQuery<IReadOnlyList<KomunikatKsefDto>>, ITenantScoped;

internal sealed class KomunikatyKsefHandler(IKsefOfflineRepository offline) : IRequestHandler<KomunikatyKsef, Result<IReadOnlyList<KomunikatKsefDto>>>
{
    public async Task<Result<IReadOnlyList<KomunikatKsefDto>>> Handle(KomunikatyKsef request, CancellationToken cancellationToken) =>
        (await offline.KomunikatyAsync(cancellationToken).ConfigureAwait(false)).Select(KomunikatKsefDto.Z).ToList();
}

[RequiresPermission("ksef.odczyt")]
public sealed record PobierzKomunikatKsef(Guid Id) : IQuery<KomunikatKsefDto>, ITenantScoped;

internal sealed class PobierzKomunikatKsefHandler(IKsefOfflineRepository offline) : IRequestHandler<PobierzKomunikatKsef, Result<KomunikatKsefDto>>
{
    public async Task<Result<KomunikatKsefDto>> Handle(PobierzKomunikatKsef request, CancellationToken cancellationToken) =>
        await offline.KomunikatAsync(new KomunikatKsefId(request.Id), cancellationToken).ConfigureAwait(false) is { } k ? KomunikatKsefDto.Z(k) : KsefOfflineSupport.KomunikatNieIstnieje;
}

/// <summary>
/// Zapisuje komunikat ministerstwa; komunikat o awarii włącza tryb awaryjny firmy. Zmienia podstawę prawną i terminy faktur, dlatego wymaga ponownego potwierdzenia tożsamości.
/// </summary>
[RequiresPermission("ksef.konfiguracja")]
[RequiresStepUp]
public sealed record WprowadzKomunikatKsef(KomunikatKsefDane Dane) : ICommand<KomunikatKsefDto>, ITenantScoped;

public sealed class WprowadzKomunikatKsefValidator : AbstractValidator<WprowadzKomunikatKsef>
{
    public WprowadzKomunikatKsefValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Rodzaj).Must(r => Enum.GetNames<RodzajKomunikatuKsef>().Contains(r)).WithErrorCode("ksef.wybierz_z_listy").WithMessage("Wybierz wartość z listy.").OverridePropertyName("rodzaj");
            RuleFor(x => x.Dane.Od).NotNull().OverridePropertyName("od");
            RuleFor(x => x.Dane.Podstawa).NotEmpty().MaximumLength(KomunikatKsef.MaksPodstawy).OverridePropertyName("podstawa");
        });
    }
}

[RequiresPermission("ksef.konfiguracja")]
[RequiresStepUp]
public sealed record ZakonczKomunikatKsef(Guid Id, KoniecKomunikatuDane Dane) : ICommand<KomunikatKsefDto>, ITenantScoped;

public sealed class ZakonczKomunikatKsefValidator : AbstractValidator<ZakonczKomunikatKsef>
{
    public ZakonczKomunikatKsefValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () => RuleFor(x => x.Dane.Do).NotNull().OverridePropertyName("do"));
    }
}

/// <summary>Cofa komunikat wpisany przez pomyłkę — o ile nie wystawiono na jego podstawie faktur.</summary>
[RequiresPermission("ksef.konfiguracja")]
[RequiresStepUp]
public sealed record UniewaznijKomunikatKsef(Guid Id) : ICommand<KomunikatKsefDto>, ITenantScoped;

internal sealed class KomunikatyKsefKomendyHandler(
    IKsefOfflineRepository offline, PilnowanieOffline pilnowanie, IBusinessCalendar kalendarz, ITenantContext tenant, ICurrentUser user, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<WprowadzKomunikatKsef, Result<KomunikatKsefDto>>, IRequestHandler<ZakonczKomunikatKsef, Result<KomunikatKsefDto>>,
        IRequestHandler<UniewaznijKomunikatKsef, Result<KomunikatKsefDto>>
{
    public async Task<Result<KomunikatKsefDto>> Handle(WprowadzKomunikatKsef request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var k = KomunikatKsef.Wprowadz(
            new KomunikatKsefId(ids.NewId()), tenantId, Enum.Parse<RodzajKomunikatuKsef>(d.Rodzaj!), d.Od!.Value, d.Do, d.Podstawa!, kalendarz.Today(), user.UserId?.Value, time.GetUtcNow());
        if (k.IsFailure)
        {
            return k.Error;
        }

        offline.Add(k.Value);
        return await PrzeliczAsync(k.Value, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<KomunikatKsefDto>> Handle(ZakonczKomunikatKsef request, CancellationToken cancellationToken)
    {
        if (await offline.KomunikatAsync(new KomunikatKsefId(request.Id), cancellationToken).ConfigureAwait(false) is not { } k)
        {
            return KsefOfflineSupport.KomunikatNieIstnieje;
        }

        var wynik = k.Zakoncz(request.Dane.Do!.Value, kalendarz.Today());
        return wynik.IsFailure ? wynik.Error : await PrzeliczAsync(k, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<KomunikatKsefDto>> Handle(UniewaznijKomunikatKsef request, CancellationToken cancellationToken)
    {
        if (await offline.KomunikatAsync(new KomunikatKsefId(request.Id), cancellationToken).ConfigureAwait(false) is not { } k)
        {
            return KsefOfflineSupport.KomunikatNieIstnieje;
        }

        if (await offline.KomunikatUzytyAsync(k.Id, cancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict("ksef.komunikat_uzyty", "Na podstawie tego komunikatu wystawiono faktury — popraw datę zakończenia zamiast go unieważniać.");
        }

        var wynik = k.Uniewaznij();
        return wynik.IsFailure ? wynik.Error : await PrzeliczAsync(k, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<KomunikatKsefDto>> PrzeliczAsync(KomunikatKsef k, CancellationToken ct)
    {
        await pilnowanie.PrzeliczAsync(k, ct).ConfigureAwait(false);
        return KomunikatKsefDto.Z(k);
    }
}
