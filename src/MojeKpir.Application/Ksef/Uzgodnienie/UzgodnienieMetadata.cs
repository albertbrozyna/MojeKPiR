using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef.Uzgodnienie;

/// <summary>Zasoby układów ekranu „Uzgodnienie z KSeF” (ADR-062/101).</summary>
public static class UzgodnienieUklady
{
    public const string Lista = "ksef.uzgodnienie";
    public const string Wyjasnienie = "ksef.uzgodnienie_wyjasnij";
    public const string ImportSprzedazy = "ksef.sprzedaz_import";
}

/// <summary>Ustawienia pobierania listy sprzedaży — jak dla zakupów, ale bez kategorii kosztu.</summary>
public sealed record ImportSprzedazyKsefUstawienia(bool Automatyczny, DateOnly OdDnia, int InterwalMinut = 60);

internal sealed class ImportSprzedazyKsefMetadataProvider : IFieldMetadataProvider<ImportSprzedazyKsefUstawienia>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ImportSprzedazyKsefUstawienia> context) =>
    [
        new("automatyczny", FieldTypes.Boolean, "ksef.pole.import_automatyczny", 10),
        new("interwalMinut", FieldTypes.WholeNumber, "ksef.pole.import_interwal", 20, Required: true, Min: ImportKsef.MinInterwal, Max: ImportKsef.MaksInterwal),
        new("odDnia", FieldTypes.Date, "ksef.pole.import_od_dnia", 30, Required: true),
    ];
}

internal sealed class WyjasnienieRoznicyMetadataProvider : IFieldMetadataProvider<WyjasnienieRoznicyDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WyjasnienieRoznicyDane> context) =>
        [new("uzasadnienie", FieldTypes.Textarea, "ksef.pole.roznica_uzasadnienie", 10, Required: true, MaxLength: WyjasnienieRoznicyKsef.MaksUzasadnienia)];
}

internal sealed class RozniceKsefListMetadataProvider(RejestrRoznicKsef rejestr) : IListMetadataProvider<RoznicaKsefDto>
{
    public ListMetadata Get(ActionContext permissions)
    {
        IReadOnlyList<FieldOption> strony = [.. Enum.GetValues<StronaUzgodnienia>().Select(s => new FieldOption(s.ToString(), $"ksef.uzgodnienie.strona.{s}"))];
        IReadOnlyList<FieldOption> wagi = [.. Enum.GetValues<WagaRoznicy>().Select(s => new FieldOption(s.ToString(), $"ksef.uzgodnienie.waga.{s}"))];
        IReadOnlyList<FieldOption> stany = [.. new[] { UzgodnienieSupport.Otwarta, UzgodnienieSupport.Wyjasniona }.Select(s => new FieldOption(s, $"ksef.uzgodnienie.stan.{s}"))];
        return new ListMetadata(
            [
                new("tytul", "ksef.kolumna.roznica", FieldTypes.Text, 10),
                new("waga", "ksef.kolumna.waga", FieldTypes.Enum, 20, Options: wagi),
                new("numer", "ksef.kolumna.numer_faktury", FieldTypes.Text, 30),
                new("data", "ksef.kolumna.data_wystawienia", FieldTypes.Date, 40),
                new("kontrahent", "ksef.kolumna.kontrahent", FieldTypes.Text, 50),
                new("kwota", "ksef.kolumna.brutto", FieldTypes.Money, 60),
                new("waluta", "ksef.kolumna.waluta", FieldTypes.Text, 70),
                new("opis", "ksef.kolumna.opis_roznicy", FieldTypes.Text, 80),
                new("stan", "ksef.kolumna.status", FieldTypes.Enum, 90, Options: stany),
                new("strona", "ksef.kolumna.strona", FieldTypes.Enum, 100, Options: strony),
                new("numerKsef", "ksef.kolumna.numer_ksef", FieldTypes.Text, 110),
                new("kontrahentNip", "ksef.kolumna.kontrahent_nip", FieldTypes.Text, 120),
            ],
            [
                // Okres jest wymagany i wybiera się go nad listą, razem z podsumowaniem.
                new("strona", "ksef.kolumna.strona", FieldTypes.Enum, strony),
                new("stan", "ksef.kolumna.status", FieldTypes.Enum, stany), new("waga", "ksef.kolumna.waga", FieldTypes.Enum, wagi),
                new("regula", "ksef.kolumna.roznica", FieldTypes.Enum, [.. rejestr.Reguly.Select(r => new FieldOption(r.Kod, $"ksef.roznica.{r.Kod}"))]),
            ],
            []);
    }
}

internal sealed class RozniceKsefUklad(FormMetadataCatalog katalog) : ListaUkladZasob<RoznicaKsefDto>(katalog)
{
    public override string Klucz => UzgodnienieUklady.Lista;

    public override string Nazwa => "KSeF — uzgodnienie";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class WyjasnienieRoznicyUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<WyjasnienieRoznicyDane>(katalog)
{
    public override string Klucz => UzgodnienieUklady.Wyjasnienie;

    public override string Nazwa => "KSeF — wyjaśnienie różnicy";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class ImportSprzedazyKsefUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ImportSprzedazyKsefUstawienia>(katalog)
{
    public override string Klucz => UzgodnienieUklady.ImportSprzedazy;

    public override string Nazwa => "KSeF — ustawienia listy sprzedaży";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

/// <summary>Formularze ekranu: wyjaśnienie różnicy i ustawienia pobierania listy sprzedaży, z układami.</summary>
public sealed record UzgodnienieMetadaneDto(
    IReadOnlyList<FieldMetadata> Wyjasnienie, UkladZastosowanyDto? UkladWyjasnienia, IReadOnlyList<FieldMetadata> ImportSprzedazy, UkladZastosowanyDto? UkladImportuSprzedazy);

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record MetadaneUzgodnieniaKsef : IQuery<UzgodnienieMetadaneDto>, ITenantScoped;

internal sealed class MetadaneUzgodnieniaKsefHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneUzgodnieniaKsef, Result<UzgodnienieMetadaneDto>>
{
    public async Task<Result<UzgodnienieMetadaneDto>> Handle(MetadaneUzgodnieniaKsef request, CancellationToken cancellationToken)
    {
        var c = new ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        var (wyjasnienie, ukladWyjasnienia) = await uklady.ZastosujFormularzAsync(
            UzgodnienieUklady.Wyjasnienie, katalog.Fields(new FormMetadataContext<WyjasnienieRoznicyDane>(null, c)), cancellationToken).ConfigureAwait(false);
        var (import, ukladImportu) = await uklady.ZastosujFormularzAsync(
            UzgodnienieUklady.ImportSprzedazy, katalog.Fields(new FormMetadataContext<ImportSprzedazyKsefUstawienia>(null, c)), cancellationToken).ConfigureAwait(false);
        return new UzgodnienieMetadaneDto(wyjasnienie, ukladWyjasnienia, import, ukladImportu);
    }
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyRoznicKsef : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListyRoznicKsefHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyRoznicKsef, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyRoznicKsef request, CancellationToken cancellationToken)
    {
        var c = new ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        return await uklady.ZastosujListeAsync(UzgodnienieUklady.Lista, katalog.List<RoznicaKsefDto>(c), cancellationToken).ConfigureAwait(false);
    }
}
