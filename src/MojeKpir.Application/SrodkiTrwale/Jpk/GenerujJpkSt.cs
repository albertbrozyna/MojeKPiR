using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Jpk;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Firmy;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Identyfikatory;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.SrodkiTrwale.Jpk;

/// <summary>Zlecenie JPK_ST: cel 1/2 (roczny) wymaga <c>rok</c>; cel 0 (na żądanie) — <c>rok</c> albo <c>dataOd</c> i <c>dataDo</c> w obrębie jednego roku.</summary>
public sealed record GenerujJpkStDto(byte CelZlozenia, int? Rok, DateOnly? DataOd = null, DateOnly? DataDo = null, PodatnikJpkDto? Podatnik = null);

/// <summary>Generuje, waliduje XSD i archiwizuje plik JPK_ST z ewidencji środków trwałych i WNiP (ADR-096).</summary>
[RequiresPermission("jpk.generuj")]
public sealed record GenerujJpkSt(GenerujJpkStDto Dane) : ICommand<WynikGenerowaniaJpkDto>, ITenantScoped, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }
}

public sealed class GenerujJpkStValidator : AbstractValidator<GenerujJpkSt>
{
    public GenerujJpkStValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new GenerujJpkStDtoValidator());
}

public sealed class GenerujJpkStDtoValidator : AbstractValidator<GenerujJpkStDto>
{
    public GenerujJpkStDtoValidator()
    {
        RuleFor(x => x.CelZlozenia).Must(CelZlozeniaJpk.Poprawny).WithErrorCode("kpir.jpk_cel").WithMessage("Cel złożenia: 0 (na żądanie), 1 (złożenie) lub 2 (korekta).");
        RuleFor(x => x).Must(MaPoprawnyOkres).WithName("okres").WithErrorCode("kpir.jpk_okres")
            .WithMessage("Podaj rok (roczny JPK: cel 1 lub 2) albo rok lub daty od–do w obrębie jednego roku (cel 0).");
        RuleFor(x => x.Podatnik).SetValidator(new PodatnikJpkDtoValidator()!);
    }

    private static bool MaPoprawnyOkres(GenerujJpkStDto d)
    {
        var rok = d.Rok is >= 2000 and <= 2200 && d.DataOd is null && d.DataDo is null;
        return rok || (d.CelZlozenia == CelZlozeniaJpk.NaZadanie && d.Rok is null && d.DataOd is { } od && d.DataDo is { } @do
            && od <= @do && od.Year == @do.Year && od.Year is >= 2000 and <= 2200);
    }
}

