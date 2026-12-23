using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Slowniki;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Wbudowana kategoria kosztu z danych reguł (ADR-078); nazwa to klucz tłumaczenia <c>zakup.kategoria.{Kod}</c>.</summary>
public sealed record KategoriaKosztuReguly(string Kod, string PoleKpir, decimal ProcentVat, decimal ProcentKup, string Jednostka);

/// <summary>Zasady dokumentów zakupu: próg faktury uproszczonej i ostatni dzień, w którym paragon z NIP może być fakturą.</summary>
public sealed record ZasadyZakupu(decimal ProgFakturyUproszczonej, DateOnly? ParagonJakoFakturaDo);

public static class ZakupRuleKeys
{
    public static readonly RuleKey<IReadOnlyList<KategoriaKosztuReguly>> Kategorie = new("zakup.kategorie_kosztow");

    public static readonly RuleKey<ZasadyZakupu> Zasady = new("zakup.zasady");
}

internal sealed class ZakupRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(ZakupRuleKeys.Kategorie.Name, typeof(IReadOnlyList<KategoriaKosztuReguly>), "Wbudowane kategorie kosztów: pole księgi, domyślne odliczenie VAT i część będąca kosztem podatkowym", "słownik"),
        new(ZakupRuleKeys.Zasady.Name, typeof(ZasadyZakupu), "Zasady dokumentów zakupu (paragon z NIP jako faktura uproszczona)", "zasady"),
    ];
}

public sealed record KategoriaKosztuDane(string? Kod, string? Nazwa, string? PoleKpir, decimal ProcentVat, decimal ProcentKup, bool Aktywna = true, IReadOnlyDictionary<string, string>? Tlumaczenia = null);

/// <summary><paramref name="Id"/> = <c>null</c> dla kategorii wbudowanej, której firma nie zmieniła.</summary>
public sealed record KategoriaKosztuDto(
    Guid? Id, string Kod, string Nazwa, string PoleKpir, decimal ProcentVat, decimal ProcentKup, bool Aktywna, bool Wbudowana, IReadOnlyDictionary<string, string>? Tlumaczenia = null)
    : IAuditSubject
{
    string IAuditSubject.ResourceType => KategorieKosztowSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id?.ToString() ?? Kod;
}

public interface IKategoriaKosztuRepository
{
    void Add(KategoriaKosztu kategoria);

    void Remove(KategoriaKosztu kategoria);

    Task<KategoriaKosztu?> GetAsync(KategoriaKosztuId id, CancellationToken cancellationToken);

    Task<IReadOnlyList<KategoriaKosztu>> ListAsync(CancellationToken cancellationToken);
}

public static class KategorieKosztowSupport
{
    public const string TypZasobu = "kategoria-kosztu";
    public const int MaksymalnaLiczba = 200;
    public static readonly Error NieIstnieje = Error.NotFound("kategoria_kosztu.nie_istnieje", "Kategoria kosztu nie istnieje.");

    internal static KategoriaKosztuDto Z(KategoriaKosztu k, bool wbudowana, ITranslator translator) => new(
        k.Id.Value, k.Kod, translator.Label(k.Nazwa, k.Kod), k.PoleKpir, k.ProcentVat, k.ProcentKup, k.Aktywna, wbudowana,
        Slowniki.SlownikiSupport.Tlumaczenia(k.Nazwa));

    /// <summary>Pola wzoru, w których można ująć koszt: kwotowe kolumny zakupu towarów i wydatków, bez pól wyliczanych.</summary>
    internal static IEnumerable<PoleKpir> PolaKosztowe(WzorKpir wzor) => wzor.Pola.Where(p =>
        p is { Rodzaj: RodzajPolaKpir.Kwota, Grupa: GrupaPolaKpir.ZakupTowarow or GrupaPolaKpir.Wydatki, SumaZ: not { Count: > 0 } });
}

