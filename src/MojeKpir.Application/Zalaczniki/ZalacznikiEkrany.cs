using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Navigation;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Zalaczniki;

namespace MojeKpir.Application.Zalaczniki;

/// <summary>Zasoby układów interfejsu załączników (ADR-062).</summary>
public static class ZalacznikiUklady
{
    public const string Lista = "zalaczniki.lista";
    public const string Kandydaci = "zalaczniki.kandydaci";
}

internal static class ZalacznikiPola
{
    public const string TypWlasciciela = "wlascicielTyp";
    public const string TypTresci = "typTresci";

    /// <summary>Format kolumny: rozmiar w bajtach pokazywany jako KiB/MiB.</summary>
    public const string FormatRozmiaru = "bajty";

    public static IReadOnlyList<FieldOption> Statusy { get; } = [.. Enum.GetNames<StatusSkanu>().Select(n => new FieldOption(n, $"zalaczniki.status.{n}"))];
}

internal sealed class ZalacznikListMetadataProvider : IListMetadataProvider<ZalacznikDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("nazwa", "zalaczniki.pole.nazwa", FieldTypes.Text, 10),
            new(ZalacznikiPola.TypWlasciciela, "zalaczniki.pole.wlasciciel_typ", FieldTypes.Enum, 20),
            new("opis", "zalaczniki.pole.opis", FieldTypes.Text, 30),
            new("tagi", "zalaczniki.pole.tagi", FieldTypes.Text, 40),
            new("aktualnaWersja", "zalaczniki.pole.wersja", FieldTypes.WholeNumber, 50),
            new("rozmiar", "zalaczniki.pole.rozmiar", FieldTypes.WholeNumber, 60, Format: ZalacznikiPola.FormatRozmiaru),
            new("statusSkanu", "zalaczniki.pole.status", FieldTypes.Enum, 70, Options: ZalacznikiPola.Statusy),
            new("retencjaDo", "zalaczniki.pole.retencja_do", FieldTypes.Date, 80),
            new("utworzonoO", "zalaczniki.pole.dodano", FieldTypes.Date, 90),
        ],
        [
            new("q", "zalaczniki.filtr.q", FieldTypes.Text),
            new("tag", "zalaczniki.filtr.tag", FieldTypes.Text),
            new(ZalacznikiPola.TypWlasciciela, "zalaczniki.pole.wlasciciel_typ", FieldTypes.Enum),
            new(ZalacznikiPola.TypTresci, "zalaczniki.filtr.typ_tresci", FieldTypes.Enum),
            new("kwarantanna", "zalaczniki.filtr.kwarantanna", FieldTypes.Boolean),
            new("usuniete", "zalaczniki.filtr.usuniete", FieldTypes.Boolean),
        ],
        []);
}

internal sealed class KandydatListMetadataProvider : IListMetadataProvider<KandydatDoUsunieciaDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("nazwa", "zalaczniki.pole.nazwa", FieldTypes.Text, 10),
            new("retencjaDo", "zalaczniki.pole.retencja_do", FieldTypes.Date, 20),
            new(ZalacznikiPola.TypWlasciciela, "zalaczniki.pole.wlasciciel_typ", FieldTypes.Enum, 30),
            new("opis", "zalaczniki.pole.opis", FieldTypes.Text, 40),
            new("tagi", "zalaczniki.pole.tagi", FieldTypes.Text, 50),
        ],
        [],
        []);
}

internal sealed class ZalacznikiListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<ZalacznikDto>(katalog)
{
    public override string Klucz => ZalacznikiUklady.Lista;

    public override string Nazwa => "Załączniki — lista";

    public override string WymaganeUprawnienie => "zalaczniki.odczyt";
}

internal sealed class ZalacznikiKandydaciUklad(FormMetadataCatalog katalog) : ListaUkladZasob<KandydatDoUsunieciaDto>(katalog)
{
    public override string Klucz => ZalacznikiUklady.Kandydaci;

    public override string Nazwa => "Załączniki po upływie retencji — lista";

    public override string WymaganeUprawnienie => "zalaczniki.usun";
}

[RequiresPermission("zalaczniki.odczyt")]
[AllowApiKey]
public sealed record MetadaneListyZalacznikow : IQuery<ListMetadata>, ITenantScoped;

[RequiresPermission("zalaczniki.usun")]
public sealed record MetadaneListyKandydatow : IQuery<ListMetadata>, ITenantScoped;

