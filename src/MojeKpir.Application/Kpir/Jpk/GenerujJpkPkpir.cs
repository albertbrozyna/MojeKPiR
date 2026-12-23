using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Jpk;

/// <summary>
/// Dane podatnika do nagłówka JPK — opcjonalne (ADR-071): pole podane (niepuste) ma pierwszeństwo, brakujące uzupełnia profil firmy
/// (<c>firma/podatnik</c>; kod urzędu obowiązujący w ostatnim dniu okresu), a <c>KasowyPit</c> = <c>null</c> — znacznik metody kasowej z ewidencji za rok okresu.
/// </summary>
public sealed record PodatnikJpkDto(
    [property: Domain.SharedKernel.Primitives.Wrazliwe] string? ImiePierwsze,
    [property: Domain.SharedKernel.Primitives.Wrazliwe] string? Nazwisko,
    [property: Domain.SharedKernel.Primitives.Wrazliwe] DateOnly? DataUrodzenia,
    string? KodUrzedu,
    bool? KasowyPit);

/// <summary>
/// Zlecenie JPK_PKPIR: cel 1/2 (roczny: złożenie/korekta) wymaga <c>rok</c>; cel 0 (na żądanie) — <c>rok</c> albo <c>dataOd</c> i <c>dataDo</c> w obrębie jednego roku.
/// </summary>
public sealed record GenerujJpkPkpirDto(byte CelZlozenia, int? Rok, DateOnly? DataOd, DateOnly? DataDo, PodatnikJpkDto? Podatnik, decimal? WynagrodzeniaWNaturze);

/// <summary>Generuje, waliduje XSD i archiwizuje plik JPK_PKPIR (niezgodny ze schematem nie jest zapisywany); poprzednie niewysłane pliki za ten okres i cel są zastępowane.</summary>
[RequiresPermission("jpk.generuj")]
public sealed record GenerujJpkPkpir(GenerujJpkPkpirDto Dane) : ICommand<WynikGenerowaniaJpkDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class GenerujJpkPkpirValidator : AbstractValidator<GenerujJpkPkpir>
{
    public GenerujJpkPkpirValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new GenerujJpkPkpirDtoValidator());
    }
}

public sealed class GenerujJpkPkpirDtoValidator : AbstractValidator<GenerujJpkPkpirDto>
{
    public GenerujJpkPkpirDtoValidator()
    {
        RuleFor(x => x.CelZlozenia).Must(CelZlozeniaJpk.Poprawny).WithErrorCode("kpir.jpk_cel").WithMessage("Cel złożenia: 0 (na żądanie), 1 (złożenie) lub 2 (korekta).");
        RuleFor(x => x).Must(MaPoprawnyOkres).WithName("okres").WithErrorCode("kpir.jpk_okres")
            .WithMessage("Podaj rok (roczny JPK: cel 1 lub 2) albo rok lub daty od–do w obrębie jednego roku (cel 0).");
        RuleFor(x => x.WynagrodzeniaWNaturze).Must(k => k is null || (k >= 0 && k <= Domain.Kpir.WpisKpir.MaksymalnaKwota && decimal.Round(k.Value, 2) == k))
            .WithErrorCode("kpir.kwota").WithMessage("Kwota nieujemna z dokładnością do groszy.");
        RuleFor(x => x.Podatnik).SetValidator(new PodatnikJpkDtoValidator()!);
    }

    private static bool MaPoprawnyOkres(GenerujJpkPkpirDto d)
    {
        if (d.CelZlozenia != CelZlozeniaJpk.NaZadanie)
        {
            return d.Rok is >= 2000 and <= 2200 && d.DataOd is null && d.DataDo is null;
        }

        if (d.DataOd is null && d.DataDo is null)
        {
            return d.Rok is >= 2000 and <= 2200;
        }

        return d.Rok is null && d.DataOd is { } od && d.DataDo is { } @do && od <= @do && od.Year == @do.Year && od.Year is >= 2000 and <= 2200;
    }
}

internal sealed class GenerujJpkPkpirHandler(
    IEnumerable<IJpkGenerator> generatory, IJpkSchemaValidator walidator, IPlikJpkRepository pliki, ArchiwizowanieJpk archiwum, DanePodatnikaJpk profil,
    IMetodaKasowaRepository metodyKasowe)
    : IRequestHandler<GenerujJpkPkpir, Result<WynikGenerowaniaJpkDto>>
{
    public async Task<Result<WynikGenerowaniaJpkDto>> Handle(GenerujJpkPkpir request, CancellationToken cancellationToken)
    {
        var dane = request.Dane;
        var generator = generatory.FirstOrDefault(g => g.Rodzaj == PkpirJpkGenerator.KodRodzaju);
        if (generator is null || !walidator.Obsluguje(generator.KodSchematu))
        {
            return Error.BusinessRule("jpk.rodzaj_nieobslugiwany", "Rodzaj JPK nie jest obsługiwany.").WithArgs(("rodzaj", PkpirJpkGenerator.KodRodzaju));
        }

        var (od, @do) = dane.DataOd is { } o && dane.DataDo is { } d ? (o, d) : (new DateOnly(dane.Rok!.Value, 1, 1), new DateOnly(dane.Rok.Value, 12, 31));
        var kontrola = await KontrolaZlozeniaAsync(dane.CelZlozenia, od.Year, cancellationToken).ConfigureAwait(false);
        if (kontrola.IsFailure)
        {
            return kontrola.Error;
        }

        var podatnik = await profil.PodatnikAsync(
            dane.Podatnik, dane.Podatnik?.KasowyPit ?? await metodyKasowe.GetAsync(od.Year, cancellationToken).ConfigureAwait(false) is not null, @do, cancellationToken).ConfigureAwait(false);
        if (podatnik.IsFailure)
        {
            return podatnik.Error;
        }

        var zadanie = new ZadanieJpk(od, @do, dane.CelZlozenia, podatnik.Value, dane.WynagrodzeniaWNaturze ?? 0m);
        var wynik = await generator.GenerujAsync(zadanie, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        return await archiwum.ZapiszAsync(generator, zadanie, wynik.Value, "kpir.jpk_niezgodny_z_xsd", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Pierwsze złożenie roku tylko raz; korekta wymaga wcześniejszego, wysłanego złożenia tego roku.</summary>
    private async Task<Result> KontrolaZlozeniaAsync(byte cel, int rok, CancellationToken ct)
    {
        if (cel == CelZlozeniaJpk.NaZadanie)
        {
            return Result.Success();
        }

        var wyslane = (await pliki.WyslaneAsync(PkpirJpkGenerator.KodRodzaju, rok, ct).ConfigureAwait(false))
            .Any(w => w.CelZlozenia != CelZlozeniaJpk.NaZadanie && w.DataOd == new DateOnly(rok, 1, 1) && w.DataDo == new DateOnly(rok, 12, 31));
        if (cel == CelZlozeniaJpk.Zlozenie && wyslane)
        {
            return Error.BusinessRule("kpir.jpk_juz_zlozony", $"JPK_PKPIR za rok {rok} został już oznaczony jako wysłany — użyj korekty (cel 2).").WithArgs(("rok", rok));
        }

        return cel == CelZlozeniaJpk.Korekta && !wyslane
            ? Error.BusinessRule("kpir.jpk_brak_zlozenia", $"Korekta wymaga wcześniej wysłanego JPK_PKPIR za rok {rok}.").WithArgs(("rok", rok))
            : Result.Success();
    }
}
