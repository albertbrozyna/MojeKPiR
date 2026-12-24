using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wyciagi;

namespace MojeKpir.Application.Wyciagi.Parowanie;

/// <summary>Ustawienia parowania firmy. Klucze <see cref="Wagi"/> to kody reguł i powodów, klucze <see cref="Rozpoznawanie"/> — kody celów; pominięte wracają do wartości domyślnych.</summary>
public sealed record UstawieniaParowaniaDto(
    decimal Prog, decimal Minimum, bool AutoAkceptacja, int TolerancjaDni, IReadOnlyDictionary<string, decimal> Wagi, IReadOnlyDictionary<string, string> Rozpoznawanie)
{
    internal static UstawieniaParowaniaDto Z(DaneUstawienParowania d) => new(d.Prog, d.Minimum, d.AutoAkceptacja, d.TolerancjaDni, d.Wagi, d.Rozpoznawanie);
}

public sealed record UstawieniaParowaniaDane(
    decimal? Prog = null, decimal? Minimum = null, bool AutoAkceptacja = false, int? TolerancjaDni = null, IReadOnlyDictionary<string, decimal?>? Wagi = null,
    IReadOnlyDictionary<string, string?>? Rozpoznawanie = null);

[RequiresPermission("wyciagi.odczyt")]
[AllowApiKey]
public sealed record PobierzUstawieniaParowania : IQuery<UstawieniaParowaniaDto>, ITenantScoped;

/// <summary>Zapisuje cały zestaw. Włączenie auto-akceptacji wymaga też prawa do zapisywania płatności, bo odtąd program robi to za użytkownika.</summary>
[RequiresPermission(ParowanieSupport.Uprawnienie)]
public sealed record ZapiszUstawieniaParowania(UstawieniaParowaniaDane Dane) : ICommand<UstawieniaParowaniaDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "parowanie-ustawienia";

    string IAuditSubject.ResourceId => "firma";
}

public sealed class ZapiszUstawieniaParowaniaValidator : AbstractValidator<ZapiszUstawieniaParowania>
{
    public ZapiszUstawieniaParowaniaValidator() => RuleFor(x => x.Dane).NotNull();
}

internal sealed class UstawieniaParowaniaHandler(IParowanieRepository parowanie, RejestrParowania rejestr, SilnikParowania silnik, ICurrentPermissions uprawnienia, ITenantContext tenant, IIdGenerator ids)
    : IRequestHandler<PobierzUstawieniaParowania, Result<UstawieniaParowaniaDto>>, IRequestHandler<ZapiszUstawieniaParowania, Result<UstawieniaParowaniaDto>>
{
    public async Task<Result<UstawieniaParowaniaDto>> Handle(PobierzUstawieniaParowania request, CancellationToken cancellationToken) =>
        UstawieniaParowaniaDto.Z(await silnik.UstawieniaAsync(cancellationToken).ConfigureAwait(false));

    public async Task<Result<UstawieniaParowaniaDto>> Handle(ZapiszUstawieniaParowania request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var istniejace = await parowanie.UstawieniaAsync(cancellationToken).ConfigureAwait(false);
        if (d.AutoAkceptacja && istniejace?.Dane.AutoAkceptacja != true)
        {
            var prawa = await ParowanieSupport.PrawaAsync(uprawnienia, cancellationToken).ConfigureAwait(false);
            if (rejestr.Cele.Any(c => c.Automatyczny && c.Uprawnienie is { } u && !prawa.Has(u)))
            {
                return SilnikParowania.BrakUprawnienia;
            }
        }

        // Zapisują się tylko znane klucze i tylko odstępstwa od wartości domyślnych, więc zmiana domyślnych w nowej wersji dotyczy firm, które ich nie ruszały.
        var domyslne = rejestr.Pelne(null);
        var dane = new DaneUstawienParowania
        {
            Prog = d.Prog ?? domyslne.Prog,
            Minimum = d.Minimum ?? domyslne.Minimum,
            AutoAkceptacja = d.AutoAkceptacja,
            TolerancjaDni = d.TolerancjaDni ?? domyslne.TolerancjaDni,
            Wagi = (d.Wagi ?? new Dictionary<string, decimal?>()).Where(w => w.Value is not null && domyslne.Wagi.TryGetValue(w.Key, out var x) && x != w.Value).ToDictionary(w => w.Key, w => w.Value!.Value),
            Rozpoznawanie = (d.Rozpoznawanie ?? new Dictionary<string, string?>())
                .Where(w => domyslne.Rozpoznawanie.TryGetValue(w.Key, out var x) && x != (w.Value ?? string.Empty).Trim()).ToDictionary(w => w.Key, w => (w.Value ?? string.Empty).Trim()),
        };
        if (istniejace is not null)
        {
            var zmiana = istniejace.Zmien(dane);
            return zmiana.IsFailure ? zmiana.Error : UstawieniaParowaniaDto.Z(rejestr.Pelne(dane));
        }

        var nowe = UstawieniaParowania.Utworz(new UstawieniaParowaniaId(ids.NewId()), tenantId, dane);
        if (nowe.IsFailure)
        {
            return nowe.Error;
        }

        parowanie.Add(nowe.Value);
        return UstawieniaParowaniaDto.Z(rejestr.Pelne(dane));
    }
}
