using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir;

/// <summary>Zasoby układów interfejsu księgi (ADR-062): lista zapisów i formularz zapisu do bufora.</summary>
public static class KpirUklady
{
    public const string Lista = "kpir.lista";
    public const string Formularz = "kpir.formularz";
}

/// <summary>
/// Wzór księgi i słownik podstaw dowodu wewnętrznego obowiązujące w dniu, dla którego budowane są metadane bieżącego żądania.
/// Dostawcy metadanych są synchroniczni, więc dane reguł doładowuje <see cref="ZaladujAsync"/> (handler albo <see cref="IUkladZasob"/>) — wzór pochodzi
/// z danych (reguła <c>kpir.wzor</c>), nie z kodu.
/// </summary>
public sealed class KpirWzorKontekst(IRuleSetResolver reguly, TimeProvider time)
{
    public WzorKpir? Wzor { get; private set; }

    public IReadOnlyList<PodstawaDowoduWewnetrznego> Podstawy { get; private set; } = [];

    public DateOnly NaDzien { get; private set; }

    public async Task<Result> ZaladujAsync(DateOnly? naDzien, CancellationToken cancellationToken)
    {
        NaDzien = naDzien ?? DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, NaDzien, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            Wzor = null;
            return wzor.Error;
        }

        Wzor = wzor.Value;
        var podstawy = (await reguly.ForAsync(NaDzien, cancellationToken).ConfigureAwait(false)).Get(KpirRuleKeys.PodstawyDowoduWewnetrznego);
        Podstawy = podstawy.IsSuccess ? podstawy.Value : [];
        return Result.Success();
    }
}

internal static class KpirPolaFormularza
{
    public const string DataZdarzenia = "dataZdarzenia";
    public const string Zbiorczy = "zbiorczy";
    public const string KodKraju = "kodKrajuIdentyfikatora";
    public const string Podstawa = "podstawaDowoduWewnetrznego";

    public static string Tekst(string kod) => $"teksty.{kod}";

    public static string Kwota(string kod) => $"kwoty.{kod}";

    public static string DanaDowodu(string klucz) => $"daneDowoduWewnetrznego.{klucz}";

    public static string EtykietaPola(string kod) => $"kpir.pole.{kod}";

    public static string EtykietaGrupy(GrupaPolaKpir grupa) => $"kpir.grupa.{grupa.ToString().ToLowerInvariant()}";

    /// <summary>Pola zapisu liczone przez domenę (Lp, sumy) nie są edytowane w formularzu.</summary>
    public static bool Edytowalne(PoleKpir pole) => pole.Rodzaj != RodzajPolaKpir.LiczbaPorzadkowa && pole.SumaZ is not { Count: > 0 };
}

/// <summary>Pola formularza zapisu do bufora wg wzoru obowiązującego w dniu — kolejność i etykiety z wzoru, ograniczenia zgodne z domeną.</summary>
internal sealed class KpirFormularzMetadataProvider(KpirWzorKontekst kontekst) : IFieldMetadataProvider<WpisKpirDto>
{
    private const string SekcjaDowodWewnetrzny = "kpir.sekcja.dowod_wewnetrzny";
    private const int Krok = 10;

    private static readonly FieldCondition NieZbiorczy = new(KpirPolaFormularza.Zbiorczy, "ne", ["true"]);

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WpisKpirDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (kontekst.Wzor is not { } wzor)
        {
            yield break;
        }

        var edytowalne = context.Permissions.Has("kpir.edycja");
        var identyfikator = wzor.Pola.FirstOrDefault(p => p.Rodzaj == RodzajPolaKpir.IdentyfikatorPodatkowy);

        FieldMetadata F(
            string name, string type, string label, int order, string section, bool required = false, int? maxLength = null, decimal? min = null, decimal? max = null,
            IReadOnlyList<FieldOption>? options = null, FieldCondition? visibleWhen = null, FieldCondition? requiredWhen = null) =>
            new(name, type, label, order, section, required, null, maxLength, min, max, null, options, null, true, edytowalne, visibleWhen, requiredWhen);

        var data = wzor.Pola.First(p => p.Rodzaj == RodzajPolaKpir.Data);
        yield return F(KpirPolaFormularza.DataZdarzenia, FieldTypes.Date, KpirPolaFormularza.EtykietaPola(data.Kod), Krok, KpirPolaFormularza.EtykietaGrupy(data.Grupa), required: true);
        yield return F(KpirPolaFormularza.Zbiorczy, FieldTypes.Boolean, "kpir.pole.zbiorczy", 2 * Krok, KpirPolaFormularza.EtykietaGrupy(data.Grupa));

