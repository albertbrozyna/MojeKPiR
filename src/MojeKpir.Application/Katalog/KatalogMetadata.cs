using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Domain.Katalog;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Katalog;

/// <summary>
/// Opcje słowników formularza (jednostki, klucze stawek VAT z reguł <c>vat.stawki</c>) ładowane asynchronicznie przez handler metadanych,
/// bo dostawcy pól są synchroniczni. Brak dostępnych stawek (reguła niezweryfikowana) = pole tekstowe bez opcji, nie wartości zgadywane w kodzie.
/// </summary>
internal sealed class KatalogSlownikiKontekst(RejestrJednostek jednostki, IRuleSetResolver reguly, Firmy.StawkiRyczaltu stawkiRyczaltu, TimeProvider time)
{
    public IReadOnlyList<FieldOption> Jednostki { get; private set; } = [];

    /// <summary><c>null</c> — stawki niedostępne (reguła niezweryfikowana lub brak danych).</summary>
    public IReadOnlyList<FieldOption>? StawkiVat { get; private set; }

    /// <summary><c>null</c> — firma nie jest na ryczałcie.</summary>
    public IReadOnlyList<FieldOption>? StawkiRyczaltu { get; private set; }

    /// <summary>Puste, gdy na dziś nie ma struktury JPK_V7 w regułach.</summary>
    public IReadOnlyList<FieldOption> KodyGtu { get; private set; } = [];

    public async Task PreloadAsync(CancellationToken cancellationToken)
    {
        Jednostki = [.. jednostki.Wszystkie.Select(j => new FieldOption(j.Klucz, $"{j.Nazwa} ({j.Skrot})"))];
        var zestaw = await reguly.ForAsync(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
        StawkiRyczaltu = await stawkiRyczaltu.OpcjeAsync(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime), cancellationToken).ConfigureAwait(false);
        var stawki = zestaw.Get(RuleKeys.VatStawki);
        KodyGtu = zestaw.Get(Vat.Jpk.VatJpkRuleKeys.V7) is { IsSuccess: true } v7 ? [.. v7.Value.KodyTowarow.Select(k => new FieldOption(k, $"vat.jpk.{k}"))] : [];
        StawkiVat = stawki.IsSuccess ? [.. stawki.Value.Select(s => new FieldOption(s, s))] : null;
    }
}

/// <summary>Pola formularza pozycji katalogu. Ograniczenia muszą być zgodne z <see cref="PozycjaKataluguDaneValidator"/> i domeną — pilnuje tego test spójności.</summary>
internal sealed class KatalogFieldMetadataProvider(KatalogSlownikiKontekst slowniki) : IFieldMetadataProvider<PozycjaKataloguDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PozycjaKataloguDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var edytowalne = context.Permissions.Has("katalog.edycja") && context.Resource is not { Zarchiwizowana: true };

        FieldMetadata F(
            string name, string type, string label, int order, string section, bool required = false, int? maxLength = null, decimal? min = null, decimal? max = null,
            string? pattern = null, IReadOnlyList<FieldOption>? options = null) =>
            new(name, type, label, order, section, required, null, maxLength, min, max, pattern, options, null, true, edytowalne);

        yield return F("kod", FieldTypes.Text, "Kod (SKU)", 10, "Dane podstawowe", required: true, maxLength: PozycjaKatalogu.MaksymalnaDlugoscKodu, pattern: @"^[A-Za-z0-9][A-Za-z0-9._/\-]*$");
        yield return F("nazwa", FieldTypes.Text, "Nazwa", 20, "Dane podstawowe", required: true, maxLength: PozycjaKatalogu.MaksymalnaDlugoscNazwy);
        yield return F("rodzaj", FieldTypes.Enum, "Rodzaj", 30, "Dane podstawowe", required: true, options: [new("Towar", "Towar"), new("Usluga", "Usługa")]);
        yield return F("jednostka", FieldTypes.Enum, "Jednostka miary", 40, "Dane podstawowe", required: true, options: slowniki.Jednostki);
        yield return F("cenaNetto", FieldTypes.DecimalNumber, "Cena netto", 50, "Cena i podatek", required: true, min: 0, max: PozycjaKatalogu.MaksymalnaCena);
        yield return F("waluta", FieldTypes.Text, "Waluta (ISO)", 60, "Cena i podatek", required: true, maxLength: 3, pattern: "^[A-Za-z]{3}$");
        yield return slowniki.StawkiVat is { } stawki
            ? F("stawkaVat", FieldTypes.Enum, "Stawka VAT", 70, "Cena i podatek", options: stawki)
            : F("stawkaVat", FieldTypes.Text, "Stawka VAT (klucz z reguł)", 70, "Cena i podatek", maxLength: PozycjaKatalogu.MaksymalnaDlugoscStawki);
        if (slowniki.StawkiRyczaltu is { } ryczalt)
        {
            yield return F("stawkaRyczaltu", FieldTypes.Enum, "Stawka ryczałtu", 75, "Cena i podatek", options: ryczalt);
        }

        yield return F("pkwiu", FieldTypes.Text, "PKWiU", 80, "Klasyfikacja", maxLength: 16, pattern: "^[0-9.]{2,16}$");
        yield return F("cn", FieldTypes.Text, "Kod CN", 90, "Klasyfikacja", maxLength: 10, pattern: "^[0-9]{4,10}$");
        if (slowniki.KodyGtu.Count > 0)
        {
            yield return F("kodGtu", FieldTypes.Enum, "Kod GTU do JPK_V7", 95, "Klasyfikacja", options: slowniki.KodyGtu);
        }

        yield return F("opis", FieldTypes.Textarea, "Opis", 100, "Opis", maxLength: PozycjaKatalogu.MaksymalnaDlugoscOpisu);
    }
}