internal sealed class GenerujJpkStHandler(
    IEnumerable<IJpkGenerator> generatory, IJpkSchemaValidator walidator, IPlikJpkRepository pliki, ArchiwizowanieJpk archiwum, DanePodatnikaJpk profil, TimeProvider time)
    : IRequestHandler<GenerujJpkSt, Result<WynikGenerowaniaJpkDto>>
{
    public async Task<Result<WynikGenerowaniaJpkDto>> Handle(GenerujJpkSt request, CancellationToken cancellationToken)
    {
        var dane = request.Dane;
        var generator = generatory.FirstOrDefault(g => g.Rodzaj == JpkStGenerator.KodRodzaju);
        if (generator is null || !walidator.Obsluguje(generator.KodSchematu))
        {
            return Error.BusinessRule("jpk.rodzaj_nieobslugiwany", "Rodzaj JPK nie jest obsługiwany.").WithArgs(("rodzaj", JpkStGenerator.KodRodzaju));
        }

        var (od, @do) = dane.DataOd is { } o && dane.DataDo is { } d ? (o, d) : (new DateOnly(dane.Rok!.Value, 1, 1), new DateOnly(dane.Rok.Value, 12, 31));
        var kontrola = await KontrolaZlozeniaAsync(dane.CelZlozenia, od, @do, cancellationToken).ConfigureAwait(false);
        if (kontrola.IsFailure)
        {
            return kontrola.Error;
        }

        var podatnik = await profil.PodatnikAsync(dane.Podatnik, false, @do, cancellationToken).ConfigureAwait(false);
        if (podatnik.IsFailure)
        {
            return podatnik.Error;
        }

        var zadanie = new ZadanieJpk(od, @do, dane.CelZlozenia, podatnik.Value, 0m);
        var wynik = await generator.GenerujAsync(zadanie, cancellationToken).ConfigureAwait(false);
        return wynik.IsFailure
            ? wynik.Error
            : await archiwum.ZapiszAsync(generator, zadanie, wynik.Value, "st.jpk_niezgodny_z_xsd", cancellationToken).ConfigureAwait(false);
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
            return Error.BusinessRule("st.jpk_rok_trwa", $"Roczny JPK_ST można wygenerować po zakończeniu roku {od.Year}.").WithArgs(("rok", od.Year));
        }

        var wyslane = (await pliki.WyslaneAsync(JpkStGenerator.KodRodzaju, od.Year, ct).ConfigureAwait(false))
            .Any(w => w.CelZlozenia != CelZlozeniaJpk.NaZadanie && w.DataOd == od && w.DataDo == @do);
        return (cel, wyslane) switch
        {
            (CelZlozeniaJpk.Zlozenie, true) => Error.BusinessRule("st.jpk_juz_zlozony", $"JPK_ST za rok {od.Year} jest już oznaczony jako wysłany — użyj korekty.").WithArgs(("rok", od.Year)),
            (CelZlozeniaJpk.Korekta, false) => Error.BusinessRule("st.jpk_brak_zlozenia", $"Korekta wymaga wcześniej wysłanego JPK_ST za rok {od.Year}.").WithArgs(("rok", od.Year)),
            _ => Result.Success(),
        };
    }
}

/// <summary>Generator JPK_ST (1) w rejestrze <see cref="IJpkGenerator"/>: karty ewidencji według stanu na koniec okresu.</summary>
internal sealed class JpkStGenerator(IRuleSetResolver reguly, IFirmaRepository firmy, ISrodekTrwalyRepository srodki, TimeProvider time) : IJpkGenerator
{
    public const string KodRodzaju = "ST";

    /// <summary>Tyle kart najwyżej zwraca <see cref="ISrodekTrwalyRepository.ListAsync"/>; pełna lista mogłaby być ucięta.</summary>
    private const int LimitEwidencji = 5000;

    public string Rodzaj => KodRodzaju;

    public string KodSchematu => "ST/1";

    public async Task<Result<WynikGeneracjiJpk>> GenerujAsync(ZadanieJpk zadanie, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zadanie);
        var zestaw = await reguly.ForAsync(zadanie.DataDo, cancellationToken).ConfigureAwait(false);
        var regula = zestaw.Get(JpkStRuleKeys.Jpk);
        if (regula.IsFailure)
        {
            return regula.Error;
        }

        var firma = await firmy.GetAsync(cancellationToken).ConfigureAwait(false);
        if (firma?.Nip is not { } nipTekst || Nip.Create(nipTekst) is not { IsSuccess: true } nip)
        {
            return Error.BusinessRule("st.jpk_brak_nip", "Profil firmy nie ma NIP — uzupełnij dane firmy przed wygenerowaniem JPK_ST.");
        }

        var karty = await srodki.ListAsync(null, cancellationToken).ConfigureAwait(false);
        if (karty.Count >= LimitEwidencji)
        {
            return Error.BusinessRule("st.jpk_za_duzo", "Ewidencja przekracza limit pozycji — plik nie objąłby wszystkich.").WithArgs(("limit", LimitEwidencji));
        }

