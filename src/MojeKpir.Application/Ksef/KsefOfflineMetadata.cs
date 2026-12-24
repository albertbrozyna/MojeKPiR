using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Zasoby układów ekranu „Faktury offline” (ADR-062/099).</summary>
public static class KsefOfflineUklady
{
    public const string Lista = "ksef.offline";
    public const string Wystawienie = "ksef.offline_wystaw";
    public const string Certyfikat = "ksef.offline_certyfikat";
    public const string Komunikaty = "ksef.offline_komunikaty";
    public const string Komunikat = "ksef.offline_komunikat";
    public const string KoniecKomunikatu = "ksef.offline_komunikat_koniec";
}

internal static class OpcjeOffline
{
    public static IReadOnlyList<FieldOption> Dla<T>(string prefiks)
        where T : struct, Enum => [.. Enum.GetValues<T>().Select(x => new FieldOption(x.ToString(), $"{prefiks}.{x}"))];
}

internal sealed class WystawienieOfflineMetadataProvider : IFieldMetadataProvider<WystawienieOfflineDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WystawienieOfflineDane> context) =>
    [
        new("tryb", FieldTypes.Enum, "ksef.pole.offline_tryb", 10, Required: true, Options: OpcjeOffline.Dla<TrybOfflineKsef>("ksef.tryb_offline")),
        new("uzasadnienie", FieldTypes.Textarea, "ksef.pole.offline_uzasadnienie", 20, Required: true, MaxLength: FakturaOffline.MaksUzasadnienia),
    ];
}

internal sealed class CertyfikatOfflineMetadataProvider : IFieldMetadataProvider<CertyfikatOfflineDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<CertyfikatOfflineDane> context) =>
    [
        new("certyfikat", FieldTypes.Plik, "ksef.pole.certyfikat", 10, Required: true),
        new("klucz", FieldTypes.Plik, "ksef.pole.klucz", 20),
        new("haslo", FieldTypes.Haslo, "ksef.pole.haslo", 30, MaxLength: 256),
    ];
}

internal sealed class KomunikatKsefMetadataProvider : IFieldMetadataProvider<KomunikatKsefDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<KomunikatKsefDane> context) =>
    [
        new("rodzaj", FieldTypes.Enum, "ksef.pole.komunikat_rodzaj", 10, Required: true, Options: OpcjeOffline.Dla<RodzajKomunikatuKsef>("ksef.komunikat_rodzaj")),
        new("od", FieldTypes.Date, "ksef.pole.komunikat_od", 20, Required: true),
        new("do", FieldTypes.Date, "ksef.pole.komunikat_do", 30),
        new("podstawa", FieldTypes.Textarea, "ksef.pole.komunikat_podstawa", 40, Required: true, MaxLength: KomunikatKsef.MaksPodstawy),
    ];
}

internal sealed class KoniecKomunikatuMetadataProvider : IFieldMetadataProvider<KoniecKomunikatuDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<KoniecKomunikatuDane> context) => [new("do", FieldTypes.Date, "ksef.pole.komunikat_do", 10, Required: true)];
}

internal sealed class FakturyOfflineListMetadataProvider : IListMetadataProvider<FakturaOfflineDto>
{
    public ListMetadata Get(ActionContext permissions)
    {
        var stany = OpcjeOffline.Dla<StatusFakturyOffline>("ksef.offline_stan");
        return new ListMetadata(
            [
                new("numerFaktury", "ksef.kolumna.numer_faktury", FieldTypes.Text, 10),
                new("dataWystawienia", "ksef.kolumna.data_wystawienia", FieldTypes.Date, 20),
                new("status", "ksef.kolumna.status", FieldTypes.Enum, 30, Options: stany),
                new("termin", "ksef.kolumna.offline_termin", FieldTypes.Date, 40),
                new("tryb", "ksef.pole.offline_tryb", FieldTypes.Enum, 50, Options: OpcjeOffline.Dla<TrybOfflineKsef>("ksef.tryb_offline")),
                new("numerKsef", "ksef.kolumna.numer_ksef", FieldTypes.Text, 60),
                new("poTerminie", "ksef.kolumna.offline_po_terminie", FieldTypes.Boolean, 70),
                new("blad", "ksef.kolumna.blad", FieldTypes.Text, 80),
                new("srodowisko", "ksef.pole.srodowisko", FieldTypes.Enum, 90, Options: OpcjeOffline.Dla<SrodowiskoKsef>("ksef.srodowisko")),
            ],
            [new("status", "ksef.kolumna.status", FieldTypes.Enum, stany)],
            []);
    }
}

