using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Jpk;

/// <summary>Dane podatnika do nagłówka JPK (brak ich w profilu firmy — BACKLOG O-07c-1).</summary>
public sealed record PodatnikJpkDto(string? ImiePierwsze, string? Nazwisko, DateOnly? DataUrodzenia, string? KodUrzedu, bool KasowyPit);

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
        RuleFor(x => x.Podatnik).NotNull().WithErrorCode("kpir.jpk_podatnik").WithMessage("Dane podatnika są wymagane.");
        When(x => x.Podatnik is not null, () =>
        {
            RuleFor(x => x.Podatnik!.ImiePierwsze).NotEmpty().MaximumLength(30).WithErrorCode("kpir.jpk_podatnik");
            RuleFor(x => x.Podatnik!.Nazwisko).NotEmpty().MaximumLength(81).WithErrorCode("kpir.jpk_podatnik");
            RuleFor(x => x.Podatnik!.DataUrodzenia).NotNull().Must(d => d is null || (d.Value.Year >= 1900 && d.Value.Year <= 2050)).WithErrorCode("kpir.jpk_podatnik");
            RuleFor(x => x.Podatnik!.KodUrzedu).NotEmpty().Matches("^[0-9]{4}$").WithErrorCode("kpir.jpk_podatnik").WithMessage("Kod urzędu skarbowego: cztery cyfry.");
        });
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
    IEnumerable<IJpkGenerator> generatory, IJpkSchemaValidator walidator, IPlikJpkRepository pliki, ITenantContext tenant, IIdGenerator ids, ITranslator translator, TimeProvider time)
    : IRequestHandler<GenerujJpkPkpir, Result<WynikGenerowaniaJpkDto>>
{
    private const int MaksymalnaLiczbaBledowWOdpowiedzi = 20;

    public async Task<Result<WynikGenerowaniaJpkDto>> Handle(GenerujJpkPkpir request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Tenancy.TenancyErrors.NoTenant;
        }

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

        var p = dane.Podatnik!;
        var wynik = await generator.GenerujAsync(
            new ZadanieJpk(od, @do, dane.CelZlozenia, new PodatnikJpk(p.ImiePierwsze!.Trim(), p.Nazwisko!.Trim(), p.DataUrodzenia!.Value, p.KodUrzedu!, p.KasowyPit), dane.WynagrodzeniaWNaturze ?? 0m),
            cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var bledy = walidator.Waliduj(generator.KodSchematu, wynik.Value.Tresc);
        if (bledy.Count > 0)
        {
            return Error.Validation(
                "kpir.jpk_niezgodny_z_xsd", "Wygenerowany plik jest niezgodny ze schematem JPK_PKPIR — nic nie zapisano.",
                new Dictionary<string, string[]> { ["xsd"] = [.. bledy.Take(MaksymalnaLiczbaBledowWOdpowiedzi).Select(Opisz)] });
        }

        var ostrzezenia = wynik.Value.Ostrzezenia.Select(o => o.Argumenty is null ? translator.T(o.Kod) : translator.T(o.Kod, o.Argumenty)).ToList();
        var teraz = time.GetUtcNow();
        var utworzony = PlikJpk.Utworz(
            new PlikJpkId(ids.NewId()), tenantId,
            new DanePlikuJpk(
                generator.Rodzaj, wynik.Value.KodSystemowy, dane.CelZlozenia, od, @do, wynik.Value.Tresc, PlikJpk.PoliczSha256(wynik.Value.Tresc), wynik.Value.LiczbaWierszy,
                wynik.Value.SumaPrzychodow, ostrzezenia),
            teraz);
        if (utworzony.IsFailure)
        {
            return utworzony.Error;
        }

        foreach (var stary in await pliki.NiewyslaneAsync(generator.Rodzaj, od, @do, dane.CelZlozenia, cancellationToken).ConfigureAwait(false))
        {
            var zastapiony = stary.Zastap(teraz);
            if (zastapiony.IsFailure)
            {
                return zastapiony.Error;
            }
        }

        pliki.Add(utworzony.Value);
        return new WynikGenerowaniaJpkDto(PlikJpkDto.Z(utworzony.Value), ostrzezenia);
    }

    private static string Opisz(BladSchematuJpk b) =>
        (b.Wiersz is { } lp ? $"wiersz {lp}: " : $"linia {b.Linia}: ") + b.Komunikat;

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