/// <summary>Kategorie obowiązujące w firmie: wbudowane (dane reguł na dzień) z nadpisaniami i dodatkami firmy.</summary>
public sealed class KategorieKosztowRejestr(IKategoriaKosztuRepository kategorie, IRuleSetResolver reguly, ITranslator translator, TimeProvider time)
{
    public DateOnly Dzis => DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);

    public async Task<Result<IReadOnlyList<KategoriaKosztuDto>>> WszystkieAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var wbudowane = (await reguly.ForAsync(dzien, cancellationToken).ConfigureAwait(false)).Get(ZakupRuleKeys.Kategorie);
        if (wbudowane.IsFailure)
        {
            return wbudowane.Error;
        }

        var wlasne = (await kategorie.ListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(k => k.Kod, StringComparer.Ordinal);
        var wynik = new List<KategoriaKosztuDto>();
        foreach (var w in wbudowane.Value)
        {
            wynik.Add(wlasne.Remove(w.Kod, out var nadpisana)
                ? KategorieKosztowSupport.Z(nadpisana, true, translator)
                : new(null, w.Kod, translator.T($"zakup.kategoria.{w.Kod}"), w.PoleKpir, w.ProcentVat, w.ProcentKup, true, true));
        }

        wynik.AddRange(wlasne.Values.OrderBy(k => k.Kod, StringComparer.Ordinal).Select(k => KategorieKosztowSupport.Z(k, false, translator)));
        return wynik;
    }

    public async Task<bool> JestWbudowanaAsync(string kod, CancellationToken cancellationToken) =>
        (await reguly.ForAsync(Dzis, cancellationToken).ConfigureAwait(false)).Get(ZakupRuleKeys.Kategorie) is { IsSuccess: true } w && w.Value.Any(k => k.Kod == kod);

    internal async Task<Result<IReadOnlyList<PoleKpir>>> PolaKosztoweAsync(DateOnly dzien, CancellationToken cancellationToken)
    {
        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, dzien, cancellationToken).ConfigureAwait(false);
        return wzor.IsFailure ? wzor.Error : KategorieKosztowSupport.PolaKosztowe(wzor.Value).ToList();
    }

    internal async Task<Result> SprawdzPoleAsync(string? pole, CancellationToken cancellationToken)
    {
        var pola = await PolaKosztoweAsync(Dzis, cancellationToken).ConfigureAwait(false);
        if (pola.IsFailure)
        {
            return pola.Error;
        }

        return pola.Value.Any(p => string.Equals(p.Kod, pole?.Trim(), StringComparison.Ordinal))
            ? Result.Success()
            : Error.Validation(
                "kategoria_kosztu.pole", "Pole nie jest kolumną kosztową obowiązującego wzoru księgi.",
                new Dictionary<string, string[]> { ["poleKpir"] = [$"Dozwolone pola: {string.Join(", ", pola.Value.Select(p => p.Kod))}."] });
    }
}

[RequiresPermission("zakupy.odczyt")]
[AllowApiKey]
public sealed record ListaKategoriiKosztow(DateOnly? NaDzien = null) : IQuery<IReadOnlyList<KategoriaKosztuDto>>, ITenantScoped;

internal sealed class ListaKategoriiKosztowHandler(KategorieKosztowRejestr rejestr) : IRequestHandler<ListaKategoriiKosztow, Result<IReadOnlyList<KategoriaKosztuDto>>>
{
    public Task<Result<IReadOnlyList<KategoriaKosztuDto>>> Handle(ListaKategoriiKosztow request, CancellationToken cancellationToken) =>
        rejestr.WszystkieAsync(request.NaDzien ?? rejestr.Dzis, cancellationToken);
}

public sealed class KategoriaKosztuDaneValidator : AbstractValidator<KategoriaKosztuDane>
{
    public KategoriaKosztuDaneValidator()
    {
        RuleFor(x => x.Nazwa).NotEmpty().MaximumLength(KategoriaKosztu.MaksymalnaDlugoscNazwy);
        RuleFor(x => x.PoleKpir).NotEmpty().MaximumLength(KategoriaKosztu.MaksymalnaDlugoscPola);
        RuleFor(x => x.ProcentVat).InclusiveBetween(0, 100);
        RuleFor(x => x.ProcentKup).InclusiveBetween(0, 100);
    }
}

/// <summary>Nowa kategoria firmy albo nadpisanie wbudowanej (ten sam kod).</summary>
[RequiresPermission("kategorie-kosztow.zarzadzaj")]
[AllowApiKey]
public sealed record UtworzKategorieKosztu(KategoriaKosztuDane Dane) : ICommand<KategoriaKosztuDto>, ITenantScoped;

public sealed class UtworzKategorieKosztuValidator : AbstractValidator<UtworzKategorieKosztu>
{
    public UtworzKategorieKosztuValidator()
    {
        RuleFor(x => x.Dane).NotNull().SetValidator(new KategoriaKosztuDaneValidator());
        RuleFor(x => x.Dane.Kod).NotEmpty().MaximumLength(KategoriaKosztu.MaksymalnaDlugoscKodu).When(x => x.Dane is not null);
    }
}

