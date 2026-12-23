using System.Globalization;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kpir.Jpk;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Jpk;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Jpk;

public static class JpkV7Uklady
{
    public const string Generowanie = "vat.jpk.generowanie";
    public const string Oznaczenia = "vat.zapis.oznaczenia";
}

/// <summary>Słowniki oznaczeń JPK_V7 na wskazany dzień i rejestr zapisu — z danych reguł.</summary>
public sealed class OznaczeniaJpkKontekst(IRuleSetResolver reguly, TimeProvider time)
{
    public RegulaJpkV7? Regula { get; private set; }

    public async Task ZaladujAsync(DateOnly? dzien, CancellationToken cancellationToken)
    {
        var r = (await reguly.ForAsync(dzien ?? DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false)).Get(VatJpkRuleKeys.V7);
        Regula = r.IsSuccess ? r.Value : null;
    }
}

internal sealed class GenerujJpkV7Formularz : IFieldMetadataProvider<GenerujJpkV7Dto>
{
    private const string Okres = "kpir.jpk.sekcja.okres";
    private const string Podatnik = "kpir.jpk.sekcja.podatnik";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<GenerujJpkV7Dto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("jpk.generuj");
        return
        [
            new("miesiac", FieldTypes.Text, "vat.jpk.pole.miesiac", 10, Okres, Required: true, MaxLength: 7, Pattern: VatSupport.WzorzecMiesiaca, Editable: e),
            new("celZlozenia", FieldTypes.Enum, "kpir.jpk.pole.cel_zlozenia", 20, Okres, Required: true, Editable: e,
                Options: [new("1", "kpir.jpk.cel.1"), new("2", "kpir.jpk.cel.2")]),
            new("czesc", FieldTypes.Enum, "vat.jpk.pole.czesc", 30, Okres, Editable: e,
                Options: [.. CzesciJpkV7.Wszystkie.Select(c => new FieldOption(c, $"vat.jpk.czesc.{c}"))],
                VisibleWhen: new FieldCondition("celZlozenia", "eq", [CelZlozeniaJpk.Korekta.ToString(CultureInfo.InvariantCulture)])),
            new("podatnik.imiePierwsze", FieldTypes.Text, "kpir.jpk.pole.imie", 50, Podatnik, MaxLength: 30, Editable: e),
            new("podatnik.nazwisko", FieldTypes.Text, "kpir.jpk.pole.nazwisko", 60, Podatnik, MaxLength: 81, Editable: e),
            new("podatnik.dataUrodzenia", FieldTypes.Date, "kpir.jpk.pole.data_urodzenia", 70, Podatnik, Editable: e),
            new("podatnik.kodUrzedu", FieldTypes.Text, "kpir.jpk.pole.kod_urzedu", 80, Podatnik, MinLength: 4, MaxLength: 4, Pattern: "^[0-9]{4}$", Editable: e),
        ];
    }
}

/// <summary>Oznaczenia JPK zapisu; bez wskazanego zapisu (edytor układu) — pola obu rejestrów.</summary>
internal sealed class OznaczeniaJpkFormularz(OznaczeniaJpkKontekst kontekst) : IFieldMetadataProvider<OznaczeniaJpkVatDto>
{
    private const string Dokument = "vat.sekcja.jpk_dokument";
    private const string Towary = "vat.sekcja.jpk_gtu";
    private const string Procedury = "vat.sekcja.jpk_procedury";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<OznaczeniaJpkVatDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (kontekst.Regula is not { } r)
        {
            return [];
        }

