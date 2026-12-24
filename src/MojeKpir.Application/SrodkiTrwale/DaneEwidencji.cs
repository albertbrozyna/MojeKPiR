using FluentValidation;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Application.SrodkiTrwale;

/// <summary>Dane opisowe ewidencji potrzebne w JPK_ST; można je zmienić w każdej chwili, bo nie wpływają na odpisy.</summary>
public sealed record DaneEwidencjiSrodkaDto(SposobNabyciaSrodka? SposobNabycia, PrzyczynaWykresleniaSrodka? Przyczyna = null, string? NumerKsef = null);

/// <summary>Zastępuje sposób nabycia, przyczynę wykreślenia i numer KSeF zbycia (ADR-096).</summary>
[RequiresPermission("srodki-trwale.edycja")]
public sealed record UzupelnijDaneEwidencjiSrodka(Guid Id, DaneEwidencjiSrodkaDto Dane) : ICommand<SrodekTrwalyDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => SrodkiTrwaleSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class UzupelnijDaneEwidencjiSrodkaValidator : AbstractValidator<UzupelnijDaneEwidencjiSrodka>
{
    public UzupelnijDaneEwidencjiSrodkaValidator()
    {
        RuleFor(x => x.Dane).NotNull();
        When(x => x.Dane is not null, () =>
        {
            RuleFor(x => x.Dane.SposobNabycia).IsInEnum().When(x => x.Dane.SposobNabycia is not null).WithErrorCode("st.sposob_nabycia").WithMessage("Sposób nabycia spoza listy.");
            RuleFor(x => x.Dane.Przyczyna).IsInEnum().When(x => x.Dane.Przyczyna is not null).WithErrorCode("st.przyczyna").WithMessage("Przyczyna spoza listy.");
            RuleFor(x => x.Dane.NumerKsef).MaximumLength(SrodekTrwaly.MaksymalnaDlugoscNumeruKsef);
        });
    }
}

internal sealed class UzupelnijDaneEwidencjiSrodkaHandler(ISrodekTrwalyRepository srodki, ITranslator translator, IKlasyfikacjaKst kst)
    : IRequestHandler<UzupelnijDaneEwidencjiSrodka, Result<SrodekTrwalyDto>>
{
    public async Task<Result<SrodekTrwalyDto>> Handle(UzupelnijDaneEwidencjiSrodka request, CancellationToken cancellationToken)
    {
        if (await srodki.GetAsync(new SrodekTrwalyId(request.Id), cancellationToken).ConfigureAwait(false) is not { } s)
        {
            return SrodkiTrwaleSupport.NieIstnieje;
        }

        var wynik = s.UzupelnijDaneEwidencji(request.Dane.SposobNabycia, request.Dane.Przyczyna, request.Dane.NumerKsef);
        return wynik.IsFailure ? wynik.Error : SrodekTrwalyDto.Z(s, translator, kst);
    }
}

internal static class OpcjeEwidencji
{
    public static readonly IReadOnlyList<FieldOption> SposobyNabycia =
    [
        new(nameof(SposobNabyciaSrodka.FakturaVat), "st.nabycie.faktura_vat"), new(nameof(SposobNabyciaSrodka.UmowaSprzedazy), "st.nabycie.umowa_sprzedazy"),
        new(nameof(SposobNabyciaSrodka.Wytworzenie), "st.nabycie.wytworzenie"), new(nameof(SposobNabyciaSrodka.Darowizna), "st.nabycie.darowizna"),
        new(nameof(SposobNabyciaSrodka.WkladNiepieniezny), "st.nabycie.wklad_niepieniezny"), new(nameof(SposobNabyciaSrodka.Inny), "st.nabycie.inny"),
    ];

    /// <summary>Bez sprzedaży, którą zapisuje osobna operacja.</summary>
    public static readonly IReadOnlyList<FieldOption> PrzyczynyLikwidacji =
    [
        new(nameof(PrzyczynaWykresleniaSrodka.Inna), "st.wykreslenie.inna"), new(nameof(PrzyczynaWykresleniaSrodka.Niedobor), "st.wykreslenie.niedobor"),
        new(nameof(PrzyczynaWykresleniaSrodka.Kradziez), "st.wykreslenie.kradziez"), new(nameof(PrzyczynaWykresleniaSrodka.Darowizna), "st.wykreslenie.darowizna"),
        new(nameof(PrzyczynaWykresleniaSrodka.WkladNiepieniezny), "st.wykreslenie.wklad_niepieniezny"),
    ];

    public static readonly IReadOnlyList<FieldOption> PrzyczynyWykreslenia = [new(nameof(PrzyczynaWykresleniaSrodka.Sprzedaz), "st.wykreslenie.sprzedaz"), .. PrzyczynyLikwidacji];
}

internal sealed class DaneEwidencjiMetadataProvider : IFieldMetadataProvider<DaneEwidencjiSrodkaDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<DaneEwidencjiSrodkaDto> context) =>
    [
        new("sposobNabycia", FieldTypes.Enum, "st.pole.sposob_nabycia", 10, Options: OpcjeEwidencji.SposobyNabycia),
        new("przyczyna", FieldTypes.Enum, "st.pole.przyczyna_wykreslenia", 20, Options: OpcjeEwidencji.PrzyczynyWykreslenia),
        new("numerKsef", FieldTypes.Text, "st.pole.numer_ksef_zbycia", 30, MaxLength: SrodekTrwaly.MaksymalnaDlugoscNumeruKsef),
    ];
}

internal sealed class DaneEwidencjiUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<DaneEwidencjiSrodkaDto>(katalog)
{
    public override string Klucz => SrodkiTrwaleUklady.DaneEwidencji;

    public override string Nazwa => "Środek trwały — dane do JPK_ST";

    public override string WymaganeUprawnienie => "srodki-trwale.odczyt";
}
