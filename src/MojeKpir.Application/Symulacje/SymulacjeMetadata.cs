using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Pojazdy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Symulacje;

/// <summary>Formularz założeń zakupu. Rodzaje pojazdów i napędy to dane reguł, dlatego opcje dokłada handler metadanych.</summary>
internal sealed class ZalozeniaZakupuFormularz(IEnumerable<IFormaSymulacjiPit> formy) : IFieldMetadataProvider<ZalozeniaZakupu>
{
    private const string Zakup = "symzakup.sekcja.zakup";
    private const string Pojazd = "symzakup.sekcja.pojazd";
    private const string Kredyt = "symzakup.sekcja.kredyt";
    private const string Leasing = "symzakup.sekcja.leasing";
    private const string Firma = "symzakup.sekcja.firma";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<ZalozeniaZakupu> context) =>
    [
        new("data", FieldTypes.Date, "symzakup.pole.data", 10, Zakup, Required: true),
        new("cenaNetto", FieldTypes.Money, "symzakup.pole.cena_netto", 20, Zakup, Required: true, Min: 0.01m, Max: WplataPit.MaksymalnaKwota),
        new("stawkaVat", FieldTypes.DecimalNumber, "symzakup.pole.stawka_vat", 30, Zakup, Required: true, Min: 0m, Max: 100m),
        new("symbolKst", "slownik", "st.pole.symbol_kst", 40, Zakup, Required: true, LookupSource: "kst"),
        new("stawkaAmortyzacji", FieldTypes.DecimalNumber, "symzakup.pole.stawka_amortyzacji", 50, Zakup, Min: 0m, Max: 100m),
        new("uzywany", FieldTypes.Boolean, "symzakup.pole.uzywany", 60, Zakup),
        new("lata", FieldTypes.WholeNumber, "symzakup.pole.lata", 70, Zakup, Required: true, Min: 1m, Max: SymulujZakupValidator.MaksymalnyHoryzont),
        new("rodzajPojazdu", FieldTypes.Enum, "symzakup.pole.rodzaj_pojazdu", 80, Pojazd),
        new("naped", FieldTypes.Enum, "pojazd.pole.naped", 90, Pojazd),
        new("emisjaCo2", FieldTypes.WholeNumber, "pojazd.pole.emisja_co2", 100, Pojazd, Min: 0m, Max: 2000m),
        new("wylacznieWFirmie", FieldTypes.Boolean, "symzakup.pole.wylacznie", 110, Pojazd),
        new("kredytRaty", FieldTypes.WholeNumber, "symzakup.pole.raty", 120, Kredyt, Min: 1m, Max: 120m),
        new("kredytOprocentowanie", FieldTypes.DecimalNumber, "symzakup.pole.oprocentowanie", 130, Kredyt, Min: 0m, Max: 100m),
        new("kredytWkladWlasny", FieldTypes.Money, "symzakup.pole.wklad", 140, Kredyt, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new("kredytProwizja", FieldTypes.Money, "symzakup.pole.prowizja", 150, Kredyt, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new("leasingRaty", FieldTypes.WholeNumber, "symzakup.pole.raty", 160, Leasing, Min: 1m, Max: 120m),
        new("leasingOprocentowanie", FieldTypes.DecimalNumber, "symzakup.pole.oprocentowanie", 170, Leasing, Min: 0m, Max: 100m),
        new("leasingWplata", FieldTypes.DecimalNumber, "symzakup.pole.wplata", 180, Leasing, Min: 0m, Max: 100m),
        new("leasingWykup", FieldTypes.DecimalNumber, "symzakup.pole.wykup", 190, Leasing, Min: 0m, Max: 100m),
        new("przychod", FieldTypes.Money, "pit.pole.przychod_roczny", 200, Firma, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new("koszty", FieldTypes.Money, "pit.pole.koszty_roczne", 210, Firma, Min: 0m, Max: WplataPit.MaksymalnaKwota),
        new("forma", FieldTypes.Enum, "symzakup.pole.forma", 220, Firma, Options: [.. formy.Select(f => new FieldOption(f.Forma, $"symzakup.forma.{f.Forma}"))]),
        new("odliczamVat", FieldTypes.Boolean, "symzakup.pole.odliczam_vat", 230, Firma),
    ];
}

internal sealed class SymulacjaZakupuUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<ZalozeniaZakupu>(katalog)
{
    public const string KluczUkladu = "symulacje.zakup";

    public override string Klucz => KluczUkladu;

    public override string Nazwa => "Symulator zakupu — formularz";

    public override string WymaganeUprawnienie => "pit.odczyt";
}

/// <summary>Pola formularza i podpowiedzi z ustawień firmy na dziś. Puste <c>OdliczamVat</c> oznacza nieustawiony status VAT.</summary>
public sealed record MetadaneSymulacjiZakupuDto(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad, DateOnly Dzis, bool? OdliczamVat, string? Forma);

[RequiresPermission("pit.odczyt")]
[AllowApiKey]
public sealed record MetadaneSymulacjiZakupu : IQuery<MetadaneSymulacjiZakupuDto>, ITenantScoped;

internal sealed class MetadaneSymulacjiZakupuHandler(
    ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, RegulyPojazdowDostep pojazdy, Vat.VatKontekst vat, IBusinessCalendar kalendarz, ITranslator translator)
    : IRequestHandler<MetadaneSymulacjiZakupu, Result<MetadaneSymulacjiZakupuDto>>
{
    public async Task<Result<MetadaneSymulacjiZakupuDto>> Handle(MetadaneSymulacjiZakupu request, CancellationToken cancellationToken)
    {
        var dzis = kalendarz.Today();
        var r = await pojazdy.NaDzienAsync(dzis, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<FieldOption> rodzaje = r.IsFailure ? [] : [.. r.Value.Rodzaje.Select(x => new FieldOption(x.Kod, translator.T($"pojazd.rodzaj.{x.Kod}")))];
        IReadOnlyList<FieldOption> napedy = r.IsFailure ? [] : [.. r.Value.Napedy.Select(x => new FieldOption(x, translator.T($"pojazd.naped.{x}")))];
        string[] osobowe = r.IsFailure ? [] : [.. r.Value.Rodzaje.Where(x => x.Osobowy).Select(x => x.Kod)];
        var kontekst = new Abstractions.Actions.ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            SymulacjaZakupuUklad.KluczUkladu,
            [
                .. catalog.Fields(new FormMetadataContext<ZalozeniaZakupu>(null, kontekst)).Select(p => p.Name switch
                {
                    "rodzajPojazdu" => p with { Options = rodzaje },
                    "naped" => p with { Options = napedy, VisibleWhen = new FieldCondition("rodzajPojazdu", "in", osobowe), RequiredWhen = new FieldCondition("rodzajPojazdu", "in", osobowe) },
                    "emisjaCo2" => p with { VisibleWhen = new FieldCondition("rodzajPojazdu", "in", osobowe) },
                    _ => p,
                }),
            ],
            cancellationToken).ConfigureAwait(false);
        var firma = await vat.FirmaAsync(cancellationToken).ConfigureAwait(false);
        return new MetadaneSymulacjiZakupuDto(
            pola, uklad, dzis, await vat.CzynnyAsync(dzis, cancellationToken).ConfigureAwait(false), firma?.NaDzien(Domain.Firmy.RodzajUstawienia.FormaOpodatkowania, dzis)?.Wartosc);
    }
}
