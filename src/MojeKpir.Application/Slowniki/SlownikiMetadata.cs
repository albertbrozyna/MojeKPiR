using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Abstractions.Modules;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.Tenancy.Permissions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.Slowniki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Slowniki;

/// <summary>Moduł słowników własnych (ADR-068). Handlery, metadane, akcje i źródła wbudowane dochodzą ze skanowania assembly; tu tylko rejestr.</summary>
public sealed class SlownikiModule : IModule
{
    public string Name => "Slowniki";

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<RejestrSlownikow>();
    }
}

/// <summary>Pola formularza słownika (zgodne z walidatorami i domeną). Kod edytowalny tylko przy tworzeniu; słownik wbudowany tylko do odczytu.</summary>
internal sealed class SlownikFieldMetadataProvider : IFieldMetadataProvider<SlownikDto>
{
    public IEnumerable<FieldMetadata> GetFields(FormMetadataContext<SlownikDto> context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var edytowalne = context.Permissions.Has("slowniki.edycja") && context.Resource is not { Wbudowany: true };
        const string Sekcja = "ui.slownik.sekcja.dane";
        yield return new FieldMetadata(
            "kod", FieldTypes.Text, "ui.slownik.pole.kod", 10, Sekcja, true, null, SlownikWlasny.MaksymalnaDlugoscKodu, null, null, "^[a-z0-9][a-z0-9_.-]*$",
            Editable: edytowalne && context.Resource is null);
        yield return new FieldMetadata("nazwa", FieldTypes.Text, "ui.slownik.pole.nazwa", 20, Sekcja, true, null, SlownikWlasny.MaksymalnaDlugoscNazwy, Editable: edytowalne);
        yield return new FieldMetadata("opis", FieldTypes.Textarea, "ui.slownik.pole.opis", 30, Sekcja, false, null, SlownikWlasny.MaksymalnaDlugoscOpisu, Editable: edytowalne);
        yield return new FieldMetadata("aktywny", FieldTypes.Boolean, "ui.slownik.pole.aktywny", 40, Sekcja, Editable: false);
    }
}

internal sealed class SlownikListMetadataProvider : IListMetadataProvider<SlownikDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("kod", "ui.slownik.pole.kod", FieldTypes.Text, 10),
            new("nazwaWyswietlana", "ui.slownik.pole.nazwa", FieldTypes.Text, 20),
            new("liczbaPozycji", "ui.slownik.kolumna.liczba_pozycji", FieldTypes.DecimalNumber, 30),
            new("aktywny", "ui.slownik.pole.aktywny", FieldTypes.Boolean, 40),
            new("wbudowany", "ui.slownik.kolumna.wbudowany", FieldTypes.Boolean, 50),
        ],
        [
            new("q", "ui.slownik.filtr.q", FieldTypes.Text),
            new("aktywne", "ui.slownik.pole.aktywny", FieldTypes.Boolean),
        ],
        []);
}

/// <summary>Zasoby układów interfejsu słowników (ADR-062): formularz i lista.</summary>
public static class SlownikUklady
{
    public const string Formularz = "slownik.formularz";
    public const string Lista = "slownik.lista";
}

internal sealed class SlownikFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<SlownikDto>(katalog)
{
    public override string Klucz => SlownikUklady.Formularz;

    public override string Nazwa => "Słownik — formularz";

    public override string WymaganeUprawnienie => "slowniki.odczyt";
}

internal sealed class SlownikListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<SlownikDto>(katalog)
{
    public override string Klucz => SlownikUklady.Lista;

    public override string Nazwa => "Słowniki — lista";

    public override string WymaganeUprawnienie => "slowniki.odczyt";
}

public sealed record SlownikMetadaneFormularza(IReadOnlyList<FieldMetadata> Pola, UkladZastosowanyDto? Uklad = null);

[RequiresPermission("slowniki.odczyt")]
public sealed record MetadaneFormularzaSlownika(Guid? Id) : IQuery<SlownikMetadaneFormularza>, ITenantScoped;