internal sealed class KatalogListMetadataProvider : IListMetadataProvider<PozycjaKataloguDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("kod", "Kod", FieldTypes.Text, 10, Sortable: true, SortKey: "kod"),
            new("nazwa", "Nazwa", FieldTypes.Text, 20, Sortable: true, SortKey: "nazwa"),
            new("rodzaj", "Rodzaj", FieldTypes.Text, 30),
            new("jednostka", "Jednostka", FieldTypes.Text, 40),
            new("cenaNetto", "Cena netto", FieldTypes.DecimalNumber, 50, Sortable: true, SortKey: "cena"),
            new("waluta", "Waluta", FieldTypes.Text, 60),
            new("stawkaVat", "Stawka VAT", FieldTypes.Text, 70),
            new("utworzonoO", "Utworzono", FieldTypes.Date, 80, Sortable: true, SortKey: "utworzono", Format: "date-time"),
        ],
        [
            new("q", "Szukaj (kod, nazwa, opis)", FieldTypes.Text),
            new("rodzaj", "Rodzaj", FieldTypes.Enum, [new("towar", "Towar"), new("usluga", "Usługa")]),
            new("jednostka", "Jednostka", FieldTypes.Text),
            new("stawkaVat", "Stawka VAT", FieldTypes.Text),
            new("zarchiwizowane", "Zarchiwizowane", FieldTypes.Boolean),
        ],
        ["kod", "nazwa", "cena", "utworzono"]);
}

public sealed record KatalogMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola);

[RequiresPermission("katalog.odczyt")]
[AllowApiKey]
public sealed record MetadaneFormularzaKatalogu(Guid? Id) : IQuery<KatalogMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneFormularzaKataloguHandler(
    IPozycjaKatalogRepository pozycje, ICurrentPermissions permissions, FormMetadataCatalog catalog, ICustomFieldsService poleWlasne, KatalogSlownikiKontekst slowniki)
    : IRequestHandler<MetadaneFormularzaKatalogu, Result<KatalogMetadaneFormularza>>
{
    public async Task<Result<KatalogMetadaneFormularza>> Handle(MetadaneFormularzaKatalogu request, CancellationToken cancellationToken)
    {
        PozycjaKataloguDto? zasob = null;
        if (request.Id is { } id)
        {
            if (await pozycje.GetAsync(new PozycjaKataloguId(id), cancellationToken).ConfigureAwait(false) is not { } p)
            {
                return KatalogSupport.NieIstnieje;
            }

            zasob = PozycjaKataloguDto.Z(p);
        }

        await slowniki.PreloadAsync(cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(KatalogPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        return new KatalogMetadaneFormularza(catalog.Fields(new FormMetadataContext<PozycjaKataloguDto>(zasob, context)));
    }
}

[RequiresPermission("katalog.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyKatalogu : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyKataloguHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, ICustomFieldsService poleWlasne)
    : IRequestHandler<MetadaneListyKatalogu, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyKatalogu request, CancellationToken cancellationToken)
    {
        await poleWlasne.PreloadAsync(KatalogPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return catalog.List<PozycjaKataloguDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>()));
    }
}