        foreach (var pole in wzor.Pola.Where(KpirPolaFormularza.Edytowalne).Where(p => p.Rodzaj != RodzajPolaKpir.Data))
        {
            var kolejnosc = (100 * pole.Kolumna) + (pole.Rodzaj == RodzajPolaKpir.Kwota ? 0 : 1);
            var sekcja = KpirPolaFormularza.EtykietaGrupy(pole.Grupa);
            var etykieta = KpirPolaFormularza.EtykietaPola(pole.Kod);
            var warunek = pole.PustyDlaZapisowZbiorczych ? NieZbiorczy : null;
            if (pole.Rodzaj == RodzajPolaKpir.Kwota)
            {
                yield return F(KpirPolaFormularza.Kwota(pole.Kod), FieldTypes.Money, etykieta, kolejnosc, sekcja, min: -WpisKpir.MaksymalnaKwota, max: WpisKpir.MaksymalnaKwota);
                continue;
            }

            var limit = pole.Rodzaj switch
            {
                RodzajPolaKpir.NumerKsef => WpisKpir.MaksymalnaDlugoscNumeruKsef,
                RodzajPolaKpir.IdentyfikatorPodatkowy => WpisKpir.MaksymalnaDlugoscIdentyfikatora,
                _ => WpisKpir.MaksymalnaDlugoscTekstu,
            };
            var opis = pole is { Rodzaj: RodzajPolaKpir.Tekst, Grupa: GrupaPolaKpir.Opis };
            var typ = pole.Rodzaj == RodzajPolaKpir.Tekst && (pole.Grupa is GrupaPolaKpir.Opis or GrupaPolaKpir.Uwagi) ? FieldTypes.Textarea : FieldTypes.Text;
            yield return F(KpirPolaFormularza.Tekst(pole.Kod), typ, etykieta, kolejnosc, sekcja, required: opis, maxLength: limit, visibleWhen: warunek);
            if (identyfikator is not null && pole.Kod == identyfikator.Kod)
            {
                yield return F(
                    KpirPolaFormularza.KodKraju, FieldTypes.Text, "kpir.pole.kod_kraju_identyfikatora", kolejnosc + 1, sekcja, maxLength: 2,
                    visibleWhen: new(KpirPolaFormularza.Tekst(pole.Kod), "notEmpty"));
            }
        }

        if (kontekst.Podstawy.Count == 0)
        {
            yield break;
        }

        var poOrdynacji = 100 * (wzor.Pola.Max(p => p.Kolumna) + 1);
        yield return F(
            KpirPolaFormularza.Podstawa, FieldTypes.Enum, "kpir.pole.podstawa_dowodu_wewnetrznego", poOrdynacji, SekcjaDowodWewnetrzny,
            options: [.. kontekst.Podstawy.Select(p => new FieldOption(p.Kod, $"kpir.dowod_wewnetrzny.{p.Kod}"))]);

        var klucze = kontekst.Podstawy.SelectMany(p => p.WymaganePola ?? []).Distinct(StringComparer.Ordinal).ToList();
        var wymagane = klucze.Select(k => (Klucz: k, Podstawy: (IReadOnlyList<string>)[.. kontekst.Podstawy.Where(p => p.WymaganePola?.Contains(k) == true).Select(p => p.Kod)])).ToList();
        var i = 0;
        foreach (var (klucz, podstawy) in wymagane)
        {
            var warunek = new FieldCondition(KpirPolaFormularza.Podstawa, "in", podstawy);
            yield return F(
                KpirPolaFormularza.DanaDowodu(klucz), FieldTypes.Text, $"kpir.dowod_pole.{klucz}", poOrdynacji + ++i, SekcjaDowodWewnetrzny,
                maxLength: WpisKpir.MaksymalnaDlugoscDanejDowodu, visibleWhen: warunek, requiredWhen: warunek);
        }
    }
}

/// <summary>Kolumny listy zapisów wg wzoru obowiązującego w dniu; filtry odpowiadają parametrom <c>GET /kpir/wpisy</c>. Zapisy są zwracane w kolejności księgi, więc kolumny nie są sortowalne.</summary>
internal sealed class KpirListMetadataProvider(KpirWzorKontekst kontekst) : IListMetadataProvider<WpisKpirDto>
{
    public ListMetadata Get(ActionContext permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        var kolumny = new List<ColumnMetadata>();
        if (kontekst.Wzor is { } wzor)
        {
            foreach (var pole in wzor.Pola.OrderBy(p => p.Kolumna).ThenBy(p => p.Kod, StringComparer.Ordinal))
            {
                var kolejnosc = (10 * pole.Kolumna) + (pole.Rodzaj == RodzajPolaKpir.Kwota ? 0 : 1);
                var etykieta = KpirPolaFormularza.EtykietaPola(pole.Kod);
                kolumny.Add(pole.Rodzaj switch
                {
                    RodzajPolaKpir.LiczbaPorzadkowa => new ColumnMetadata("lp", etykieta, FieldTypes.DecimalNumber, kolejnosc),
                    RodzajPolaKpir.Data => new ColumnMetadata("dataZdarzenia", etykieta, FieldTypes.Date, kolejnosc),
                    RodzajPolaKpir.Kwota => new ColumnMetadata(KpirPolaFormularza.Kwota(pole.Kod), etykieta, FieldTypes.Money, kolejnosc),
                    _ => new ColumnMetadata(KpirPolaFormularza.Tekst(pole.Kod), etykieta, FieldTypes.Text, kolejnosc),
                });
            }

            kolumny.Add(new ColumnMetadata("status", "kpir.kolumna.status", FieldTypes.Enum, (10 * (wzor.Pola.Max(p => p.Kolumna) + 1)) + 2,
                Options: [new("Roboczy", "kpir.status.roboczy"), new("Zaksiegowany", "kpir.status.zaksiegowany")]));
        }

        return new ListMetadata(
            kolumny,
            [
                new("rok", "kpir.filtr.rok", FieldTypes.DecimalNumber),
                new("miesiac", "kpir.filtr.miesiac", FieldTypes.DecimalNumber),
                new("status", "kpir.filtr.status", FieldTypes.Enum, [new("Roboczy", "kpir.status.roboczy"), new("Zaksiegowany", "kpir.status.zaksiegowany")]),
                new("q", "kpir.filtr.q", FieldTypes.Text),
            ],
            []);
    }
}

