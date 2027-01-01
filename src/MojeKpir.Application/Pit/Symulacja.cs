using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zus;

namespace MojeKpir.Application.Pit;

public interface IScenariuszPitRepository
{
    void Add(ScenariuszPit scenariusz);

    void Remove(ScenariuszPit scenariusz);

    Task<ScenariuszPit?> GetAsync(ScenariuszPitId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<ScenariuszPit>> ListAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Porównanie form na założeniach rocznych. <see cref="MiesiaceKsiegi"/> — z ilu pełnych miesięcy księgi pochodzą kwoty (0, gdy podał je użytkownik),
/// <see cref="Prognoza"/> — czy resztę roku przyjęto proporcjonalnie. <see cref="Formy"/> od najniższego obciążenia.
/// </summary>
public sealed record SymulacjaPitDto(
    int Rok, decimal Przychod, decimal Koszty, int MiesiaceKsiegi, bool Prognoza, decimal SkladkiSpoleczne, decimal Fundusze, IReadOnlyList<WynikFormyPit> Formy,
    IReadOnlyList<string> Zalozenia, IReadOnlyList<string> Ostrzezenia, string Zastrzezenie);

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record SymulujFormyOpodatkowania(ZalozeniaSymulacjiPit Zalozenia) : IQuery<SymulacjaPitDto>, ITenantScoped;

public sealed class SymulujFormyOpodatkowaniaValidator : AbstractValidator<SymulujFormyOpodatkowania>
{
    public SymulujFormyOpodatkowaniaValidator(IEnumerable<IWariantSkladekSpolecznych> warianty) =>
        RuleFor(x => x.Zalozenia).SetValidator(new ZalozeniaSymulacjiPitValidator(warianty)).OverridePropertyName(string.Empty);
}

public sealed class ZalozeniaSymulacjiPitValidator : AbstractValidator<ZalozeniaSymulacjiPit>
{
    public ZalozeniaSymulacjiPitValidator(IEnumerable<IWariantSkladekSpolecznych> warianty)
    {
        RuleFor(x => x.Rok).InclusiveBetween(2000, 2200).OverridePropertyName("rok");
        RuleFor(x => x.Przychod).Must(Kwota).OverridePropertyName("przychod").WithMessage("Podaj kwotę od zera, z dokładnością do groszy.");
        RuleFor(x => x.Koszty).Must(Kwota).OverridePropertyName("koszty").WithMessage("Podaj kwotę od zera, z dokładnością do groszy.");
        RuleFor(x => x.Straty).Must(Kwota).OverridePropertyName("straty").WithMessage("Podaj kwotę od zera, z dokładnością do groszy.");
        RuleFor(x => x.OdliczeniaOdDochodu).Must(Kwota).OverridePropertyName("odliczeniaOdDochodu").WithMessage("Podaj kwotę od zera, z dokładnością do groszy.");
        RuleFor(x => x.OdliczeniaOdPodatku).Must(Kwota).OverridePropertyName("odliczeniaOdPodatku").WithMessage("Podaj kwotę od zera, z dokładnością do groszy.");
        RuleFor(x => x.WariantZus).Must(w => w is null || SymulatorPit.Dostepne(warianty).Any(x => x.Kod == w)).OverridePropertyName("wariantZus").WithMessage("Nieznany wariant składek.");
        RuleFor(x => x.UdzialDrugiejStawki).Must(u => u is > 0m and < 100m).When(x => x.DrugaStawkaRyczaltu is not null)
            .OverridePropertyName("udzialDrugiejStawki").WithMessage("Podaj udział drugiej stawki między 0 a 100%.");
        RuleFor(x => x.DrugaStawkaRyczaltu).Must((x, d) => d is null || (x.StawkaRyczaltu is not null && d != x.StawkaRyczaltu))
            .OverridePropertyName("drugaStawkaRyczaltu").WithMessage("Druga stawka musi być inna niż główna.");
    }

    private static bool Kwota(decimal? kwota) => kwota is null || (kwota >= 0m && kwota <= WplataPit.MaksymalnaKwota && decimal.Round(kwota.Value, 2) == kwota);
}

/// <summary>Zbiera dane roku (księga, składki, zasady) i liczy każdą formę z rejestru; niczego nie zapisuje.</summary>
public sealed class SymulatorPit(LiczenieZus zus, IRuleSetResolver reguly, IEnumerable<IFormaSymulacjiPit> formy, IBusinessCalendar kalendarz, ITranslator translator)
{
    private const string KwotyPoprzedniegoRoku = "pit.symulacja.kwoty_poprzedniego_roku";

    /// <summary>Warianty, które mogą trwać cały rok.</summary>
    internal static IEnumerable<IWariantSkladekSpolecznych> Dostepne(IEnumerable<IWariantSkladekSpolecznych> warianty) => warianty.Where(w => !w.ZwolnionyZOplacania);

    /// <summary>Dane i zasady roku gotowe do rachunku — wspólne dla porównania form i symulacji zakupu.</summary>
    internal sealed record Przygotowane(DaneSymulacjiPit Dane, ZasadySymulacjiPit Zasady, int MiesiaceKsiegi, bool Prognoza, IReadOnlyList<string> Ostrzezenia);

    internal async Task<Result<Przygotowane>> PrzygotujAsync(ZalozeniaSymulacjiPit z, CancellationToken ct)
    {
        var ostrzezenia = new List<string>();
        var kwoty = (z.Przychod, z.Koszty);
        var miesiaceKsiegi = 0;
        var prognoza = false;
        if (z.Przychod is null || z.Koszty is null)
        {
            if (await zus.PrognozaRokuAsync(z.Rok, kalendarz.Today(), ct).ConfigureAwait(false) is { } p)
            {
                kwoty = (z.Przychod ?? p.Przychod, z.Koszty ?? p.Koszty);
                miesiaceKsiegi = p.MiesiaceKsiegi;
                prognoza = p.MiesiaceKsiegi < p.MiesiaceDzialalnosci;
            }
            else
            {
                var bledy = new Dictionary<string, string[]>();
                foreach (var (pole, brak) in new[] { ("przychod", z.Przychod is null), ("koszty", z.Koszty is null) })
                {
                    if (brak)
                    {
                        bledy[pole] = [translator.T("pit.symulacja.brak_danych")];
                    }
                }

                return Error.Validation("pit.symulacja_niepoprawna", "Założenia symulacji są niepoprawne.", bledy);
            }
        }

        var skladki = await zus.SkladkiRokuAsync(z.Rok, z.WariantZus, ct).ConfigureAwait(false);
        if (skladki.IsFailure)
        {
            return skladki.Error;
        }

        ostrzezenia.AddRange(skladki.Value.Ostrzezenia);
        var koniec = new DateOnly(z.Rok, 12, 31);
        var skala = await RegulaAsync(PitRuleKeys.Skala, koniec, ostrzezenia, ct).ConfigureAwait(false);
        var liniowy = await RegulaAsync(PitRuleKeys.Liniowy, koniec, ostrzezenia, ct).ConfigureAwait(false);
        var limit = await RegulaAsync(PitRuleKeys.LimitZdrowotnej, koniec, ostrzezenia, ct).ConfigureAwait(false);
        var ryczalt = await RegulaAsync(z => z.Ryczalt(), koniec, ostrzezenia, ct).ConfigureAwait(false);
        var zdrowotna = await RegulaAsync(ZusRuleKeys.Zdrowotna, koniec, ostrzezenia, ct).ConfigureAwait(false);
        var zdrowotnaRyczalt = await RegulaAsync(ZusRuleKeys.ZdrowotnaRyczalt, koniec, z.StawkaRyczaltu is null ? [] : ostrzezenia, ct).ConfigureAwait(false);
        foreach (var blad in new[] { skala.Blad, liniowy.Blad, limit.Blad, ryczalt.Blad, zdrowotna.Blad, zdrowotnaRyczalt.Blad })
        {
            if (blad is not null)
            {
                return blad;
            }
        }

        var nieznana = new[] { ("stawkaRyczaltu", z.StawkaRyczaltu), ("drugaStawkaRyczaltu", z.DrugaStawkaRyczaltu) }
            .Where(s => s.Item2 is not null && ryczalt.Wartosc!.Stawki.All(x => x.Kod != s.Item2)).Select(s => s.Item1).ToList();
        if (nieznana.Count > 0)
        {
            return Error.Validation(
                "pit.symulacja_niepoprawna", "Założenia symulacji są niepoprawne.", nieznana.ToDictionary(n => n, _ => new[] { translator.T("pit.symulacja.nieznana_stawka") }));
        }

        var udzial = z.DrugaStawkaRyczaltu is null ? 0m : z.UdzialDrugiejStawki!.Value;
        IReadOnlyList<UdzialStawki> stawki = z.StawkaRyczaltu is null ? []
            : z.DrugaStawkaRyczaltu is null ? [new(z.StawkaRyczaltu, 100m)] : [new(z.StawkaRyczaltu, 100m - udzial), new(z.DrugaStawkaRyczaltu, udzial)];
        var dane = new DaneSymulacjiPit(
            kwoty.Item1!.Value, kwoty.Item2!.Value, skladki.Value.Spoleczne, skladki.Value.Fundusze, skladki.Value.Miesiace, z.Straty ?? 0m, z.OdliczeniaOdDochodu ?? 0m,
            z.OdliczeniaOdPodatku ?? 0m, stawki);
        var zasady = new ZasadySymulacjiPit(new ZasadyPit(skala.Wartosc!, liniowy.Wartosc!, limit.Wartosc), ryczalt.Wartosc!, new ZasadyZdrowotnej(zdrowotna.Wartosc, zdrowotnaRyczalt.Wartosc));
        return new Przygotowane(dane, zasady, miesiaceKsiegi, prognoza, ostrzezenia);
    }

    internal async Task<Result<SymulacjaPitDto>> ObliczAsync(ZalozeniaSymulacjiPit z, CancellationToken ct)
    {
        var p = await PrzygotujAsync(z, ct).ConfigureAwait(false);
        if (p.IsFailure)
        {
            return p.Error;
        }

        var (dane, zasady, miesiaceKsiegi, prognoza, _) = p.Value;
        var stawki = dane.StawkiRyczaltu;
        List<string> ostrzezenia = [.. p.Value.Ostrzezenia];
        if (stawki.Count == 0)
        {
            ostrzezenia.Add("pit.symulacja.wybierz_stawke");
        }

        var wyniki = formy.Where(f => !f.OdPrzychodu || stawki.Count > 0).Select(f => f.Oblicz(dane, zasady)).OrderBy(w => w.Obciazenie).ThenBy(w => w.Forma, StringComparer.Ordinal).ToList();
        return new SymulacjaPitDto(
            z.Rok, dane.Przychod, dane.Koszty, miesiaceKsiegi, prognoza, dane.SkladkiSpoleczne, dane.Fundusze, wyniki,
            ["pit.symulacja.zalozenie.skladki_zaplacone", "pit.symulacja.zalozenie.koszty_bez_zus", "pit.symulacja.zalozenie.bez_remanentu", "pit.symulacja.zalozenie.bez_malzonka"],
            [.. ostrzezenia.Distinct()], translator.T("pit.symulacja.zastrzezenie"));
    }

    /// <summary>Kwoty na nowy rok są ogłaszane z opóźnieniem — do tego czasu liczymy z poprzednich i ostrzegamy.</summary>
    private Task<(T? Wartosc, Error? Blad)> RegulaAsync<T>(RuleKey<T> klucz, DateOnly dzien, List<string> ostrzezenia, CancellationToken ct)
        where T : class => RegulaAsync(z => z.Get(klucz), dzien, ostrzezenia, ct);

    private async Task<(T? Wartosc, Error? Blad)> RegulaAsync<T>(Func<IRuleSet, Result<T>> odczyt, DateOnly dzien, List<string> ostrzezenia, CancellationToken ct)
        where T : class
    {
        var r = odczyt(await reguly.ForAsync(dzien, ct).ConfigureAwait(false));
        if (r.IsSuccess)
        {
            return (r.Value, null);
        }

        var poprzednia = odczyt(await reguly.ForAsync(dzien.AddYears(-1), ct).ConfigureAwait(false));
        if (poprzednia.IsFailure)
        {
            return (null, r.Error);
        }

        ostrzezenia.Add(KwotyPoprzedniegoRoku);
        return (poprzednia.Value, null);
    }
}

internal sealed class SymulujFormyOpodatkowaniaHandler(SymulatorPit symulator) : IRequestHandler<SymulujFormyOpodatkowania, Result<SymulacjaPitDto>>
{
    public Task<Result<SymulacjaPitDto>> Handle(SymulujFormyOpodatkowania request, CancellationToken cancellationToken) => symulator.ObliczAsync(request.Zalozenia, cancellationToken);
}

// ---------- Scenariusze ----------

public sealed record ScenariuszPitDto(Guid Id, string Nazwa, ZalozeniaSymulacjiPit Zalozenia, DateTimeOffset UtworzonoO)
{
    internal static ScenariuszPitDto Z(ScenariuszPit s) => new(s.Id.Value, s.Nazwa, s.Zalozenia, s.UtworzonoO);
}

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record ListaScenariuszyPit : IQuery<CursorPage<ScenariuszPitDto>>, ITenantScoped;

internal sealed class ListaScenariuszyPitHandler(IScenariuszPitRepository scenariusze) : IRequestHandler<ListaScenariuszyPit, Result<CursorPage<ScenariuszPitDto>>>
{
    public async Task<Result<CursorPage<ScenariuszPitDto>>> Handle(ListaScenariuszyPit request, CancellationToken cancellationToken) =>
        new CursorPage<ScenariuszPitDto>([.. (await scenariusze.ListAsync(cancellationToken).ConfigureAwait(false)).Select(ScenariuszPitDto.Z)], null);
}

public sealed record ScenariuszPitDane(string Nazwa, ZalozeniaSymulacjiPit Zalozenia);

[RequiresPermission("pit.symulacja")]
[AllowApiKey]
public sealed record ZapiszScenariuszPit(ScenariuszPitDane Dane) : ICommand<ScenariuszPitDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => "pit-scenariusz";

    string IAuditSubject.ResourceId => Dane.Nazwa ?? string.Empty;
}

public sealed class ZapiszScenariuszPitValidator : AbstractValidator<ZapiszScenariuszPit>
{
    public ZapiszScenariuszPitValidator(IEnumerable<IWariantSkladekSpolecznych> warianty) =>
        RuleFor(x => x.Dane.Zalozenia).NotNull().SetValidator(new ZalozeniaSymulacjiPitValidator(warianty)).OverridePropertyName("zalozenia");
}

internal sealed class ZapiszScenariuszPitHandler(IScenariuszPitRepository scenariusze, ITenantContext tenant, IIdGenerator ids, TimeProvider time)
    : IRequestHandler<ZapiszScenariuszPit, Result<ScenariuszPitDto>>
{
    public Task<Result<ScenariuszPitDto>> Handle(ZapiszScenariuszPit request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return Task.FromResult<Result<ScenariuszPitDto>>(TenancyErrors.NoTenant);
        }

        var s = ScenariuszPit.Utworz(new ScenariuszPitId(ids.NewId()), tenantId, request.Dane.Nazwa, request.Dane.Zalozenia, time.GetUtcNow());
        if (s.IsFailure)
        {
            return Task.FromResult<Result<ScenariuszPitDto>>(s.Error);
        }

        scenariusze.Add(s.Value);
        return Task.FromResult<Result<ScenariuszPitDto>>(ScenariuszPitDto.Z(s.Value));
    }
}

