using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Jpk;

/// <summary>Zlecenie JPK_V7 za miesiąc (<c>RRRR-MM</c>); odmiana V7M/V7K wynika z okresu rozliczania VAT firmy. <paramref name="Czesc"/> — <c>calosc</c> (domyślnie), <c>ewidencja</c>, <c>deklaracja</c>.</summary>
public sealed record GenerujJpkV7Dto(string Miesiac, byte CelZlozenia, string? Czesc = null, PodatnikJpkDto? Podatnik = null);

/// <summary>Generuje, waliduje XSD i archiwizuje plik JPK_V7M albo JPK_V7K z zatwierdzonego rozliczenia VAT.</summary>
[RequiresPermission("jpk.generuj")]
public sealed record GenerujJpkV7(GenerujJpkV7Dto Dane) : ICommand<WynikGenerowaniaJpkDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class GenerujJpkV7Validator : AbstractValidator<GenerujJpkV7>
{
    public GenerujJpkV7Validator() => RuleFor(x => x.Dane).NotNull().SetValidator(new GenerujJpkV7DtoValidator());
}

public sealed class GenerujJpkV7DtoValidator : AbstractValidator<GenerujJpkV7Dto>
{
    public GenerujJpkV7DtoValidator()
    {
        RuleFor(x => x.Miesiac).NotEmpty().Matches(VatSupport.WzorzecMiesiaca).WithMessage("Miesiąc w postaci RRRR-MM.");
        RuleFor(x => x.CelZlozenia).Must(c => c is CelZlozeniaJpk.Zlozenie or CelZlozeniaJpk.Korekta).WithMessage("Cel złożenia: 1 (złożenie) lub 2 (korekta).");
        RuleFor(x => x.Czesc).Must(c => CzesciJpkV7.Wszystkie.Contains(c!)).When(x => !string.IsNullOrEmpty(x.Czesc))
            .WithMessage($"Część pliku: {string.Join(", ", CzesciJpkV7.Wszystkie)}.");
        RuleFor(x => x.Podatnik).SetValidator(new PodatnikJpkDtoValidator()!);
    }
}

internal sealed class GenerujJpkV7Handler(
    IEnumerable<IJpkGenerator> generatory, IJpkSchemaValidator walidator, IPlikJpkRepository pliki, ArchiwizowanieJpk archiwum, DanePodatnikaJpk profil, RozliczanieVat rozliczenia)
    : IRequestHandler<GenerujJpkV7, Result<WynikGenerowaniaJpkDto>>
{
    public async Task<Result<WynikGenerowaniaJpkDto>> Handle(GenerujJpkV7 request, CancellationToken cancellationToken)
    {
        var dane = request.Dane;
        if (OkresyVat.ParsujMiesiac(dane.Miesiac) is not { } od)
        {
            return VatJpkSupport.Pole("miesiac", "Miesiąc w postaci RRRR-MM.");
        }

        var okres = await rozliczenia.OkresAsync(od, cancellationToken).ConfigureAwait(false);
        if (okres.IsFailure)
        {
            return okres.Error;
        }

        var rodzaj = okres.Value.Rodzaj == RodzajOkresu.Miesiac ? JpkV7MGenerator.KodRodzaju : JpkV7KGenerator.KodRodzaju;
        var generator = generatory.FirstOrDefault(g => g.Rodzaj == rodzaj);
        if (generator is null || !walidator.Obsluguje(generator.KodSchematu))
        {
            return Error.BusinessRule("jpk.rodzaj_nieobslugiwany", "Rodzaj JPK nie jest obsługiwany.").WithArgs(("rodzaj", rodzaj));
        }

        var @do = od.AddMonths(1).AddDays(-1);
        var wyslany = (await pliki.WyslaneAsync(rodzaj, od.Year, cancellationToken).ConfigureAwait(false)).Any(p => p.DataOd == od && p.DataDo == @do);
        if (dane.CelZlozenia == CelZlozeniaJpk.Zlozenie && wyslany)
        {
            return Error.BusinessRule("vat.jpk_juz_zlozony", $"JPK_V7 za {dane.Miesiac} jest już oznaczony jako wysłany — użyj korekty.").WithArgs(("miesiac", dane.Miesiac));
        }

        if (dane.CelZlozenia == CelZlozeniaJpk.Korekta && !wyslany)
        {
            return Error.BusinessRule("vat.jpk_brak_zlozenia", $"Korekta wymaga wcześniej wysłanego JPK_V7 za {dane.Miesiac}.").WithArgs(("miesiac", dane.Miesiac));
        }

        var podatnik = await profil.PodatnikAsync(dane.Podatnik, false, @do, cancellationToken).ConfigureAwait(false);
        if (podatnik.IsFailure)
        {
            return podatnik.Error;
        }

        var zadanie = new ZadanieJpk(od, @do, dane.CelZlozenia, podatnik.Value, 0m, string.IsNullOrEmpty(dane.Czesc) ? CzesciJpkV7.Calosc : dane.Czesc);
        var wynik = await generator.GenerujAsync(zadanie, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : await archiwum.ZapiszAsync(generator, zadanie, wynik.Value, "vat.jpk_niezgodny_z_xsd", cancellationToken).ConfigureAwait(false);
    }
}
