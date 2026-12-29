using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ryczalt.Jpk;

/// <summary>Zlecenie JPK_EWP: cel 1/2 (roczny) wymaga <c>rok</c>; cel 0 (na żądanie) — <c>rok</c> albo <c>dataOd</c> i <c>dataDo</c> w obrębie jednego roku.</summary>
public sealed record GenerujJpkEwpDto(byte CelZlozenia, int? Rok, DateOnly? DataOd = null, DateOnly? DataDo = null, PodatnikJpkDto? Podatnik = null);

/// <summary>Generuje, waliduje XSD i archiwizuje plik JPK_EWP z ewidencji przychodów (ADR-105).</summary>
[RequiresPermission("jpk.generuj")]
public sealed record GenerujJpkEwp(GenerujJpkEwpDto Dane) : ICommand<WynikGenerowaniaJpkDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class GenerujJpkEwpValidator : AbstractValidator<GenerujJpkEwp>
{
    public GenerujJpkEwpValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new GenerujJpkEwpDtoValidator());
}

public sealed class GenerujJpkEwpDtoValidator : AbstractValidator<GenerujJpkEwpDto>
{
    public GenerujJpkEwpDtoValidator()
    {
        RuleFor(x => x.CelZlozenia).Must(CelZlozeniaJpk.Poprawny).WithErrorCode("kpir.jpk_cel").WithMessage("Cel złożenia: 0 (na żądanie), 1 (złożenie) lub 2 (korekta).");
        RuleFor(x => x).Must(MaPoprawnyOkres).WithName("okres").WithErrorCode("kpir.jpk_okres")
            .WithMessage("Podaj rok (roczny JPK: cel 1 lub 2) albo rok lub daty od–do w obrębie jednego roku (cel 0).");
        RuleFor(x => x.Podatnik).SetValidator(new PodatnikJpkDtoValidator()!);
    }

    private static bool MaPoprawnyOkres(GenerujJpkEwpDto d)
    {
        var rok = d.Rok is >= 2000 and <= 2200 && d.DataOd is null && d.DataDo is null;
        return rok || (d.CelZlozenia == CelZlozeniaJpk.NaZadanie && d.Rok is null && d.DataOd is { } od && d.DataDo is { } @do
            && od <= @do && od.Year == @do.Year && od.Year is >= 2000 and <= 2200);
    }
}

