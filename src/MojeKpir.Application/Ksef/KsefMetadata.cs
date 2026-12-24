using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Ksef;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ksef;

/// <summary>Zasoby układów interfejsu KSeF (ADR-062/094).</summary>
public static class KsefUklady
{
    public const string Polaczenie = "ksef.polaczenie";
    public const string Wysylki = "ksef.wysylki";
    public const string Sesje = "ksef.sesje";
}

/// <summary>Pola tajne (token, hasło) i pliki interfejs rozpoznaje po nazwie: nigdy nie dostają wartości z API.</summary>
internal sealed class PolaczenieKsefMetadataProvider(IOptions<KsefOptions> options) : IFieldMetadataProvider<PolaczenieKsefDane>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<PolaczenieKsefDane> context)
    {
        var certyfikat = new FieldCondition("metoda", "eq", [nameof(MetodaKsef.Certyfikat)]);
        return
        [
            new(
                "srodowisko", FieldTypes.Enum, "ksef.pole.srodowisko", 10, Required: true,
                Options: [.. options.Value.Dozwolone.Select(s => new FieldOption(s.ToString(), $"ksef.srodowisko.{s}"))]),
            new("metoda", FieldTypes.Enum, "ksef.pole.metoda", 20, Required: true, Options: [.. Enum.GetValues<MetodaKsef>().Select(m => new FieldOption(m.ToString(), $"ksef.metoda.{m}"))]),
            new("token", FieldTypes.Text, "ksef.pole.token", 30, MaxLength: 2000, VisibleWhen: new FieldCondition("metoda", "eq", [nameof(MetodaKsef.Token)])),
            new("certyfikat", FieldTypes.Text, "ksef.pole.certyfikat", 40, VisibleWhen: certyfikat),
            new("klucz", FieldTypes.Text, "ksef.pole.klucz", 50, VisibleWhen: certyfikat),
            new("haslo", FieldTypes.Text, "ksef.pole.haslo", 60, MaxLength: 256, VisibleWhen: certyfikat),
        ];
    }
}

internal sealed class WysylkiKsefListMetadataProvider : IListMetadataProvider<WysylkaKsefDto>
{
    public ListMetadata Get(ActionContext permissions)
    {
        IReadOnlyList<FieldOption> statusy = [.. Enum.GetValues<StatusWysylkiKsef>().Select(s => new FieldOption(s.ToString(), $"ksef.status.{s}"))];
        return new ListMetadata(
            [
                new("numerFaktury", "ksef.kolumna.numer_faktury", FieldTypes.Text, 10),
                new("dataWystawienia", "ksef.kolumna.data_wystawienia", FieldTypes.Date, 20),
                new("status", "ksef.kolumna.status", FieldTypes.Enum, 30, Options: statusy),
                new("numerKsef", "ksef.kolumna.numer_ksef", FieldTypes.Text, 40),
                new("dataNadania", "ksef.kolumna.data_nadania", FieldTypes.Date, 50),
                new("srodowisko", "ksef.pole.srodowisko", FieldTypes.Enum, 60, Options: [.. Enum.GetValues<SrodowiskoKsef>().Select(s => new FieldOption(s.ToString(), $"ksef.srodowisko.{s}"))]),
                new("maUpo", "ksef.kolumna.upo", FieldTypes.Boolean, 70),
                new("blad", "ksef.kolumna.blad", FieldTypes.Text, 80),
                new("zleconoO", "ksef.kolumna.zlecono", FieldTypes.Date, 90),
            ],
            [new("status", "ksef.kolumna.status", FieldTypes.Enum, statusy)],
            []);
    }
}

internal sealed class SesjeKsefListMetadataProvider : IListMetadataProvider<SesjaKsefDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("referencja", "ksef.kolumna.referencja", FieldTypes.Text, 10),
            new("status", "ksef.kolumna.status", FieldTypes.Enum, 20, Options: [.. Enum.GetValues<StatusSesjiKsef>().Select(s => new FieldOption(s.ToString(), $"ksef.sesja.{s}"))]),
            new("opisStatusu", "ksef.kolumna.opis", FieldTypes.Text, 30),
            new("srodowisko", "ksef.pole.srodowisko", FieldTypes.Enum, 40, Options: [.. Enum.GetValues<SrodowiskoKsef>().Select(s => new FieldOption(s.ToString(), $"ksef.srodowisko.{s}"))]),
            new("otwartaO", "ksef.kolumna.otwarta", FieldTypes.Date, 50),
            new("zamknietaO", "ksef.kolumna.zamknieta", FieldTypes.Date, 60),
        ],
        [],
        []);
}

internal sealed class PolaczenieKsefUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<PolaczenieKsefDane>(katalog)
{
    public override string Klucz => KsefUklady.Polaczenie;

    public override string Nazwa => "KSeF — połączenie";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class WysylkiKsefUklad(FormMetadataCatalog katalog) : ListaUkladZasob<WysylkaKsefDto>(katalog)
{
    public override string Klucz => KsefUklady.Wysylki;

    public override string Nazwa => "KSeF — wysyłki faktur";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

internal sealed class SesjeKsefUklad(FormMetadataCatalog katalog) : ListaUkladZasob<SesjaKsefDto>(katalog)
{
    public override string Klucz => KsefUklady.Sesje;

    public override string Nazwa => "KSeF — sesje";

    public override string WymaganeUprawnienie => "ksef.odczyt";
}

public sealed record KsefMetadaneDto(IReadOnlyList<FieldMetadata> Polaczenie, UkladZastosowanyDto? UkladPolaczenia, ListMetadata Wysylki, ListMetadata Sesje);

[RequiresPermission("ksef.odczyt")]
[AllowApiKey]
public sealed record MetadaneKsef : IQuery<KsefMetadaneDto>, ITenantScoped;

internal sealed class MetadaneKsefHandler(FormMetadataCatalog katalog, ICurrentPermissions permissions, IUkladyUiApplier uklady) : IRequestHandler<MetadaneKsef, Result<KsefMetadaneDto>>
{
    public async Task<Result<KsefMetadaneDto>> Handle(MetadaneKsef request, CancellationToken cancellationToken)
    {
        var c = new ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(KsefUklady.Polaczenie, katalog.Fields(new FormMetadataContext<PolaczenieKsefDane>(null, c)), cancellationToken).ConfigureAwait(false);
        return new KsefMetadaneDto(
            pola, uklad, await uklady.ZastosujListeAsync(KsefUklady.Wysylki, katalog.List<WysylkaKsefDto>(c), cancellationToken).ConfigureAwait(false),
            await uklady.ZastosujListeAsync(KsefUklady.Sesje, katalog.List<SesjaKsefDto>(c), cancellationToken).ConfigureAwait(false));
    }
}
