using FluentValidation;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Paging;
using MojeKpir.Application.Abstractions.Persistence;
using MojeKpir.Application.Identity.Abstractions;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Security;
using MojeKpir.Application.Tenancy;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat;

public interface IWplatyVatRepository
{
    void Add(WplataVat wplata);

    void Remove(WplataVat wplata);

    Task<WplataVat?> GetAsync(WplataVatId id, CancellationToken cancellationToken);

    /// <summary>Wszystkie wpłaty firmy (kilkanaście rocznie), rosnąco wg dnia.</summary>
    Task<IReadOnlyList<WplataVat>> WszystkieAsync(CancellationToken cancellationToken);
}

public sealed record WplataVatDto(Guid Id, DateOnly Data, string Okres, decimal Kwota, string? Opis)
{
    internal static WplataVatDto Z(WplataVat w) => new(w.Id.Value, w.Data, w.Okres, w.Kwota, w.Opis);
}

/// <summary>Wpłaty wg roku okresu, którego dotyczą; od najnowszych.</summary>
[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record ListaWplatVat(int? Rok) : IQuery<CursorPage<WplataVatDto>>, ITenantScoped;

internal sealed class ListaWplatVatHandler(IWplatyVatRepository wplaty) : IRequestHandler<ListaWplatVat, Result<CursorPage<WplataVatDto>>>
{
    public async Task<Result<CursorPage<WplataVatDto>>> Handle(ListaWplatVat request, CancellationToken cancellationToken) =>
        new CursorPage<WplataVatDto>(
            [.. (await wplaty.WszystkieAsync(cancellationToken).ConfigureAwait(false)).Where(w => request.Rok is null || w.Rok == request.Rok).Reverse().Select(WplataVatDto.Z)], null);
}

/// <summary><paramref name="Okres"/>: <c>RRRR-MM</c> przy rozliczeniu miesięcznym albo <c>RRRR-Qn</c> przy kwartalnym.</summary>
public sealed record WplataVatDane(DateOnly Data, string Okres, decimal Kwota, string? Opis = null);

[RequiresPermission("vat.edycja")]
[AllowApiKey]
public sealed record ZarejestrujWplateVat(WplataVatDane Dane) : ICommand<WplataVatDto>, ITenantScoped, IAuditSubject, Tenancy.Idempotency.IIdempotentCommand
{
    public string? IdempotencyKey { get; init; }

    string IAuditSubject.ResourceType => "vat-wplata";

    string IAuditSubject.ResourceId => Dane.Okres;
}

public sealed class ZarejestrujWplateVatValidator : AbstractValidator<ZarejestrujWplateVat>
{
    public ZarejestrujWplateVatValidator()
    {
        RuleFor(x => x.Dane.Okres).Must(o => LiczeniePit.Parsuj(o) is { Rodzaj: not RodzajOkresu.Rok }).OverridePropertyName("okres").WithMessage("Okres w postaci RRRR-MM albo RRRR-Qn.");
        RuleFor(x => x.Dane.Data).Must(d => d.Year is >= 2000 and <= 2200).OverridePropertyName("data").WithMessage("Podaj datę z lat 2000–2200.");
    }
}

internal sealed class ZarejestrujWplateVatHandler(IWplatyVatRepository wplaty, ITenantContext tenant, IIdGenerator ids, IBusinessCalendar kalendarz, TimeProvider time)
    : IRequestHandler<ZarejestrujWplateVat, Result<WplataVatDto>>
{
    public Task<Result<WplataVatDto>> Handle(ZarejestrujWplateVat request, CancellationToken cancellationToken) => Task.FromResult(Zapisz(request.Dane));

    private Result<WplataVatDto> Zapisz(WplataVatDane d)
    {
        if (tenant.Current is not { } tenantId)
        {
            return TenancyErrors.NoTenant;
        }

        var w = WplataVat.Utworz(new WplataVatId(ids.NewId()), tenantId, d.Data, LiczeniePit.Parsuj(d.Okres)!.Value, d.Kwota, d.Opis, kalendarz.Today(), time.GetUtcNow());
        if (w.IsFailure)
        {
            return w.Error;
        }

        wplaty.Add(w.Value);
        return WplataVatDto.Z(w.Value);
    }
}

[RequiresPermission("vat.edycja")]
public sealed record UsunWplateVat(Guid Id) : ICommand, ITenantScoped, IAuditSubject
{
    string IAuditSubject.ResourceType => "vat-wplata";

    string IAuditSubject.ResourceId => Id.ToString();
}

internal sealed class UsunWplateVatHandler(IWplatyVatRepository wplaty) : IRequestHandler<UsunWplateVat, Result>
{
    public async Task<Result> Handle(UsunWplateVat request, CancellationToken cancellationToken)
    {
        if (await wplaty.GetAsync(new WplataVatId(request.Id), cancellationToken).ConfigureAwait(false) is not { } w)
        {
            return Error.NotFound("vat.wplata_nie_istnieje", "Wpłata nie istnieje.");
        }

        wplaty.Remove(w);
        return Result.Success();
    }
}

// ---------- Metadane ekranu ----------

internal sealed class WplatyVatListMetadataProvider : IListMetadataProvider<WplataVatDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("data", "vat.pole.data_wplaty", FieldTypes.Date, 10),
            new("okres", "vat.pole.okres", FieldTypes.Text, 20),
            new("kwota", "vat.pole.kwota_wplaty", FieldTypes.Money, 30),
            new("opis", "vat.pole.opis_wplaty", FieldTypes.Text, 40),
        ],
        [new("rok", "vat.filtr.rok", FieldTypes.DecimalNumber)],
        []);
}

