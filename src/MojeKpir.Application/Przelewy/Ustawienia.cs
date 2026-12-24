using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Security.StepUp;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Przelewy;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Przelewy;

/// <summary>Ustawienia przelewów; <see cref="Poziomy"/> zawiera wszystkie kody, których wagę można zmienić.</summary>
public sealed record UstawieniaPrzelewowDto(
    bool WeryfikacjaObowiazkowa, int DniNowegoRachunku, bool RejestrujPlatnosci, string DomyslnyFormat, string? RachunekZusMaskowany, IReadOnlyDictionary<string, string> Poziomy);

/// <summary><paramref name="RachunekZus"/>: <c>null</c> — bez zmian, pusty — usuń.</summary>
public sealed record UstawieniaPrzelewowDane(
    bool WeryfikacjaObowiazkowa = true, int? DniNowegoRachunku = null, bool RejestrujPlatnosci = true, string? DomyslnyFormat = null, string? RachunekZus = null,
    IReadOnlyDictionary<string, string?>? Poziomy = null);

[RequiresPermission("przelewy.odczyt")]
[AllowApiKey]
public sealed record PobierzUstawieniaPrzelewow : IQuery<UstawieniaPrzelewowDto>, ITenantScoped;

/// <summary>Te ustawienia mogą osłabić ochronę przed podmianą rachunku, więc zmiana wymaga ponownego potwierdzenia tożsamości.</summary>
[RequiresPermission("przelewy.ustawienia")]
[RequiresStepUp]
public sealed record ZapiszUstawieniaPrzelewow(UstawieniaPrzelewowDane Dane) : ICommand<UstawieniaPrzelewowDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "przelewy-ustawienia";

    string IAuditSubject.ResourceId => "firma";
}

public sealed class ZapiszUstawieniaPrzelewowValidator : AbstractValidator<ZapiszUstawieniaPrzelewow>
{
    public ZapiszUstawieniaPrzelewowValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class UstawieniaPrzelewowHandler(
    IPaczkiPrzelewowRepository paczki, RejestrSprawdzen sprawdzenia, RejestrFormatowPaczek formaty, IFirmaRepository firmy, IRuleSetResolver reguly, IFieldEncryptor encryptor,
    IBusinessCalendar kalendarz, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<PobierzUstawieniaPrzelewow, Result<UstawieniaPrzelewowDto>>, IRequestHandler<ZapiszUstawieniaPrzelewow, Result<UstawieniaPrzelewowDto>>
{
    public async Task<Result<UstawieniaPrzelewowDto>> Handle(PobierzUstawieniaPrzelewow request, CancellationToken cancellationToken) =>
        Dto(await paczki.UstawieniaAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<UstawieniaPrzelewowDto>> Handle(ZapiszUstawieniaPrzelewow request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var domyslne = new DaneUstawienPrzelewow();
        var format = string.IsNullOrEmpty(d.DomyslnyFormat) ? domyslne.DomyslnyFormat : d.DomyslnyFormat;
        if (formaty.Znajdz(format) is null)
        {
            return Pole("domyslnyFormat", "Nieznany format pliku.");
        }

        var istniejace = await paczki.UstawieniaAsync(cancellationToken).ConfigureAwait(false);
        var u = istniejace ?? UstawieniaPrzelewow.Utworz(new UstawieniaPrzelewowId(ids.NewId()), tenantId);
        var (zaszyfrowany, maskowany) = (u.RachunekZusZaszyfrowany, u.RachunekZusMaskowany);
        if (d.RachunekZus is { } podany)
        {
            (zaszyfrowany, maskowany) = (null, null);
            if (!string.IsNullOrWhiteSpace(podany))
            {
                var iban = await RachunekZusAsync(podany, cancellationToken).ConfigureAwait(false);
                if (iban.IsFailure)
                {
                    return iban.Error;
                }

                zaszyfrowany = await encryptor.EncryptAsync(iban.Value.Value, PrzelewySupport.Zus(tenantId, u.Id.Value), cancellationToken).ConfigureAwait(false);
                maskowany = iban.Value.Maskowany();
            }
        }

        // Zapisują się tylko odstępstwa od wag domyślnych, więc zmiana domyślnych w nowej wersji dotyczy firm, które ich nie ruszały.
        var wagi = sprawdzenia.Regulowane.ToDictionary(k => k.Kod, k => k.Poziom.ToString());
        var wynik = u.Zmien(
            new DaneUstawienPrzelewow
            {
                WeryfikacjaObowiazkowa = d.WeryfikacjaObowiazkowa,
                DniNowegoRachunku = d.DniNowegoRachunku ?? domyslne.DniNowegoRachunku,
                RejestrujPlatnosci = d.RejestrujPlatnosci,
                DomyslnyFormat = format,
                Poziomy = (d.Poziomy ?? new Dictionary<string, string?>()).Where(p => !string.IsNullOrEmpty(p.Value) && wagi.TryGetValue(p.Key, out var w) && w != p.Value)
                    .ToDictionary(p => p.Key, p => p.Value!),
            },
            zaszyfrowany, maskowany);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        if (istniejace is null)
        {
            paczki.Add(u);
        }

        return Dto(u);
    }

    private static Error Pole(string pole, string opis) =>
        Error.Validation("przelewy.ustawienia_niepoprawne", "Ustawienia przelewów są nieprawidłowe.", new Dictionary<string, string[]> { [pole] = [opis] });

    /// <summary>Numer rachunku składkowego zawiera stały numer ZUS i NIP płatnika — sprawdzamy oba, więc nie da się tu wpisać obcego rachunku.</summary>
    private async Task<Result<Iban>> RachunekZusAsync(string podany, CancellationToken ct)
    {
        var zasady = (await reguly.ForAsync(kalendarz.Today(), ct).ConfigureAwait(false)).Get(PrzelewyRuleKeys.Publiczne);
        if (zasady.IsFailure)
        {
            return zasady.Error;
        }

        var nip = (await firmy.GetAsync(ct).ConfigureAwait(false))?.Nip;
        return Iban.Create(podany) is { IsSuccess: true, Value: { Nrb: { } nrb } iban } && nip is not null
            && nrb[2..].StartsWith(zasady.Value.PoczatekRachunkuZus, StringComparison.Ordinal) && nrb.EndsWith(nip, StringComparison.Ordinal)
                ? iban
                : Pole("rachunekZus", "To nie jest rachunek składkowy ZUS tej firmy: powinien zawierać numer ZUS i kończyć się NIP-em firmy.");
    }

    private UstawieniaPrzelewowDto Dto(UstawieniaPrzelewow? u)
    {
        var d = u?.Dane ?? new DaneUstawienPrzelewow();
        return new UstawieniaPrzelewowDto(
            d.WeryfikacjaObowiazkowa, d.DniNowegoRachunku, d.RejestrujPlatnosci, d.DomyslnyFormat, u?.RachunekZusMaskowany,
            sprawdzenia.Regulowane.ToDictionary(k => k.Kod, k => sprawdzenia.Poziom(k.Kod, d).ToString()));
    }
}