        // O formie całego pliku decyduje ostatni dzień okresu, tak samo jak w rozliczeniu rocznym (ADR-038).
        var wykaz = zestaw.Get(JpkStRuleKeys.Wykaz) is { IsSuccess: true, Value: var w } && firma.NaDzien(RodzajUstawienia.FormaOpodatkowania, zadanie.DataDo)?.Wartosc == w.Forma ? w : null;
        var (wiersze, ostrzezenia) = WierszeEwidencji.Zbuduj(karty, regula.Value, zadanie.DataOd, zadanie.DataDo, wykaz is not null);
        if (wiersze.Count == 0)
        {
            return Error.BusinessRule("st.jpk_pusta_ewidencja", "Ewidencja nie ma w tym okresie żadnego środka trwałego ani WNiP.");
        }

        if (zadanie.CelZlozenia != CelZlozeniaJpk.NaZadanie && zestaw.Get(ZwolnienieJpkStRuleKeys.Zwolnienie) is { IsSuccess: true, Value: var zwolnienie })
        {
            ostrzezenia =
            [
                new OstrzezenieJpk(
                    "jpk.ostrzezenie.st_zwolnienie",
                    new Dictionary<string, object?> { ["rok"] = zadanie.DataDo.Year, ["podstawa"] = wykaz is null ? zwolnienie.Ewidencja : zwolnienie.Wykaz }),
                .. ostrzezenia,
            ];
        }

        var (email, telefon) = (KontaktJpk.Email(firma.Email), KontaktJpk.Telefon(firma.Telefon));
        var pominieto = (!string.IsNullOrWhiteSpace(firma.Email) && email is null) || (!string.IsNullOrWhiteSpace(firma.Telefon) && telefon is null);
        return JpkStBudowniczy.Zbuduj(
            regula.Value, new NaglowekSt(nip.Value.Value, email, telefon, zadanie.Podatnik, zadanie.CelZlozenia, zadanie.DataOd, zadanie.DataDo, time.GetUtcNow()), wiersze, wykaz) with
        {
            Ostrzezenia = pominieto ? [.. ostrzezenia, new OstrzezenieJpk("jpk.ostrzezenie.pominieto_kontakt")] : ostrzezenia,
        };
    }
}

// ---------- Metadane ----------

internal sealed class GenerujJpkStMetadataProvider : IFieldMetadataProvider<GenerujJpkStDto>
{
    private const string Okres = "kpir.jpk.sekcja.okres";
    private const string Podatnik = "kpir.jpk.sekcja.podatnik";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<GenerujJpkStDto> context)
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
        ];
    }
}

internal sealed class GenerujJpkStUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<GenerujJpkStDto>(katalog)
{
    public const string Zasob = "st.jpk.generowanie";

    public override string Klucz => Zasob;

    public override string Nazwa => "JPK_ST — generowanie";

    public override string WymaganeUprawnienie => "jpk.odczyt";
}

[RequiresPermission("jpk.odczyt")]
[AllowApiKey]
public sealed record MetadaneGenerowaniaJpkSt : IQuery<JpkPkpirMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneGenerowaniaJpkStHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, IDanePodatnikaQueries profil)
    : IRequestHandler<MetadaneGenerowaniaJpkSt, Result<JpkPkpirMetadaneFormularza>>
{
    public async Task<Result<JpkPkpirMetadaneFormularza>> Handle(MetadaneGenerowaniaJpkSt request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var zProfilu = await profil.KompletneAsync(cancellationToken).ConfigureAwait(false);
        var pola = katalog.Fields(new FormMetadataContext<GenerujJpkStDto>(null, new ActionContext(efektywne?.Codes ?? new HashSet<string>())));
        var (widoczne, uklad) = await uklady.ZastosujFormularzAsync(
            GenerujJpkStUklad.Zasob, zProfilu ? [.. pola.Where(f => !f.Name.StartsWith("podatnik.", StringComparison.Ordinal))] : pola, cancellationToken).ConfigureAwait(false);
        return new JpkPkpirMetadaneFormularza(widoczne, uklad, zProfilu);
    }
}