/// <summary>Opcje filtrów pochodzą z rejestru właścicieli (także z pluginów) i z konfiguracji typów plików, więc dokłada je zapytanie.</summary>
internal sealed class MetadaneZalacznikowHandler(
    ICurrentPermissions permissions, FormMetadataCatalog catalog, IUkladyUiApplier uklady, WlascicieleZalacznikow wlasciciele, IOptions<ZalacznikiOptions> options)
    : IRequestHandler<MetadaneListyZalacznikow, Result<ListMetadata>>, IRequestHandler<MetadaneListyKandydatow, Result<ListMetadata>>
{
    public Task<Result<ListMetadata>> Handle(MetadaneListyZalacznikow request, CancellationToken cancellationToken) =>
        ListaAsync<ZalacznikDto>(ZalacznikiUklady.Lista, cancellationToken);

    public Task<Result<ListMetadata>> Handle(MetadaneListyKandydatow request, CancellationToken cancellationToken) =>
        ListaAsync<KandydatDoUsunieciaDto>(ZalacznikiUklady.Kandydaci, cancellationToken);

    private async Task<Result<ListMetadata>> ListaAsync<T>(string klucz, CancellationToken cancellationToken)
        where T : class
    {
        var efektywne = await permissions.GetAsync(cancellationToken).ConfigureAwait(false);
        var typy = ZalacznikiSupport.Dostepne(wlasciciele, efektywne).OrderBy(w => w.Nazwa, StringComparer.CurrentCulture)
            .Select(w => new FieldOption(w.Typ, w.Nazwa)).ToList();
        var pliki = options.Value.DozwoloneTypy.Distinct(StringComparer.Ordinal).Select(t => new FieldOption(t, t)).ToList();
        var meta = catalog.List<T>(new ActionContext(efektywne?.Codes ?? new HashSet<string>()));
        return await uklady.ZastosujListeAsync(
            klucz,
            meta with
            {
                Columns = [.. meta.Columns.Select(c => c.Name == ZalacznikiPola.TypWlasciciela ? c with { Options = typy } : c)],
                Filters = [.. meta.Filters.Select(f => f.Name switch
                {
                    ZalacznikiPola.TypWlasciciela => f with { Options = typy },
                    ZalacznikiPola.TypTresci => f with { Options = pliki },
                    _ => f,
                })],
            },
            cancellationToken).ConfigureAwait(false);
    }
}

// ---------- Karta załącznika ----------

/// <summary>
/// Karta załącznika dla interfejsu: metadane z wersjami, opis i adres ekranu właściciela oraz ograniczenia plików.
/// <c>MozeZmieniac</c> — czy użytkownik ma uprawnienie zapisu właściciela (potrzebne oprócz uprawnień załączników).
/// </summary>
public sealed record KartaZalacznikaDto(
    ZalacznikDto Zalacznik, string WlascicielNazwa, string? WlascicielEtykieta, string? WlascicielSciezka, bool MozeZmieniac, bool RetencjaTrwa, bool RetencjaMinela,
    IReadOnlyList<string> DozwoloneTypy, long MaksRozmiarBajtow);

[RequiresPermission("zalaczniki.odczyt")]
[AllowApiKey]
public sealed record PobierzKarteZalacznika(Guid Id) : IQuery<KartaZalacznikaDto>, ITenantScoped;

internal sealed class PobierzKarteZalacznikaHandler(
    IZalacznikRepository zalaczniki, WlascicieleZalacznikow wlasciciele, ICurrentPermissions permissions, TimeProvider time, IOptions<ZalacznikiOptions> options)
    : IRequestHandler<PobierzKarteZalacznika, Result<KartaZalacznikaDto>>
{
    public async Task<Result<KartaZalacznikaDto>> Handle(PobierzKarteZalacznika request, CancellationToken cancellationToken)
    {
        if (await zalaczniki.GetAsync(new ZalacznikId(request.Id), cancellationToken).ConfigureAwait(false) is not { } zalacznik)
        {
            return ZalacznikiSupport.NieIstnieje;
        }

        var wynik = await ZalacznikiSupport.WlascicielAsync(wlasciciele, permissions, zalacznik.WlascicielTyp, false, cancellationToken).ConfigureAwait(false);
        if (wynik.IsFailure)
        {
            return wynik.Error;
        }

        var wlasciciel = wynik.Value;
        var dzis = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return new KartaZalacznikaDto(
            ZalacznikDto.Z(zalacznik, true),
            wlasciciel.Nazwa,
            await wlasciciel.EtykietaAsync(zalacznik.WlascicielId, cancellationToken).ConfigureAwait(false),
            wlasciciel.SciezkaUi(zalacznik.WlascicielId),
            await ZalacznikiSupport.MaAsync(permissions, wlasciciel.UprawnienieZapisu, cancellationToken).ConfigureAwait(false),
            zalacznik.RetencjaDo is { } trwa && dzis <= trwa,
            zalacznik.RetencjaDo is { } minela && dzis > minela,
            [.. options.Value.DozwoloneTypy.Where(wlasciciel.DozwoloneTypyTresci.Contains)],
            options.Value.MaksRozmiarBajtow);
    }
}

