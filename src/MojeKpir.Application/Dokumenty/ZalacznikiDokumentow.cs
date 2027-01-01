using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Wspólne ustawienia załączników faktur i zakupów (etap 13a-3, ADR-049): typy plików, akcje na karcie i blokada usunięcia szkicu z plikami.</summary>
internal static class ZalacznikiDokumentow
{
    public const string Lista = "zalaczniki";
    public const string Dodaj = "dodaj-zalacznik";

    public static readonly IReadOnlySet<string> TypyTresci = new HashSet<string>(
        [MagicBytesDetector.Pdf, MagicBytesDetector.Jpeg, MagicBytesDetector.Png, MagicBytesDetector.Text], StringComparer.Ordinal);

    public static readonly IReadOnlyList<ActionDescriptor> Opisy =
    [
        new(Lista, "Załączniki", "zalaczniki.odczyt"),
        new(Dodaj, "Dodaj załącznik", "zalaczniki.dodaj"),
    ];

    private static readonly Error MaZalaczniki = Error.BusinessRule("zalaczniki.dokument_ma_pliki", "Dokument ma załączniki. Usuń je najpierw, żeby nie zostały pliki bez dokumentu.");

    public static IEnumerable<ActionDefinition> Akcje(string typ, Guid id)
    {
        yield return new ActionDefinition(new ResourceAction(Lista, "Załączniki", "GET", $"/api/v1/zalaczniki?wlascicielTyp={typ}&wlascicielId={id}"), "zalaczniki.odczyt");
        yield return new ActionDefinition(new ResourceAction(Dodaj, "Dodaj załącznik", "POST", "/api/v1/zalaczniki"), "zalaczniki.dodaj");
    }

    /// <summary>Szkic znika z bazy na stałe, więc pliki zostałyby bez właściciela.</summary>
    public static async Task<Result> SprawdzUsuniecieAsync(this IZalacznikRepository zalaczniki, string typ, Guid id, CancellationToken cancellationToken) =>
        (await zalaczniki.SearchAsync(new KryteriaZalacznikow([typ], id, null, null, false, 0, 1), cancellationToken).ConfigureAwait(false)).Count > 0 ? MaZalaczniki : Result.Success();
}

/// <summary>Dokument zakupu (w tym dowód wewnętrzny) jako właściciel skanów i dowodów zapłaty.</summary>
internal sealed class ZakupWlascicielZalacznikow(IDokumentZakupuRepository zakupy) : IWlascicielZalacznika
{
    public string Typ => ZakupySupport.TypZasobu;

    public string Nazwa => "Dokument zakupu";

    public string UprawnienieOdczytu => "zakupy.odczyt";

    public string UprawnienieZapisu => "zakupy.edycja";

    public IReadOnlySet<string> DozwoloneTypyTresci => ZalacznikiDokumentow.TypyTresci;

    public async Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken) => await GetAsync(id, cancellationToken).ConfigureAwait(false) is not null;

    public async Task<string?> EtykietaAsync(Guid id, CancellationToken cancellationToken) =>
        await GetAsync(id, cancellationToken).ConfigureAwait(false) is { } d ? $"{d.NumerObcy} {d.Dostawca?.Nazwa}".Trim() : null;

    public string? SciezkaUi(Guid id) => $"/zakupy/{id}";

    /// <summary>Szkic nie jest jeszcze dowodem, więc nie ma retencji; po zatwierdzeniu datę sprawdza usuwanie załącznika.</summary>
    public async Task<IReadOnlyList<DateOnly>> DatyDokumentowAsync(Guid id, CancellationToken cancellationToken) =>
        await GetAsync(id, cancellationToken).ConfigureAwait(false) is { } d && d.Status != StatusDokumentuZakupu.Szkic ? [d.DataWystawienia] : [];

    private Task<DokumentZakupu?> GetAsync(Guid id, CancellationToken ct) => zakupy.GetAsync(new DokumentZakupuId(id), ct);
}

/// <summary>Faktura sprzedaży jako właściciel plików (zamówienie, protokół odbioru, potwierdzenie dostawy).</summary>
internal sealed class FakturaWlascicielZalacznikow(IFakturaRepository faktury) : IWlascicielZalacznika
{
    public string Typ => FakturySupport.TypZasobu;

    public string Nazwa => "Faktura";

    public string UprawnienieOdczytu => "faktury.odczyt";

    public string UprawnienieZapisu => "faktury.edycja";

    public IReadOnlySet<string> DozwoloneTypyTresci => ZalacznikiDokumentow.TypyTresci;

    public async Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken) => await GetAsync(id, cancellationToken).ConfigureAwait(false) is not null;

    public async Task<string?> EtykietaAsync(Guid id, CancellationToken cancellationToken) =>
        await GetAsync(id, cancellationToken).ConfigureAwait(false) is { } f ? $"{f.Numer} {f.Nabywca?.Nazwa}".Trim() : null;

    public string? SciezkaUi(Guid id) => $"/faktury/{id}";

    /// <inheritdoc cref="ZakupWlascicielZalacznikow.DatyDokumentowAsync"/>
    public async Task<IReadOnlyList<DateOnly>> DatyDokumentowAsync(Guid id, CancellationToken cancellationToken) =>
        await GetAsync(id, cancellationToken).ConfigureAwait(false) is { } f && f.Status != StatusFaktury.Szkic ? [f.DataWystawienia] : [];

    private Task<Faktura?> GetAsync(Guid id, CancellationToken ct) => faktury.GetAsync(new FakturaId(id), ct);
}

internal sealed class ZakupZalacznikiActionProvider : IActionProvider<DokumentZakupuDto>
{
    public IEnumerable<ActionDefinition> GetActions(DokumentZakupuDto d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return ZalacznikiDokumentow.Akcje(ZakupySupport.TypZasobu, d.Id);
    }
}

internal sealed class FakturaZalacznikiActionProvider : IActionProvider<FakturaDto>
{
    public IEnumerable<ActionDefinition> GetActions(FakturaDto f)
    {
        ArgumentNullException.ThrowIfNull(f);
        return ZalacznikiDokumentow.Akcje(FakturySupport.TypZasobu, f.Id);
    }
}

internal sealed class ZakupZalacznikiActionExtension : IActionResourceExtension
{
    public string ResourceCode => ZakupySupport.TypZasobu;

    public IReadOnlyList<ActionDescriptor> Actions => ZalacznikiDokumentow.Opisy;
}

internal sealed class FakturaZalacznikiActionExtension : IActionResourceExtension
{
    public string ResourceCode => FakturySupport.TypZasobu;

    public IReadOnlyList<ActionDescriptor> Actions => ZalacznikiDokumentow.Opisy;
}