internal sealed class WplataVatFormularz : IFieldMetadataProvider<WplataVatDane>
{
    private const string Sekcja = "vat.sekcja.wplata";

    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<WplataVatDane> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var e = context.Permissions.Has("vat.edycja");
        return
        [
            new("data", FieldTypes.Date, "vat.pole.data_wplaty", 10, Sekcja, Required: true, Editable: e),
            new("okres", FieldTypes.Text, "vat.pole.okres_wplaty", 20, Sekcja, Required: true, MaxLength: 7, Pattern: "^[0-9]{4}-(0[1-9]|1[0-2]|Q[1-4])$", Editable: e),
            new("kwota", FieldTypes.Money, "vat.pole.kwota_wplaty", 30, Sekcja, Required: true, Min: 0.01m, Max: WplataVat.MaksymalnaKwota, Editable: e),
            new("opis", FieldTypes.Text, "vat.pole.opis_wplaty", 40, Sekcja, MaxLength: WplataVat.MaksymalnaDlugoscOpisu, Editable: e),
        ];
    }
}

internal sealed class VatWplatyUklad(FormMetadataCatalog katalog) : ListaUkladZasob<WplataVatDto>(katalog)
{
    public const string Zasob = "vat.wplaty.lista";

    public override string Klucz => Zasob;

    public override string Nazwa => "Wpłaty VAT — lista";

    public override string WymaganeUprawnienie => "vat.odczyt";
}

internal sealed class VatWplataUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<WplataVatDane>(katalog)
{
    public const string Zasob = "vat.wplata";

    public override string Klucz => Zasob;

    public override string Nazwa => "Wpłata VAT — formularz";

    public override string WymaganeUprawnienie => "vat.odczyt";
}

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyWplatVat : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("vat.odczyt")]
[AllowApiKey]
public sealed record MetadaneWplatyVat : IQuery<VatMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneWplatVatHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListyWplatVat, Result<ListMetadata>>, IRequestHandler<MetadaneWplatyVat, Result<VatMetadaneFormularza>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListyWplatVat request, CancellationToken cancellationToken) =>
        await uklady.ZastosujListeAsync(
            VatWplatyUklad.Zasob, catalog.List<WplataVatDto>(await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);

    public async Task<Result<VatMetadaneFormularza>> Handle(MetadaneWplatyVat request, CancellationToken cancellationToken)
    {
        var context = await VatMetadaneSupport.KontekstAsync(permissions, cancellationToken).ConfigureAwait(false);
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(
            VatWplataUklad.Zasob, catalog.Fields(new FormMetadataContext<WplataVatDane>(null, context)), cancellationToken).ConfigureAwait(false);
        return new VatMetadaneFormularza(pola, uklad);
    }
}