internal sealed class UtworzKategorieKosztuHandler(IKategoriaKosztuRepository kategorie, KategorieKosztowRejestr rejestr, ITenantContext tenant, IIdGenerator ids, ITranslator translator)
    : IRequestHandler<UtworzKategorieKosztu, Result<KategoriaKosztuDto>>
{
    public async Task<Result<KategoriaKosztuDto>> Handle(UtworzKategorieKosztu request, CancellationToken cancellationToken)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var d = request.Dane;
        var nazwa = SlownikWlasny.Tekst(new TekstWielojezyczny(d.Nazwa, d.Tlumaczenia), KategoriaKosztu.MaksymalnaDlugoscNazwy, "nazwa");
        if (nazwa.IsFailure)
        {
            return nazwa.Error;
        }

        var nowa = KategoriaKosztu.Utworz(new KategoriaKosztuId(ids.NewId()), tenantId, d.Kod, nazwa.Value, d.PoleKpir, d.ProcentVat, d.ProcentKup, d.Aktywna);
        if (nowa.IsFailure)
        {
            return nowa.Error;
        }

        var pole = await rejestr.SprawdzPoleAsync(d.PoleKpir, cancellationToken).ConfigureAwait(false);
        if (pole.IsFailure)
        {
            return pole.Error;
        }

        var istniejace = await kategorie.ListAsync(cancellationToken).ConfigureAwait(false);
        if (istniejace.Any(k => k.Kod == nowa.Value.Kod))
        {
            return Error.Conflict("kategoria_kosztu.kod_zajety", "Kategoria o tym kodzie już istnieje.");
        }

        if (istniejace.Count >= KategorieKosztowSupport.MaksymalnaLiczba)
        {
            return Error.BusinessRule("kategoria_kosztu.limit", "Osiągnięto limit liczby kategorii kosztów w firmie.");
        }

        kategorie.Add(nowa.Value);
        return KategorieKosztowSupport.Z(nowa.Value, await rejestr.JestWbudowanaAsync(nowa.Value.Kod, cancellationToken).ConfigureAwait(false), translator);
    }
}

[RequiresPermission("kategorie-kosztow.zarzadzaj")]
[AllowApiKey]
public sealed record ZmienKategorieKosztu(Guid Id, KategoriaKosztuDane Dane) : ICommand<KategoriaKosztuDto>, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KategorieKosztowSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

public sealed class ZmienKategorieKosztuValidator : AbstractValidator<ZmienKategorieKosztu>
{
    public ZmienKategorieKosztuValidator() => RuleFor(x => x.Dane).NotNull().SetValidator(new KategoriaKosztuDaneValidator());
}

internal sealed class ZmienKategorieKosztuHandler(IKategoriaKosztuRepository kategorie, KategorieKosztowRejestr rejestr, ITranslator translator)
    : IRequestHandler<ZmienKategorieKosztu, Result<KategoriaKosztuDto>>
{
    public async Task<Result<KategoriaKosztuDto>> Handle(ZmienKategorieKosztu request, CancellationToken cancellationToken)
    {
        if (await kategorie.GetAsync(new KategoriaKosztuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } k)
        {
            return KategorieKosztowSupport.NieIstnieje;
        }

        var d = request.Dane;
        var nazwa = SlownikWlasny.Tekst(new TekstWielojezyczny(d.Nazwa, d.Tlumaczenia), KategoriaKosztu.MaksymalnaDlugoscNazwy, "nazwa");
        if (nazwa.IsFailure)
        {
            return nazwa.Error;
        }

        var pole = await rejestr.SprawdzPoleAsync(d.PoleKpir, cancellationToken).ConfigureAwait(false);
        if (pole.IsFailure)
        {
            return pole.Error;
        }

        var wynik = k.Zmien(nazwa.Value, d.PoleKpir, d.ProcentVat, d.ProcentKup, d.Aktywna);
        return wynik.IsFailure
            ? wynik.Error
            : KategorieKosztowSupport.Z(k, await rejestr.JestWbudowanaAsync(k.Kod, cancellationToken).ConfigureAwait(false), translator);
    }
}

