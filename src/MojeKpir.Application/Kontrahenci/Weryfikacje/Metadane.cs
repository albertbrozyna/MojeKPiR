using Microsoft.Extensions.Options;
using MojeKpir.Application.Abstractions.Actions;
using MojeKpir.Application.Abstractions.Messaging;
using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.Tenancy.Abstractions;
using MojeKpir.Application.UkladyUI;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kontrahenci.Weryfikacje;

/// <summary>Kolumny historii sprawdzeń (<c>GET /kontrahenci/{id}/weryfikacje</c>).</summary>
internal sealed class WeryfikacjeListMetadataProvider : IListMetadataProvider<WeryfikacjaDto>
{
    public ListMetadata Get(ActionContext permissions) => new(
        [
            new("naDzien", "weryfikacja.pole.na_dzien", FieldTypes.Date, 10),
            new("rodzaj", "weryfikacja.pole.rodzaj", FieldTypes.Text, 20),
            new("wynik", "weryfikacja.pole.wynik", FieldTypes.Text, 30),
            new("rachunek", "weryfikacja.pole.rachunek", FieldTypes.Text, 40),
            new("identyfikatorZapytania", "weryfikacja.pole.identyfikator_zapytania", FieldTypes.Text, 50),
            new("zrodlo", "weryfikacja.pole.zrodlo", FieldTypes.Text, 60),
            new("wykonanoO", "weryfikacja.pole.wykonano", FieldTypes.Date, 70, Format: "date-time"),
            new("identyfikator", "weryfikacja.pole.identyfikator", FieldTypes.Text, 80),
        ],
        [],
        []);
}

internal sealed class WeryfikacjeListaUklad(FormMetadataCatalog katalog) : ListaUkladZasob<WeryfikacjaDto>(katalog)
{
    public const string KluczUkladu = "kontrahent.weryfikacje";

    public override string Klucz => KluczUkladu;

    public override string Nazwa => "Kontrahent — sprawdzenia w rejestrach";

    public override string WymaganeUprawnienie => "kontrahenci.odczyt";
}

[RequiresPermission("kontrahenci.odczyt")]
[AllowApiKey]
public sealed record MetadaneWeryfikacji : IQuery<ListMetadata>, ITenantScoped;

internal sealed class MetadaneWeryfikacjiHandler(ICurrentPermissions permissions, FormMetadataCatalog katalog, IUkladyUiApplier uklady) : IRequestHandler<MetadaneWeryfikacji, Result<ListMetadata>>
{
    public async Task<Result<ListMetadata>> Handle(MetadaneWeryfikacji request, CancellationToken cancellationToken)
    {
        var kontekst = new ActionContext((await permissions.GetAsync(cancellationToken).ConfigureAwait(false))?.Codes ?? new HashSet<string>());
        return await uklady.ZastosujListeAsync(WeryfikacjeListaUklad.KluczUkladu, katalog.List<WeryfikacjaDto>(kontekst), cancellationToken).ConfigureAwait(false);
    }
}

internal sealed class WeryfikacjeActionProvider(IOptions<BialaListaOptions> wykaz, IOptions<ViesOptions> vies) : IActionProvider<KontrahentDto>
{
    public const string Wykaz = "sprawdz-wykaz";
    public const string Vies = "sprawdz-vies";

    public IEnumerable<ActionDefinition> GetActions(KontrahentDto k)
    {
        ArgumentNullException.ThrowIfNull(k);
        var baza = $"/api/v1/kontrahenci/{k.Id}/weryfikacje";
        if (k.RodzajIdentyfikatora == "Nip")
        {
            yield return new ActionDefinition(
                new ResourceAction(Wykaz, "weryfikacja.akcja.wykaz", "POST", $"{baza}/biala-lista"), "kontrahenci.weryfikuj", Blokada(wykaz.Value));
        }

        if (k.RodzajIdentyfikatora is "NumerVatUe" or "Nip")
        {
            yield return new ActionDefinition(new ResourceAction(Vies, "weryfikacja.akcja.vies", "POST", $"{baza}/vies"), "kontrahenci.weryfikuj", Blokada(vies.Value));
        }
    }

    private static string? Blokada(UslugaOptions opcje) => opcje.Tryb == TrybWeryfikacji.Online ? null : WeryfikacjeBledy.Wylaczona.Code;
}
