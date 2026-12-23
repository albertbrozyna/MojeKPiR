using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Faktura korygująca (art. 106j ustawy o VAT, ADR-075) — osobny agregat w rejestrze, więc nie powstaje zwykłym tworzeniem faktury.</summary>
internal sealed class FakturaKorygujacaTypDokumentu : IDocumentTypeDefinition
{
    public const string KodTypu = "FVK";

    public string Kod => KodTypu;

    public string NazwaKlucz => "dokument.typ.FVK";

    public KierunekDokumentu Kierunek => KierunekDokumentu.Sprzedaz;

    public string Agregat => AgregatyDokumentow.KorektaFaktury;

    public bool CzyKsef => true;

    public bool CzyKsiegowany => true;
}

/// <summary>Pozycja słownika przyczyn korekty (reguła <c>vat.przyczyny_korekt</c>); charakter decyduje o okresie ujęcia.</summary>
public sealed record PrzyczynaKorektyVat(string Kod, CharakterPrzyczynyKorekty Charakter, string Jednostka);

public static class KorektaRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<PrzyczynaKorektyVat>> Przyczyny = new("vat.przyczyny_korekt");
}

internal sealed class KorektaRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(KorektaRuleKeys.Przyczyny.Name, typeof(IReadOnlyList<PrzyczynaKorektyVat>), "Przyczyny wystawienia faktury korygującej i ich charakter (pierwotna/następcza)", "słownik"),
    ];
}

/// <summary>Część korygująca odczytu faktury: co i dlaczego skorygowano, stan przed i po (kwoty samej faktury to różnica).</summary>
public sealed record KorektaDto(
    Guid KorygowanaFakturaId, int NrKorekty, string KorygowanyNumer, DateOnly KorygowanaDataWystawienia, DateOnly? KorygowanaDataSprzedazy, string? KorygowanyNumerKsef,
    string? PrzyczynaKod, string? Charakter, string? PrzyczynaOpis, StronaFakturyDto? NabywcaPrzed, IReadOnlyList<PozycjaFakturyDto> PozycjePrzed,
    IReadOnlyList<SumaStawkiDto> PodsumowaniePrzed, IReadOnlyList<SumaStawkiDto> PodsumowaniePo, decimal BruttoPrzed, decimal BruttoPo)
{
    internal static KorektaDto? Z(Faktura f) => f.Korekta is not { } k ? null : new(
        f.KorygowanaFakturaId!.Value, f.NrKorekty!.Value, k.KorygowanyNumer, k.KorygowanaDataWystawienia, k.KorygowanaDataSprzedazy, k.KorygowanyNumerKsef,
        k.Przyczyna?.Kod, k.Przyczyna?.Charakter.ToString(), k.Przyczyna?.Opis, StronaFakturyDto.Z(k.NabywcaPrzed), [.. k.PozycjePrzed.Select(PozycjaFakturyDto.Z)],
        [.. k.PodsumowaniePrzed.Select(SumaStawkiDto.Z)], [.. f.PodsumowaniePo.Select(SumaStawkiDto.Z)], k.PodsumowaniePrzed.Sum(s => s.Brutto),
        f.PodsumowaniePo.Sum(s => s.Brutto));
}

public sealed record KorektaSkrotDto(Guid Id, int NrKorekty, string Status, string? Numer, DateOnly DataWystawienia, decimal NettoRazem, decimal VatRazem, decimal BruttoRazem);

/// <summary>Korekty faktury pierwotnej (dla korekty — całego łańcucha) w kolejności.</summary>
[RequiresPermission("faktury.odczyt")]
[AllowApiKey]
public sealed record KorektyFaktury(Guid Id) : IQuery<IReadOnlyList<KorektaSkrotDto>>, ITenantScoped;

internal sealed class KorektyFakturyHandler(IFakturaRepository faktury) : IRequestHandler<KorektyFaktury, Result<IReadOnlyList<KorektaSkrotDto>>>
{
    public async Task<Result<IReadOnlyList<KorektaSkrotDto>>> Handle(KorektyFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } f)
        {
            return FakturySupport.NieIstnieje;
        }

        var korekty = await faktury.KorektyAsync(f.KorygowanaFakturaId ?? f.Id.Value, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<KorektaSkrotDto>>.Success([.. korekty.Select(k => new KorektaSkrotDto(
            k.Id.Value, k.NrKorekty!.Value, k.Status.ToString(), k.Numer, k.DataWystawienia, k.NettoRazem, k.VatRazem, k.BruttoRazem))]);
    }
}