/// <summary>Usuwa nadpisanie kategorii wbudowanej (wraca wersja domyślna). Własnej kategorii się nie usuwa — dezaktywuje.</summary>
[RequiresPermission("kategorie-kosztow.zarzadzaj")]
[AllowApiKey]
public sealed record PrzywrocKategorieKosztu(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => KategorieKosztowSupport.TypZasobu;

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class PrzywrocKategorieKosztuHandler(IKategoriaKosztuRepository kategorie, KategorieKosztowRejestr rejestr) : IRequestHandler<PrzywrocKategorieKosztu, Result>
{
    public async Task<Result> Handle(PrzywrocKategorieKosztu request, CancellationToken cancellationToken)
    {
        if (await kategorie.GetAsync(new KategoriaKosztuId(request.Id), cancellationToken).ConfigureAwait(false) is not { } k)
        {
            return KategorieKosztowSupport.NieIstnieje;
        }

        if (!await rejestr.JestWbudowanaAsync(k.Kod, cancellationToken).ConfigureAwait(false))
        {
            return Error.BusinessRule("kategoria_kosztu.wlasna", "Własnej kategorii nie można usunąć — dezaktywuj ją.");
        }

        kategorie.Remove(k);
        return Result.Success();
    }
}

// ---------- Metadane formularza ----------

/// <summary>Słownik pól kosztowych księgi do formularza kategorii (z wzoru na dziś).</summary>
public sealed class KategoriaKosztuSlownikiKontekst(KategorieKosztowRejestr rejestr)
{
    public IReadOnlyList<FieldOption> Pola { get; private set; } = [];

    public async Task ZaladujAsync(CancellationToken cancellationToken)
    {
        var pola = await rejestr.PolaKosztoweAsync(rejestr.Dzis, cancellationToken).ConfigureAwait(false);
        Pola = pola.IsSuccess ? [.. pola.Value.Select(p => new FieldOption(p.Kod, $"kpir.pole.{p.Kod}"))] : [];
    }
}

internal sealed class KategoriaKosztuFieldMetadataProvider(KategoriaKosztuSlownikiKontekst slowniki) : IFieldMetadataProvider<KategoriaKosztuDto>
{
    private const string Sekcja = "zakup.sekcja.kategoria";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<KategoriaKosztuDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("kategorie-kosztow.zarzadzaj");
        return
        [
            new("kod", FieldTypes.Text, "zakup.kategoria_pole.kod", 10, Sekcja, Required: true, MaxLength: KategoriaKosztu.MaksymalnaDlugoscKodu, Pattern: "^[a-z0-9][a-z0-9_]*$", Editable: e),
            new("nazwa", FieldTypes.Text, "zakup.kategoria_pole.nazwa", 20, Sekcja, Required: true, MaxLength: KategoriaKosztu.MaksymalnaDlugoscNazwy, Editable: e),
            new("poleKpir", FieldTypes.Enum, "zakup.kategoria_pole.pole_kpir", 30, Sekcja, Required: true, Options: slowniki.Pola, Editable: e),
            new("procentVat", FieldTypes.DecimalNumber, "zakup.pozycja.procent_vat", 40, Sekcja, Required: true, Min: 0m, Max: 100m, Editable: e),
            new("procentKup", FieldTypes.DecimalNumber, "zakup.pozycja.procent_kup", 50, Sekcja, Required: true, Min: 0m, Max: 100m, Editable: e),
            new("aktywna", FieldTypes.Boolean, "zakup.kategoria_pole.aktywna", 60, Sekcja, Editable: e, HasDefault: true),
        ];
    }
}

internal sealed class KategoriaKosztuUklad(FormMetadataCatalog katalog, KategoriaKosztuSlownikiKontekst slowniki) : FormularzUkladZasob<KategoriaKosztuDto>(katalog)
{
    public const string KluczUkladu = "kategoria_kosztu.formularz";

    public override string Klucz => KluczUkladu;

    public override string Nazwa => "Kategoria kosztu — formularz";

    public override string WymaganeUprawnienie => "zakupy.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => slowniki.ZaladujAsync(cancellationToken);
}

public sealed record KategoriaKosztuMetadane(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad = null);

[RequiresPermission("zakupy.odczyt")]
[AllowApiKey]
public sealed record MetadaneKategoriiKosztu : IQuery<KategoriaKosztuMetadane>, ITenantScoped;

internal sealed class MetadaneKategoriiKosztuHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, KategoriaKosztuSlownikiKontekst slowniki)
    : IRequestHandler<MetadaneKategoriiKosztu, Result<KategoriaKosztuMetadane>>
{
    public async Task<Result<KategoriaKosztuMetadane>> Handle(MetadaneKategoriiKosztu request, CancellationToken cancellationToken)
    {
        await slowniki.ZaladujAsync(cancellationToken).ConfigureAwait(false);
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            KategoriaKosztuUklad.KluczUkladu,
            catalog.Fields(new FormMetadataContext<KategoriaKosztuDto>(null, new ActionContext(efektywne?.Codes ?? new HashSet<string>()))), cancellationToken).ConfigureAwait(false);
        return new KategoriaKosztuMetadane(pola, uklad);
    }
}