internal sealed class KpirFormularzUklad(FormMetadataCatalog katalog, KpirWzorKontekst kontekst) : FormularzUkladZasob<WpisKpirDto>(katalog)
{
    public override string Klucz => KpirUklady.Formularz;

    public override string Nazwa => "Księga KPiR — formularz zapisu";

    public override string WymaganeUprawnienie => "kpir.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

internal sealed class KpirListaUklad(FormMetadataCatalog katalog, KpirWzorKontekst kontekst) : ListaUkladZasob<WpisKpirDto>(katalog)
{
    public override string Klucz => KpirUklady.Lista;

    public override string Nazwa => "Księga KPiR — lista zapisów";

    public override string WymaganeUprawnienie => "kpir.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

public sealed record KpirMetadaneFormularza(string WersjaWzoru, DateOnly NaDzien, IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad = null);

public sealed record KpirMetadaneListy(string WersjaWzoru, DateOnly NaDzien, ListMetadata Lista);

/// <summary>Metadane formularza zapisu (nowego albo edycji zapisu z bufora) wg wzoru obowiązującego w dniu zdarzenia (domyślnie dziś).</summary>
[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaKpir(DateOnly? NaDzien) : IQuery<KpirMetadaneFormularza>, ITenantScoped;

/// <summary>Metadane listy zapisów (kolumny wg wzoru obowiązującego w dniu, domyślnie dziś).</summary>
[RequiresPermission("kpir.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyKpir(DateOnly? NaDzien) : IQuery<KpirMetadaneListy>, ITenantScoped;

public sealed class MetadaneFormularzaKpirValidator : AbstractValidator<MetadaneFormularzaKpir>
{
    public MetadaneFormularzaKpirValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

public sealed class MetadaneListyKpirValidator : AbstractValidator<MetadaneListyKpir>
{
    public MetadaneListyKpirValidator() =>
        RuleFor(x => x.NaDzien).Must(KpirDaty.WZakresie).WithErrorCode("kpir.data").WithMessage("Data poza zakresem 2000–2200.");
}

internal sealed class MetadaneFormularzaKpirHandler(KpirWzorKontekst kontekst, FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneFormularzaKpir, Result<KpirMetadaneFormularza>>
{
    public async Task<Result<KpirMetadaneFormularza>> Handle(MetadaneFormularzaKpir request, CancellationToken cancellationToken)
    {
        var zaladowano = await kontekst.ZaladujAsync(request.NaDzien, cancellationToken).ConfigureAwait(false);
        if (zaladowano.IsFailure)
        {
            return zaladowano.Error;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            KpirUklady.Formularz, katalog.Fields(new FormMetadataContext<WpisKpirDto>(null, context)), cancellationToken).ConfigureAwait(false);
        return new KpirMetadaneFormularza(kontekst.Wzor!.Wersja, kontekst.NaDzien, pola, uklad);
    }
}

internal sealed class MetadaneListyKpirHandler(KpirWzorKontekst kontekst, FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyKpir, Result<KpirMetadaneListy>>
{
    public async Task<Result<KpirMetadaneListy>> Handle(MetadaneListyKpir request, CancellationToken cancellationToken)
    {
        var zaladowano = await kontekst.ZaladujAsync(request.NaDzien, cancellationToken).ConfigureAwait(false);
        if (zaladowano.IsFailure)
        {
            return zaladowano.Error;
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var lista = await uklady.ZastosujListeAsync(
            KpirUklady.Lista, katalog.List<WpisKpirDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken).ConfigureAwait(false);
        return new KpirMetadaneListy(kontekst.Wzor!.Wersja, kontekst.NaDzien, lista);
    }
}

internal sealed class KpirNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("kpir", "Księga KPiR", "/kpir", "book", "kpir.odczyt", 10, "Księgowość"),
    ];
}