internal sealed class GenerujJpkEwpHandler(
    IEnumerable<IJpkGenerator> generatory, IJpkSchemaValidator walidator, IPlikJpkRepository pliki, ArchiwizowanieJpk archiwum, DanePodatnikaJpk profil, TimeProvider time)
    : IRequestHandler<GenerujJpkEwp, Result<WynikGenerowaniaJpkDto>>
{
    public async Task<Result<WynikGenerowaniaJpkDto>> Handle(GenerujJpkEwp request, CancellationToken cancellationToken)
    {
        var dane = request.Dane;
        var generator = generatory.FirstOrDefault(g => g.Rodzaj == JpkEwpGenerator.KodRodzaju);
        if (generator is null || !walidator.Obsluguje(generator.KodSchematu))
        {
            return Error.BusinessRule("jpk.rodzaj_nieobslugiwany", "Rodzaj JPK nie jest obsługiwany.").WithArgs(("rodzaj", JpkEwpGenerator.KodRodzaju));
        }

        var (od, @do) = dane.DataOd is { } o && dane.DataDo is { } d ? (o, d) : (new DateOnly(dane.Rok!.Value, 1, 1), new DateOnly(dane.Rok.Value, 12, 31));
        var kontrola = await KontrolaZlozeniaAsync(dane.CelZlozenia, od, @do, cancellationToken).ConfigureAwait(false);
        if (kontrola.IsFailure)
        {
            return kontrola.Error;
        }

        var podatnik = await profil.PodatnikAsync(dane.Podatnik, dane.Podatnik?.KasowyPit ?? false, @do, cancellationToken).ConfigureAwait(false);
        if (podatnik.IsFailure)
        {
            return podatnik.Error;
        }

        var zadanie = new ZadanieJpk(od, @do, dane.CelZlozenia, podatnik.Value, 0m);
        var wynik = await generator.GenerujAsync(zadanie, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : await archiwum.ZapiszAsync(generator, zadanie, wynik.Value, "ryczalt.jpk_niezgodny_z_xsd", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Plik roczny dopiero po zakończeniu roku; pierwsze złożenie raz, korekta po wysłanym złożeniu.</summary>
    private async Task<Result> KontrolaZlozeniaAsync(byte cel, DateOnly od, DateOnly @do, CancellationToken ct)
    {
        if (cel == CelZlozeniaJpk.NaZadanie)
        {
            return Result.Success();
        }

        if (JpkSupport.Dzis(time) <= @do)
        {
            return Error.BusinessRule("ryczalt.jpk_rok_trwa", $"Roczny JPK_EWP można wygenerować po zakończeniu roku {od.Year}.").WithArgs(("rok", od.Year));
        }

        var wyslane = (await pliki.WyslaneAsync(JpkEwpGenerator.KodRodzaju, od.Year, ct).ConfigureAwait(false))
            .Any(w => w.CelZlozenia != CelZlozeniaJpk.NaZadanie && w.DataOd == od && w.DataDo == @do);
        return (cel, wyslane) switch
        {
            (CelZlozeniaJpk.Zlozenie, true) => Error.BusinessRule("ryczalt.jpk_juz_zlozony", $"JPK_EWP za rok {od.Year} jest już oznaczony jako wysłany — użyj korekty.").WithArgs(("rok", od.Year)),
            (CelZlozeniaJpk.Korekta, false) => Error.BusinessRule("ryczalt.jpk_brak_zlozenia", $"Korekta wymaga wcześniej wysłanego JPK_EWP za rok {od.Year}.").WithArgs(("rok", od.Year)),
            _ => Result.Success(),
        };
    }
}

// ---------- Metadane ----------

internal sealed class GenerujJpkEwpMetadataProvider : IFieldMetadataProvider<GenerujJpkEwpDto>
{
    private const string Okres = "kpir.jpk.sekcja.okres";
    private const string Podatnik = "kpir.jpk.sekcja.podatnik";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<GenerujJpkEwpDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("jpk.generuj");
        var naZadanie = new FieldCondition("celZlozenia", "eq", ["0"]);
        return
        [
            new("celZlozenia", FieldTypes.Enum, "kpir.jpk.pole.cel_zlozenia", 10, Okres, Required: true, Editable: e,
                Options: [new("1", "kpir.jpk.cel.1"), new("2", "kpir.jpk.cel.2"), new("0", "kpir.jpk.cel.0")]),
            new("rok", FieldTypes.WholeNumber, "kpir.jpk.pole.rok", 20, Okres, Min: 2000m, Max: 2200m, Editable: e, RequiredWhen: new FieldCondition("celZlozenia", "ne", ["0"])),
            new("dataOd", FieldTypes.Date, "kpir.jpk.pole.data_od", 30, Okres, Editable: e, VisibleWhen: naZadanie),
            new("dataDo", FieldTypes.Date, "kpir.jpk.pole.data_do", 40, Okres, Editable: e, VisibleWhen: naZadanie),
            new("podatnik.imiePierwsze", FieldTypes.Text, "kpir.jpk.pole.imie", 50, Podatnik, MaxLength: 30, Editable: e),
            new("podatnik.nazwisko", FieldTypes.Text, "kpir.jpk.pole.nazwisko", 60, Podatnik, MaxLength: 81, Editable: e),
            new("podatnik.dataUrodzenia", FieldTypes.Date, "kpir.jpk.pole.data_urodzenia", 70, Podatnik, Editable: e),
            new("podatnik.kodUrzedu", FieldTypes.Text, "kpir.jpk.pole.kod_urzedu", 80, Podatnik, MinLength: 4, MaxLength: 4, Pattern: "^[0-9]{4}$", Editable: e),
            new("podatnik.kasowyPit", FieldTypes.Boolean, "kpir.jpk.pole.kasowy_pit", 90, Podatnik, Editable: e),
        ];
    }
}

internal sealed class GenerujJpkEwpUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<GenerujJpkEwpDto>(katalog)
{
    public const string Zasob = "ryczalt.jpk.generowanie";

    public override string Klucz => Zasob;

    public override string Nazwa => "JPK_EWP — generowanie";

    public override string WymaganeUprawnienie => "jpk.odczyt";
}

[RequiresPermission("jpk.odczyt")]
[AllowApiKey]
public sealed record MetadaneGenerowaniaJpkEwp : IQuery<JpkPkpirMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneGenerowaniaJpkEwpHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, IDanePodatnikaQueries profil)
    : IRequestHandler<MetadaneGenerowaniaJpkEwp, Result<JpkPkpirMetadaneFormularza>>
{
    public async Task<Result<JpkPkpirMetadaneFormularza>> Handle(MetadaneGenerowaniaJpkEwp request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var zProfilu = await profil.KompletneAsync(cancellationToken).ConfigureAwait(false);
        var pola = katalog.Fields(new FormMetadataContext<GenerujJpkEwpDto>(null, new ActionContext(efektywne?.Codes ?? new HashSet<string>())));
        var (widoczne, uklad) = await uklady.ZastosujFormularzAsync(
            GenerujJpkEwpUklad.Zasob, zProfilu ? [.. pola.Where(f => f.Name == "podatnik.kasowyPit" || !f.Name.StartsWith("podatnik.", StringComparison.Ordinal))] : pola, cancellationToken).ConfigureAwait(false);
        return new JpkPkpirMetadaneFormularza(widoczne, uklad, zProfilu);
    }
}