internal sealed class MetadaneFormularzaSlownikaHandler(
    ISlownikWlasnyRepository slowniki, ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, Tlumaczenia.ITranslator translator)
    : IRequestHandler<MetadaneFormularzaSlownika, Result<SlownikMetadaneFormularza>>
{
    public async Task<Result<SlownikMetadaneFormularza>> Handle(MetadaneFormularzaSlownika request, CancellationToken cancellationToken)
    {
        SlownikDto? zasob = null;
        if (request.Id is { } id)
        {
            if (await slowniki.GetAsync(new SlownikWlasnyId(id), cancellationToken).ConfigureAwait(false) is not { } s)
            {
                return SlownikiSupport.NieIstnieje;
            }

            zasob = SlownikiSupport.Z(s, translator);
        }

        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var context = new ActionContext(efektywne?.Codes ?? new HashSet<string>());
        var (pola, uklad) = await uklady.ZastosujFormularzAsync(SlownikUklady.Formularz, catalog.Fields(new FormMetadataContext<SlownikDto>(zasob, context)), cancellationToken)
            .ConfigureAwait(false);
        return new SlownikMetadaneFormularza(pola, uklad);
    }
}

[RequiresPermission("slowniki.odczyt")]
public sealed record MetadaneListySlownikow : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneListySlownikowHandler(ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady)
    : IRequestHandler<MetadaneListySlownikow, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneListySlownikow request, CancellationToken cancellationToken)
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        return await uklady.ZastosujListeAsync(SlownikUklady.Lista, catalog.List<SlownikDto>(new ActionContext(efektywne?.Codes ?? new HashSet<string>())), cancellationToken)
            .ConfigureAwait(false);
    }
}

// ---------- Akcje, uprawnienia, nawigacja ----------

internal sealed class SlownikActionProvider : IActionProvider<SlownikDto>
{
    public IEnumerable<ActionDefinition> GetActions(SlownikDto s)
    {
        ArgumentNullException.ThrowIfNull(s);
        if (s.Wbudowany || s.Id is not { } id)
        {
            yield break;
        }

        var baza = $"/api/v1/slowniki/{id}";
        yield return new ActionDefinition(new ResourceAction("edytuj", "Edytuj", "PUT", baza), "slowniki.edycja");
        yield return new ActionDefinition(new ResourceAction("dodaj-pozycje", "Dodaj pozycję", "POST", $"{baza}/pozycje"), "slowniki.edycja");
        yield return s.Aktywny
            ? new ActionDefinition(new ResourceAction("dezaktywuj", "Dezaktywuj", "POST", $"{baza}/dezaktywuj"), "slowniki.edycja")
            : new ActionDefinition(new ResourceAction("aktywuj", "Aktywuj", "POST", $"{baza}/aktywuj"), "slowniki.edycja");
    }
}

/// <summary>Opis typu zasobu „slownik” dla katalogu akcji i dostosowań przycisków (kody zgodne z <see cref="SlownikActionProvider"/>).</summary>
internal sealed class SlownikActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        SlownikiSupport.TypZasobu, "Słownik", typeof(SlownikDto), r => ((SlownikDto)r).Id?.ToString() ?? ((SlownikDto)r).Kod,
        [
            new ActionDescriptor("edytuj", "Edytuj", "slowniki.edycja"),
            new ActionDescriptor("dodaj-pozycje", "Dodaj pozycję", "slowniki.edycja"),
            new ActionDescriptor("dezaktywuj", "Dezaktywuj", "slowniki.edycja"),
            new ActionDescriptor("aktywuj", "Aktywuj", "slowniki.edycja"),
        ]);
}

internal sealed class SlownikiPermissionProvider : IPermissionProvider
{
    public string Modul => "Slowniki";

    public IEnumerable<PermissionDefinition> Permissions =>
    [
        new("slowniki", "odczyt", "Podgląd słowników własnych i ich pozycji (listy wyboru)"),
        new("slowniki", "edycja", "Tworzenie i edycja słowników własnych oraz ich pozycji, dezaktywacja"),
    ];
}

internal sealed class SlownikiNavigationProvider : Navigation.INavigationProvider
{
    public IEnumerable<Navigation.NavigationItem> Items =>
    [
        new("slowniki", "Słowniki", "/ustawienia/slowniki", "list", "slowniki.odczyt", 28, "Ustawienia"),
    ];
}
