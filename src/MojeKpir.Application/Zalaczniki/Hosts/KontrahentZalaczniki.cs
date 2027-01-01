using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Kontrahenci;
using MojeKpir.Domain.Kontrahenci;

namespace MojeKpir.Application.Zalaczniki.Hosts;

/// <summary>
/// Kontrahent jako pierwszy właściciel załączników (wzorzec dla kolejnych encji — zob. docs/ARCHITECTURE.md, ADR-049):
/// typ właściciela + uprawnienia + dozwolone typy treści, akcje UI w rejestrze akcji. Nowa encja = nowy zestaw takich klas.
/// </summary>
internal sealed class KontrahentWlascicielZalacznikow(IKontrahentRepository kontrahenci) : IWlascicielZalacznika
{
    public const string TypWlasciciela = "kontrahent";

    public string Typ => TypWlasciciela;

    public string Nazwa => "Kontrahent";

    public string UprawnienieOdczytu => "kontrahenci.odczyt";

    public string UprawnienieZapisu => "kontrahenci.edycja";

    public IReadOnlySet<string> DozwoloneTypyTresci { get; } = new HashSet<string>(
        [MagicBytesDetector.Pdf, MagicBytesDetector.Jpeg, MagicBytesDetector.Png, MagicBytesDetector.Text], StringComparer.Ordinal);

    public async Task<bool> IstniejeAsync(Guid id, CancellationToken cancellationToken) =>
        await kontrahenci.GetAsync(new KontrahentId(id), cancellationToken).ConfigureAwait(false) is not null;

    /// <summary>Nazwa i identyfikator (np. NIP) kontrahenta — wyszukiwanie załączników „po kontrahencie”.</summary>
    public async Task<string?> EtykietaAsync(Guid id, CancellationToken cancellationToken) =>
        await kontrahenci.GetAsync(new KontrahentId(id), cancellationToken).ConfigureAwait(false) is { } k
            ? string.Join(' ', new[] { k.Nazwa, k.Identyfikator }.Where(x => !string.IsNullOrWhiteSpace(x)))
            : null;

    public string? SciezkaUi(Guid id) => $"/kontrahenci/{id}";
}

/// <summary>Akcje na karcie kontrahenta: lista załączników i dodanie pliku (przyciski z rejestru akcji, konfigurowalne wg ADR-047).</summary>
internal sealed class KontrahentZalacznikiActionProvider : IActionProvider<KontrahentDto>
{
    public IEnumerable<ActionDefinition> GetActions(KontrahentDto k)
    {
        ArgumentNullException.ThrowIfNull(k);
        yield return new ActionDefinition(
            new ResourceAction(KontrahentZalacznikiActions.Lista, "Załączniki", "GET", $"/api/v1/zalaczniki?wlascicielTyp={KontrahentWlascicielZalacznikow.TypWlasciciela}&wlascicielId={k.Id}"),
            "zalaczniki.odczyt");
        yield return new ActionDefinition(
            new ResourceAction(KontrahentZalacznikiActions.Dodaj, "Dodaj załącznik", "POST", "/api/v1/zalaczniki"),
            "zalaczniki.dodaj", k.Zarchiwizowany ? "Kontrahent jest zarchiwizowany." : null);
    }
}

internal static class KontrahentZalacznikiActions
{
    public const string Lista = "zalaczniki";
    public const string Dodaj = "dodaj-zalacznik";
}

/// <summary>Dokłada akcje załączników do katalogu typu zasobu „kontrahent” (bez edycji deskryptora modułu Kontrahenci).</summary>
internal sealed class KontrahentZalacznikiActionExtension : IActionResourceExtension
{
    public string ResourceCode => "kontrahent";

    public IReadOnlyList<ActionDescriptor> Actions { get; } =
    [
        new(KontrahentZalacznikiActions.Lista, "Załączniki", "zalaczniki.odczyt"),
        new(KontrahentZalacznikiActions.Dodaj, "Dodaj załącznik", "zalaczniki.dodaj"),
    ];
}