/// <summary>
/// Tworzy szkic korekty do wystawionej faktury (z dzisiejszą datą i stanem po ostatniej korekcie). Dalej szkic edytuje się i wystawia tak jak fakturę.
/// Wskazanie korekty zamiast faktury pierwotnej tworzy kolejną korektę tego samego łańcucha.
/// </summary>
[RequiresPermission("faktury.korekty")]
[AllowApiKey]
public sealed record UtworzKorekteFaktury(Guid Id) : ICommand<FakturaDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => FakturySupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UtworzKorekteFakturyHandler(
    IFakturaRepository faktury, IIdGenerator ids, TimeProvider time, ICustomFieldsService poleWlasne, IRuleSetResolver reguly)
    : IRequestHandler<UtworzKorekteFaktury, Result<FakturaDto>>
{
    public async Task<Result<FakturaDto>> Handle(UtworzKorekteFaktury request, CancellationToken cancellationToken)
    {
        if (await faktury.GetAsync(new FakturaId(request.Id), cancellationToken).ConfigureAwait(false) is not { } wskazana)
        {
            return FakturySupport.NieIstnieje;
        }

        var pierwotna = wskazana;
        if (wskazana.KorygowanaFakturaId is { } korzen)
        {
            if (await faktury.GetAsync(new FakturaId(korzen), cancellationToken).ConfigureAwait(false) is not { } znaleziona)
            {
                return FakturySupport.NieIstnieje;
            }

            pierwotna = znaleziona;
        }

        var korekty = await faktury.KorektyAsync(pierwotna.Id.Value, cancellationToken).ConfigureAwait(false);
        var teraz = time.GetUtcNow();
        var ostatnia = korekty.Count == 0 ? null : korekty[^1];
        var minimalna = (ostatnia ?? pierwotna).DataWystawienia;
        var dzis = DateOnly.FromDateTime(teraz.UtcDateTime);
        var nowa = Faktura.UtworzKorekte(
            new FakturaId(ids.NewId()), FakturaKorygujacaTypDokumentu.KodTypu, pierwotna, ostatnia, dzis < minimalna ? minimalna : dzis, teraz);
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        faktury.Add(nowa.Value);
        var pola = await poleWlasne.ReadAsync(FakturaPolaWlasne.EntityType, pierwotna, pierwotna.Id.Value, true, cancellationToken).ConfigureAwait(false);
        var zapis = await poleWlasne.ApplyAsync(FakturaPolaWlasne.EntityType, nowa.Value, nowa.Value.Id.Value, pola, true, cancellationToken).ConfigureAwait(false);
        return zapis.IsFailure ? zapis.Error : await FakturaOdczyt.DtoAsync(nowa.Value, poleWlasne, reguly, cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class KorektaActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto f)
    {
        ArgumentNullException.ThrowIfNull(f);
        yield return new ActionDefinition(
            new ResourceAction("koryguj", "Wystaw korektę", "POST", $"/api/v1/faktury/{f.Id}/korekty"), "faktury.korekty",
            f.Szkic ? "Szkicu nie koryguje się — można go zmienić." : null);
    }
}

internal sealed class KorektyPermissionProvider : IPermissionProvider
{
    public string Modul => "Faktury";

    public IEnumerable<PermissionDefinition> Permissions => [new("faktury", "korekty", "Tworzenie faktur korygujących")];
}

/// <summary>Pola korekty (przyczyna, aktualizacja danych nabywcy) — tylko na formularzu faktury korygującej.</summary>
internal sealed class KorektaFieldMetadataProvider(FakturaSlownikiKontekst slowniki) : IFieldMetadataProvider<FakturaDto>
{
    private const string Sekcja = "faktura.sekcja.korekta";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<FakturaDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Resource?.Korekta is null)
        {
            return [];
        }

        var e = context.Permissions.Has("faktury.edycja") && context.Resource.Szkic;
        return
        [
            slowniki.PrzyczynyKorekt is { } przyczyny
                ? new("przyczynaKorektyKod", FieldTypes.Enum, "faktura.pole.przyczyna_korekty", 2, Sekcja, Options: przyczyny, Editable: e)
                : new("przyczynaKorektyKod", FieldTypes.Text, "faktura.pole.przyczyna_korekty", 2, Sekcja, MaxLength: 32, Editable: e),
            new("przyczynaKorektyOpis", FieldTypes.Text, "faktura.pole.przyczyna_korekty_opis", 4, Sekcja, MaxLength: Faktura.MaksymalnaDlugoscPrzyczyny, Editable: e),
            new("aktualizujNabywce", FieldTypes.Boolean, "faktura.pole.aktualizuj_nabywce", 6, Sekcja, Editable: e, HasDefault: true),
        ];
    }
}

/// <summary>Układ formularza korekty — osobny od faktury, bo ma dodatkowe pola (ADR-062).</summary>
internal sealed class KorektaFormularzUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne, FakturaSlownikiKontekst slowniki)
    : FormularzUkladZasob<FakturaDto>(katalog)
{
    public override string Klucz => FakturaUklady.Korekta;

    public override string Nazwa => "Faktura korygująca — formularz";

    public override string WymaganeUprawnienie => "faktury.odczyt";

    protected override FakturaDto? Wzorzec => new(
        Guid.Empty, FakturaKorygujacaTypDokumentu.KodTypu, nameof(StatusFaktury.Szkic), null, default, null, null, null, null, string.Empty, string.Empty, string.Empty,
        false, null, null, null, null, [], [], 0m, 0m, 0m, default, null)
    {
        Korekta = new(Guid.Empty, 1, string.Empty, default, null, null, null, null, null, null, [], [], [], 0m, 0m),
    };

    protected override async Task PrzygotujAsync(CancellationToken cancellationToken)
    {
        await slowniki.ZaladujAsync(null, cancellationToken).ConfigureAwait(false);
        await poleWlasne.PreloadAsync(FakturaPolaWlasne.EntityType, cancellationToken).ConfigureAwait(false);
    }
}
