using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.PolaWlasne;
using MojeKpir.Application.PolaWlasne.Hosts;
using MojeKpir.Application.UkladyUI;

namespace MojeKpir.Application.Kontrahenci;

/// <summary>Zasoby układów interfejsu kontrahenta (ADR-062): formularz i lista; pola własne dołączane dynamicznie.</summary>
public static class KontrahentUklady
{
    public const string Formularz = "kontrahent.formularz";
    public const string Lista = "kontrahent.lista";
}

internal sealed class KontrahentFormularzUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne) : FormularzUkladZasob<KontrahentDto>(katalog)
{
    public override string Klucz => KontrahentUklady.Formularz;

    public override string Nazwa => "Kontrahent — formularz";

    public override string WymaganeUprawnienie => "kontrahenci.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => poleWlasne.PreloadAsync(KontrahentPolaWlasne.EntityType, cancellationToken);
}

internal sealed class KontrahentListaUklad(FormMetadataCatalog katalog, ICustomFieldsService poleWlasne) : ListaUkladZasob<KontrahentDto>(katalog)
{
    public override string Klucz => KontrahentUklady.Lista;

    public override string Nazwa => "Kontrahenci — lista";

    public override string WymaganeUprawnienie => "kontrahenci.odczyt";

    protected override Task PrzygotujAsync(CancellationToken cancellationToken) => poleWlasne.PreloadAsync(KontrahentPolaWlasne.EntityType, cancellationToken);
}