internal sealed class KomunikatyKsefListMetadataProvider : IListMetadataProvider<KomunikatKsefDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("rodzaj", "ksef.pole.komunikat_rodzaj", FieldTypes.Enum, 10, Options: OpcjeOffline.Dla<RodzajKomunikatuKsef>("ksef.komunikat_rodzaj")),
            new("od", "ksef.pole.komunikat_od", FieldTypes.Date, 20),
            new("do", "ksef.pole.komunikat_do", FieldTypes.Date, 30),
            new("podstawa", "ksef.pole.komunikat_podstawa", FieldTypes.Text, 40),
            new("trwa", "ksef.kolumna.komunikat_trwa", FieldTypes.Boolean, 50),
            new("uniewazniony", "ksef.kolumna.komunikat_uniewazniony", FieldTypes.Boolean, 60),
        ],
        [],
        []);
}

internal sealed class FakturyOfflineUklad(FormMetadataCatalog katalog) : ListaUkladZasob<FakturaOfflineDto>(katalog)
{
    public override string Klucz => KsefOfflineUklady.Lista;

    public override string Nazwa => "KSeF — faktury offline";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class KomunikatyKsefUklad(FormMetadataCatalog katalog) : ListaUkladZasob<KomunikatKsefDto>(katalog)
{
    public override string Klucz => KsefOfflineUklady.Komunikaty;

    public override string Nazwa => "KSeF — komunikaty o awariach";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class WystawienieOfflineUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<WystawienieOfflineDane>(katalog)
{
    public override string Klucz => KsefOfflineUklady.Wystawienie;

    public override string Nazwa => "KSeF — wystawienie faktury offline";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class CertyfikatOfflineUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<CertyfikatOfflineDane>(katalog)
{
    public override string Klucz => KsefOfflineUklady.Certyfikat;

    public override string Nazwa => "KSeF — certyfikat offline";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class KomunikatKsefUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<KomunikatKsefDane>(katalog)
{
    public override string Klucz => KsefOfflineUklady.Komunikat;

    public override string Nazwa => "KSeF — komunikat o awarii";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class KoniecKomunikatuUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<KoniecKomunikatuDane>(katalog)
{
    public override string Klucz => KsefOfflineUklady.KoniecKomunikatu;

    public override string Nazwa => "KSeF — zakończenie awarii";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

/// <summary>Formularze i listy ekranu „Faktury offline” z układami.</summary>
public sealed record KsefOfflineMetadaneDto(
    ListMetadata Faktury, ListMetadata Komunikaty, IReadOnlyList<FieldMetadata> Certyfikat, UkladZastosowanyDto? UkladCertyfikatu, IReadOnlyList<FieldMetadata> Komunikat,
    UkladZastosowanyDto? UkladKomunikatu, IReadOnlyList<FieldMetadata> KoniecKomunikatu, UkladZastosowanyDto? UkladKonca);

internal sealed class MetadaneOfflineService(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady)
{
    public async Task<ActionContext> KontekstAsync(CancellationToken ct) => new((await permissions.GetAsync(ct).ConfigureAwait(false))?.Codes ?? new HashSet<string>());

    public async Task<(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad)> WystawienieAsync(CancellationToken ct) =>
        await FormularzAsync<WystawienieOfflineDane>(KsefOfflineUklady.Wystawienie, await KontekstAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    public async Task<(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad)> FormularzAsync<T>(string klucz, ActionContext kontekst, CancellationToken ct)
        where T : class => await uklady.ZastosujFormularzAsync(klucz, katalog.Fields(new FormMetadataContext<T>(null, kontekst)), ct).ConfigureAwait(false);
}

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record MetadaneOffline : IQuery<KsefOfflineMetadaneDto>, ITenantScoped;

internal sealed class MetadaneOfflineHandler(MetadaneOfflineService metadane, FormMetadataCatalog katalog, IUkladyUiApplier uklady) : IRequestHandler<MetadaneOffline, Result<KsefOfflineMetadaneDto>>
{
    public async Task<Result<KsefOfflineMetadaneDto>> Handle(MetadaneOffline request, CancellationToken cancellationToken)
    {
        var c = await metadane.KontekstAsync(cancellationToken).ConfigureAwait(false);
        var (certyfikat, ukladCertyfikatu) = await metadane.FormularzAsync<CertyfikatOfflineDane>(KsefOfflineUklady.Certyfikat, c, cancellationToken).ConfigureAwait(false);
        var (komunikat, ukladKomunikatu) = await metadane.FormularzAsync<KomunikatKsefDane>(KsefOfflineUklady.Komunikat, c, cancellationToken).ConfigureAwait(false);
        var (koniec, ukladKonca) = await metadane.FormularzAsync<KoniecKomunikatuDane>(KsefOfflineUklady.KoniecKomunikatu, c, cancellationToken).ConfigureAwait(false);
        return new KsefOfflineMetadaneDto(
            await uklady.ZastosujListeAsync(KsefOfflineUklady.Lista, katalog.List<FakturaOfflineDto>(c), cancellationToken).ConfigureAwait(false),
            await uklady.ZastosujListeAsync(KsefOfflineUklady.Komunikaty, katalog.List<KomunikatKsefDto>(c), cancellationToken).ConfigureAwait(false),
            certyfikat, ukladCertyfikatu, komunikat, ukladKomunikatu, koniec, ukladKonca);
    }
}
