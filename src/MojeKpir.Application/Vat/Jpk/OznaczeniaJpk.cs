using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Jpk;

internal static class VatJpkBledy
{
    public static readonly Error BrakStruktury = Error.BusinessRule("vat.jpk_brak_struktury", "Dla tego okresu nie ma w danych struktury JPK_V7 — obsługiwane są okresy od lutego 2026 r.");
}

/// <summary>Oznaczenia JPK zapisu: <paramref name="Kody"/> — kod GTU lub procedury → czy zaznaczony (brak klucza = niezaznaczony).</summary>
public sealed record OznaczeniaJpkVatDto(string? Dowod, string? TypDokumentu, IReadOnlyDictionary<string, bool>? Kody)
{
    internal static OznaczeniaJpkVatDto Z(OznaczeniaJpkVat o) => new(o.Dowod, o.TypDokumentu, o.Kody.ToDictionary(k => k, _ => true, StringComparer.Ordinal));

    internal OznaczeniaJpkVat NaDomene() => new(
        string.IsNullOrWhiteSpace(Dowod) ? null : Dowod, string.IsNullOrWhiteSpace(TypDokumentu) ? null : TypDokumentu,
        [.. (Kody ?? new Dictionary<string, bool>()).Where(k => k.Value).Select(k => k.Key).Order(StringComparer.Ordinal)]);
}

/// <summary>Zastępuje oznaczenia JPK zapisu. Dozwolone także po rozliczeniu: nie zmieniają kwot, a wysłany plik wymaga wtedy korekty części ewidencyjnej.</summary>
[RequiresPermission("vat.edycja")]
[AllowApiKey]
public sealed record OznaczZapisVat(Guid Id, OznaczeniaJpkVatDto Dane) : ICommand<ZapisVatDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => VatSupport.TypZapisu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class OznaczZapisVatValidator : AbstractValidator<OznaczZapisVat>
{
    public OznaczZapisVatValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.Dowod).MaximumLength(ZapisVat.MaksymalnaDlugoscKodu).OverridePropertyName("dowod");
            RuleFor(x => x.Dane.TypDokumentu).MaximumLength(ZapisVat.MaksymalnaDlugoscKodu).OverridePropertyName("typDokumentu");
            RuleFor(x => x.Dane.Kody).Must(k => k is null || (k.Count <= 100 && k.Keys.All(x => x.Length <= ZapisVat.MaksymalnaDlugoscKodu))).OverridePropertyName("kody")
                .WithMessage("Niepoprawna lista kodów.");
        });
    }
}

internal sealed class OznaczZapisVatHandler(IVatRepository vat, IRuleSetResolver reguly) : IRequestHandler<OznaczZapisVat, Result<ZapisVatDto>>
{
    public async Task<Result<ZapisVatDto>> Handle(OznaczZapisVat request, CancellationToken cancellationToken)
    {
        if (await vat.ZapisAsync(new ZapisVatId(request.Id), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return VatSupport.ZapisNieIstnieje;
        }

        var regula = (await reguly.ForAsync(z.Miesiac ?? z.DataVat, cancellationToken).ConfigureAwait(false)).Get(VatJpkRuleKeys.V7);
        if (regula.IsFailure)
        {
            return VatJpkBledy.BrakStruktury;
        }

        var oznaczenia = request.Dane.NaDomene();
        var kontrola = regula.Value.Sprawdz(oznaczenia, z.Rejestr);
        if (kontrola.IsFailure)
        {
            return kontrola.Error;
        }

        var wynik = z.Oznacz(oznaczenia);
        return wynik.IsFailure ? wynik.Error : ZapisVatDto.Z(z);
    }
}
