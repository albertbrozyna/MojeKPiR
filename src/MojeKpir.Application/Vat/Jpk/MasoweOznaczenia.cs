using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Jpk;

public sealed record KodOznaczeniaDto(string Kod, string Etykieta);

public sealed record ZapisDoOznaczeniaDto(Guid Id, string Numer, DateOnly DataVat, string? Kontrahent, decimal Netto, string? TypDokumentu, IReadOnlyList<string> Kody);

public sealed record OznaczeniaMiesiacaDto(IReadOnlyList<KodOznaczeniaDto> Kody, IReadOnlyList<ZapisDoOznaczeniaDto> Zapisy);

/// <summary>Zapisy sprzedaży miesiąca z kodami JPK i słownik kodów obowiązujący w tym miesiącu.</summary>
[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record OznaczeniaMiesiaca(string Miesiac) : IQuery<OznaczeniaMiesiacaDto>, ITenantScoped;

public sealed class OznaczeniaMiesiacaValidator : AbstractValidator<OznaczeniaMiesiaca>
{
    public OznaczeniaMiesiacaValidator() => RuleFor(x => x.Miesiac).Matches(VatSupport.WzorzecMiesiaca).OverridePropertyName("miesiac").WithMessage("Miesiąc w postaci RRRR-MM.");
}

internal sealed class OznaczeniaMiesiacaHandler(IVatRepository vat, IRuleSetResolver reguly, ITranslator translator) : IRequestHandler<OznaczeniaMiesiaca, Result<OznaczeniaMiesiacaDto>>
{
    public async Task<Result<OznaczeniaMiesiacaDto>> Handle(OznaczeniaMiesiaca request, CancellationToken cancellationToken)
    {
        if (OkresyVat.ParsujMiesiac(request.Miesiac) is not { } miesiac)
        {
            return VatSupport.Pole("miesiac", "Miesiąc w postaci RRRR-MM.");
        }

        var regula = (await reguly.ForAsync(miesiac, cancellationToken).ConfigureAwait(false)).Get(VatJpkRuleKeys.V7);
        if (regula.IsFailure)
        {
            return VatJpkBledy.BrakStruktury;
        }

        var zapisy = await vat.UjeteAsync(miesiac, miesiac, cancellationToken).ConfigureAwait(false);
        return new OznaczeniaMiesiacaDto(
            [.. regula.Value.Kody.Select(k => new KodOznaczeniaDto(k, translator.T($"vat.jpk.{k}")))],
            [
                .. zapisy.Where(z => z is { Rejestr: RejestrVat.Sprzedaz, Rodzaj: RodzajZapisuVat.Dokument })
                    .Select(z => new ZapisDoOznaczeniaDto(
                        z.Id.Value, z.Numer, z.DataVat, z.Kontrahent?.Nazwa, z.Stawki.Sum(s => s.Netto), z.Oznaczenia.TypDokumentu, z.Oznaczenia.Kody)),
            ]);
    }
}

/// <summary>Dodaje albo zdejmuje jeden kod na wielu zapisach sprzedaży; pozostałe oznaczenia zostają. Gdy któryś zapis go nie przyjmuje, nie zmienia się żaden.</summary>
[RequiresPermission("vat.edycja")]
[AllowApiKey]
public sealed record OznaczZapisyVat(IReadOnlyList<Guid> Zapisy, string Kod, bool Zaznacz) : ICommand<OznaczonoZapisyDto>, ITenantScoped;

public sealed record OznaczonoZapisyDto(int Zmieniono);

public sealed class OznaczZapisyVatValidator : AbstractValidator<OznaczZapisyVat>
{
    public const int MaksZapisow = 500;

    public OznaczZapisyVatValidator()
    {
        RuleFor(x => x.Zapisy).Must(z => z is { Count: > 0 and <= MaksZapisow }).OverridePropertyName("zapisy").WithMessage($"Wybierz od 1 do {MaksZapisow} zapisów.");
        RuleFor(x => x.Kod).NotEmpty().MaximumLength(ZapisVat.MaksymalnaDlugoscKodu).OverridePropertyName("kod");
    }
}

internal sealed class OznaczZapisyVatHandler(IVatRepository vat, IRuleSetResolver reguly) : IRequestHandler<OznaczZapisyVat, Result<OznaczonoZapisyDto>>
{
    public async Task<Result<OznaczonoZapisyDto>> Handle(OznaczZapisyVat request, CancellationToken cancellationToken)
    {
        var ids = request.Zapisy.ToHashSet();
        var zapisy = await vat.ZapisyAsync(ids, cancellationToken).ConfigureAwait(false);
        if (zapisy.Count != ids.Count)
        {
            return VatSupport.ZapisNieIstnieje;
        }

        var zmiany = new List<(ZapisVat Zapis, OznaczeniaJpkVat Oznaczenia)>();
        var odrzucone = new List<string>();
        foreach (var z in zapisy.Where(z => z.Oznaczenia.Kody.Contains(request.Kod) != request.Zaznacz))
        {
            var regula = (await reguly.ForAsync(z.Miesiac ?? z.DataVat, cancellationToken).ConfigureAwait(false)).Get(VatJpkRuleKeys.V7);
            if (regula.IsFailure)
            {
                return VatJpkBledy.BrakStruktury;
            }

            var kody = request.Zaznacz ? z.Oznaczenia.Kody.Append(request.Kod) : z.Oznaczenia.Kody.Where(k => k != request.Kod);
            var oznaczenia = z.Oznaczenia with { Kody = [.. kody.Order(StringComparer.Ordinal)] };

            // Zdjęcie kodu zawsze naprawia zapis, więc nie blokują go pozostałe oznaczenia.
            if (request.Zaznacz && regula.Value.Sprawdz(oznaczenia, z.Rejestr) is { IsFailure: true } kontrola)
            {
                odrzucone.Add($"{z.Numer}: {kontrola.Error.Details?.Values.SelectMany(b => b).FirstOrDefault() ?? kontrola.Error.Message}");
                continue;
            }

            zmiany.Add((z, oznaczenia));
        }

        if (odrzucone.Count > 0)
        {
            return Error.Validation("vat.oznaczenia_niepoprawne", "Oznaczenia JPK są niepoprawne.", new Dictionary<string, string[]> { ["zapisy"] = [.. odrzucone] });
        }

        foreach (var (zapis, oznaczenia) in zmiany)
        {
            var wynik = zapis.Oznacz(oznaczenia);
            if (wynik.IsFailure)
            {
                return wynik.Error;
            }
        }

        return new OznaczonoZapisyDto(zmiany.Count);
    }
}