/// <summary>Akcje karty: blokady wynikają ze stanu pliku i uprawnienia do właściciela; serwer i tak sprawdza je przy wykonaniu.</summary>
internal sealed class KartaZalacznikaActionProvider : IActionProvider<KartaZalacznikaDto>
{
    public IEnumerable<ActionDefinition> GetActions(KartaZalacznikaDto resource)
    {
        ArgumentNullException.ThrowIfNull(resource);
        var z = resource.Zalacznik;
        var url = $"/api/v1/zalaczniki/{z.Id}";
        var wlasciciel = resource.MozeZmieniac ? null : "zalaczniki.akcja.brak_zapisu";
        var zmiana = wlasciciel ?? (z.Usuniety ? "zalaczniki.akcja.usuniety" : null);

        yield return new ActionDefinition(
            new ResourceAction("pobierz", "zalaczniki.akcja.pobierz", "GET", $"{url}/tresc"), "zalaczniki.odczyt",
            z.StatusSkanu == nameof(StatusSkanu.Zainfekowany) ? "zalaczniki.akcja.kwarantanna" : null);
        yield return new ActionDefinition(new ResourceAction("edytuj", "zalaczniki.akcja.edytuj", "PUT", $"{url}/tagi"), "zalaczniki.dodaj", zmiana);
        yield return new ActionDefinition(new ResourceAction("nowa-wersja", "zalaczniki.akcja.nowa_wersja", "POST", $"{url}/wersje"), "zalaczniki.dodaj", zmiana);
        yield return new ActionDefinition(new ResourceAction("skanuj", "zalaczniki.akcja.skanuj", "POST", $"{url}/skanuj"), "zalaczniki.dodaj", wlasciciel);
        yield return new ActionDefinition(new ResourceAction("retencja", "zalaczniki.akcja.retencja", "PUT", $"{url}/retencja"), "zalaczniki.retencja", wlasciciel);
        if (z.Usuniety)
        {
            yield return new ActionDefinition(new ResourceAction("przywroc", "zalaczniki.akcja.przywroc", "POST", $"{url}/przywroc"), "zalaczniki.usun", wlasciciel);
        }
        else
        {
            yield return new ActionDefinition(
                new ResourceAction("usun", "zalaczniki.akcja.usun", "DELETE", url, Style: "danger"),
                resource.RetencjaMinela ? ZalacznikiPermissions.UsunPoRetencji : "zalaczniki.usun",
                wlasciciel ?? (resource.RetencjaTrwa ? "zalaczniki.akcja.retencja_trwa" : null));
        }
    }
}

internal sealed class KartaZalacznikaActionDescriptor : IActionResourceDescriptor
{
    public ActionResourceType Describe() => new(
        "zalacznik", "Załącznik", typeof(KartaZalacznikaDto), r => ((KartaZalacznikaDto)r).Zalacznik.Id.ToString(),
        [
            new ActionDescriptor("pobierz", "Pobierz", "zalaczniki.odczyt"), new ActionDescriptor("edytuj", "Zapisz opis i tagi", "zalaczniki.dodaj"),
            new ActionDescriptor("nowa-wersja", "Dodaj nową wersję", "zalaczniki.dodaj"), new ActionDescriptor("skanuj", "Przeskanuj ponownie", "zalaczniki.dodaj"),
            new ActionDescriptor("retencja", "Zapisz retencję", "zalaczniki.retencja"), new ActionDescriptor("przywroc", "Przywróć", "zalaczniki.usun"),
            new ActionDescriptor("usun", "Usuń", "zalaczniki.usun"),
        ]);
}

internal sealed class ZalacznikiNavigationProvider : INavigationProvider
{
    public IEnumerable<NavigationItem> Items => [new("zalaczniki", "Załączniki", "/zalaczniki", "attachment", "zalaczniki.odczyt", 38, "Dane")];
}
