using MojeKpir.Application.Abstractions.Metadata;
using MojeKpir.Application.UkladyUI;

namespace MojeKpir.Application.Firmy;

/// <summary>Zasób układu interfejsu: formularz profilu firmy (ADR-062).</summary>
public static class FirmaUklady
{
    public const string Formularz = "firma.formularz";
}

internal sealed class FirmaFormularzUklad(FormMetadataCatalog katalog) : FormularzUkladZasob<FirmaProfilDto>(katalog)
{
    public override string Klucz => FirmaUklady.Formularz;

    public override string Nazwa => "Firma — profil";

    public override string WymaganeUprawnienie => "firma.odczyt";
}
