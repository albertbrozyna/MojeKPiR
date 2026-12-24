using System.Xml.Linq;

namespace MojeKpir.Application.Abstractions.Xml;

/// <summary>Niezgodność ze schematem XSD; <paramref name="Element"/> — nazwa elementu, którego dotyczy.</summary>
public sealed record BladXsd(int Linia, int Pozycja, string? Element, string Komunikat);

/// <summary>Walidacja dokumentu oficjalnym schematem wbudowanym w program (<c>schemas/{schemat}</c>, np. <c>ksef/FA/3</c>) — bez dostępu do sieci.</summary>
public interface IWalidatorXsd
{
    bool Obsluguje(string schemat);

    IReadOnlyList<BladXsd> Waliduj(string schemat, XDocument dokument);
}