        var e = context.Permissions.Has("vat.edycja");
        FieldOption[] Opcje(IEnumerable<string> kody) => [.. kody.Select(k => new FieldOption(k, $"vat.jpk.{k}"))];
        return
        [
            new("dowod", FieldTypes.Enum, "vat.jpk.pole.dowod", 10, Dokument, Options: Opcje(r.Dowody), Editable: e),
            new("typDokumentu", FieldTypes.Enum, "vat.jpk.pole.typ_dokumentu", 20, Dokument, Options: Opcje(r.TypySprzedazy.Union(r.TypyZakupu)), Editable: e),
            .. r.KodyTowarow.Select((k, i) => new FieldMetadata($"kody.{k}", FieldTypes.Boolean, $"vat.jpk.{k}", 100 + i, Towary, Editable: e)),
            .. r.Procedury.Select((k, i) => new FieldMetadata($"kody.{k}", FieldTypes.Boolean, $"vat.jpk.{k}", 200 + i, Procedury, Editable: e)),
        ];
    }

    internal static IReadOnlyList<FieldMetadata> DlaRejestru(IReadOnlyList<FieldMetadata> pola, RegulaJpkV7? regula, RejestrVat rejestr) =>
    [
        .. pola.Where(p => rejestr == RejestrVat.Sprzedaz || !p.Name.StartsWith("kody.", StringComparison.Ordinal))
            .Select(p => p.Name == "typDokumentu" && regula is not null
                ? p with { Options = [.. (p.Options ?? []).Where(o => regula.TypyDokumentow(rejestr).Contains(o.Value))] }
                : p),
    ];
}

internal sealed class GenerujJpkV7Uklad(FormMetadataCatalog katalog) : FormularzUkladZasob<GenerujJpkV7Dto>(katalog)
{
    public override string Klucz => JpkV7Uklady.Generowanie;

    public override string Nazwa => "JPK_V7 — generowanie";

    public override string WymaganeUprawnienie => "jpk.odczyt";
}

internal sealed class OznaczeniaJpkUklad(FormMetadataCatalog katalog, OznaczeniaJpkKontekst kontekst) : FormularzUkladZasob<OznaczeniaJpkVatDto>(katalog)
{
    public override string Klucz => JpkV7Uklady.Oznaczenia;

    public override string Nazwa => "Ewidencja VAT — oznaczenia JPK";

    public override string WymaganeUprawnienie => "vat.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => kontekst.ZaladujAsync(null, cancellationToken);
}

[RequiresPermission("jpk.odczyt")]
[AllowApiKey]
public sealed record MetadaneGenerowaniaJpkV7 : IQuery<JpkPkpirMetadaneFormularza>, ITenantScoped;

/// <summary>Pola oznaczeń dla rejestru i miesiąca zapisu.</summary>
[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneOznaczenJpk(Guid ZapisId) : IQuery<VatMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneGenerowaniaJpkV7Handler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, IDanePodatnikaQueries profil)
    : IRequestHandler<MetadaneGenerowaniaJpkV7, Result<JpkPkpirMetadaneFormularza>>
{
    public async Task<Result<JpkPkpirMetadaneFormularza>> Handle(MetadaneGenerowaniaJpkV7 request, CancellationToken cancellationToken)
    {
        var context = await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var zProfilu = await profil.KompletneAsync(cancellationToken).ConfigureAwait(false);
        var pola = katalog.Fields(new FormMetadataContext<GenerujJpkV7Dto>(null, context));
        var (widoczne, uklad) = await uklady.ZastosujFormularzAsync(
            JpkV7Uklady.Generowanie, zProfilu ? [.. pola.Where(f => !f.Name.StartsWith("podatnik.", StringComparison.Ordinal))] : pola, cancellationToken).ConfigureAwait(false);
        return new JpkPkpirMetadaneFormularza(widoczne, uklad, zProfilu);
    }
}

internal sealed class MetadaneOznaczenJpkHandler(
    FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady, IVatRepository vat, OznaczeniaJpkKontekst kontekst)
    : IRequestHandler<MetadaneOznaczenJpk, Result<VatMetadaneFormularza>>
{
    public async Task<Result<VatMetadaneFormularza>> Handle(MetadaneOznaczenJpk request, CancellationToken cancellationToken)
    {
        if (await vat.ZapisAsync(new ZapisVatId(request.ZapisId), cancellationToken).ConfigureAwait(false) is not { } z)
        {
            return VatSupport.ZapisNieIstnieje;
        }

        await kontekst.ZaladujAsync(z.Miesiac ?? z.DataVat, cancellationToken).ConfigureAwait(false);
        var context = await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var wszystkie = katalog.Fields(new FormMetadataContext<OznaczeniaJpkVatDto>(OznaczeniaJpkVatDto.Z(z.Oznaczenia), context));
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            JpkV7Uklady.Oznaczenia, OznaczeniaJpkFormularz.DlaRejestru(wszystkie, kontekst.Regula, z.Rejestr), cancellationToken).ConfigureAwait(false);
        return new VatMetadaneFormularza(pola, uklad);
    }
}