[RequiresPermission("pit.symulacja")]
public sealed record UsunScenariuszPit(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "pit-scenariusz";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunScenariuszPitHandler(IScenariuszPitRepository scenariusze) : IRequestHandler<UsunScenariuszPit, Result>
{
    public async Task<Result> Handle(UsunScenariuszPit request, CancellationToken cancellationToken)
    {
        if (await scenariusze.GetAsync(new ScenariuszPitId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return Error.NotFound("pit.scenariusz_nie_istnieje", "Scenariusz nie istnieje.");
        }

        scenariusze.Remove(s);
        return Result.Success();
    }
}

// ---------- Metadane ----------

/// <summary>Formularz założeń. Stawki ryczałtu to dane reguł, dlatego opcje dokłada handler metadanych.</summary>
internal sealed class ZalozeniaSymulacjiPitFormularz(IEnumerable<IWariantSkladekSpolecznych> warianty) : IFieldMetadataProvider<ZalozeniaSymulacjiPit>
{
    private const string Kwoty = "pit.sekcja.symulacja_kwoty";
    private const string Formy = "pit.sekcja.symulacja_formy";
    private const string Odliczenia = "pit.sekcja.odliczenia";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZalozeniaSymulacjiPit> context) =>
    [
        new("rok", FieldTypes.WholeNumber, "pit.pole.rok", 10, Kwoty, Required: true, Min: 2000m, Max: 2200m),
        new("przychod", FieldTypes.Money, "pit.pole.przychod_roczny", 20, Kwoty, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new("koszty", FieldTypes.Money, "pit.pole.koszty_roczne", 30, Kwoty, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new(
            "wariantZus", FieldTypes.Enum, "pit.pole.wariant_zus", 40, Formy,
            Options: [.. SymulatorPit.Dostepne(warianty).OrderBy(w => w.Priorytet).Select(w => new FieldOption(w.Kod, $"pit.symulacja.wariant.{w.Kod}"))]),
        new("stawkaRyczaltu", FieldTypes.Enum, "pit.pole.stawka_ryczaltu", 50, Formy),
        new("drugaStawkaRyczaltu", FieldTypes.Enum, "pit.pole.druga_stawka_ryczaltu", 60, Formy),
        new("udzialDrugiejStawki", FieldTypes.DecimalNumber, "pit.pole.udzial_drugiej_stawki", 70, Formy, Min: 0m, Max: 100m),
        new("straty", FieldTypes.Money, "pit.pole.straty", 80, Odliczenia, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new("odliczeniaOdDochodu", FieldTypes.Money, "pit.pole.odliczenia_od_dochodu", 90, Odliczenia, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new("odliczeniaOdPodatku", FieldTypes.Money, "pit.pole.odliczenia_od_podatku", 100, Odliczenia, Min: 0m, Max: WplataPit.MaksymalnaKwota),
    ];
}

internal sealed class PitSymulacjaUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ZalozeniaSymulacjiPit>(katalog)
{
    public const string KluczUkladu = "pit.symulacja";

    public override string Klucz => KluczUkladu;

    public override string Nazwa => "Symulator form opodatkowania — formularz";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneSymulacjiPit : IQuery<PitMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneSymulacjiPitHandler(
    ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, IRuleSetResolver reguly, IBusinessCalendar kalendarz, ITranslator translator)
    : IRequestHandler<MetadaneSymulacjiPit, Result<PitMetadaneFormularza>>
{
    public async Task<Result<PitMetadaneFormularza>> Handle(MetadaneSymulacjiPit request, CancellationToken cancellationToken)
    {
        var ryczalt = (await reguly.ForAsync(kalendarz.Today(), cancellationToken).ConfigureAwait(false)).Ryczalt();
        IReadOnlyList<FieldOption> stawki = ryczalt.IsFailure ? [] : [.. ryczalt.Value.Stawki.Select(s => new FieldOption(s.Kod, translator.T($"pit.ryczalt.{s.Kod}")))];
        var kontekst = new Abstractions.Actions.ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            PitSymulacjaUklad.KluczUkladu,
            [
                .. catalog.Fields(new FormMetadataContext<ZalozeniaSymulacjiPit>(null, kontekst))
                    .Select(p => p.Name is "stawkaRyczaltu" or "drugaStawkaRyczaltu" ? p with { Options = stawki } : p),
            ],
            cancellationToken).ConfigureAwait(false);
        return new PitMetadaneFormularza(pola, uklad);
    }
}
