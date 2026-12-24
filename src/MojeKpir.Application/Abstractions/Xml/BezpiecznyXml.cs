using System.Xml;
using System.Xml.Linq;

namespace MojeKpir.Application.Abstractions.Xml;

/// <summary>
/// Odczyt XML bez encji zewnętrznych, DTD i dostępu do sieci (XXE, „billion laughs”), z limitem znaków i zagnieżdżenia. Każdy XML spoza programu
/// czytamy tędy.
/// </summary>
public static class BezpiecznyXml
{
    public const int MaksymalneZagniezdzenie = 64;

    /// <summary>Dokument z informacją o numerach linii.</summary>
    /// <exception cref="XmlException">Niepoprawny XML, DTD, przekroczony limit znaków albo zagnieżdżenia.</exception>
    public static XDocument Wczytaj(TextReader tekst, long maksZnakow)
    {
        using var czytnik = new CzytnikZLimitem(XmlReader.Create(tekst, Ustawienia(maksZnakow)));
        return XDocument.Load(czytnik, LoadOptions.SetLineInfo);
    }

    /// <summary>Jak <see cref="Wczytaj(TextReader, long)"/>, z kodowaniem rozpoznanym z bajtów i deklaracji XML.</summary>
    /// <exception cref="XmlException">Niepoprawny XML, DTD, przekroczony limit znaków albo zagnieżdżenia.</exception>
    public static XDocument Wczytaj(Stream bajty, long maksZnakow)
    {
        using var czytnik = new CzytnikZLimitem(XmlReader.Create(bajty, Ustawienia(maksZnakow)));
        return XDocument.Load(czytnik, LoadOptions.SetLineInfo);
    }

    private static XmlReaderSettings Ustawienia(long maksZnakow) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = maksZnakow,
        MaxCharactersFromEntities = 1024,
        IgnoreWhitespace = true,
    };

    /// <summary>Przerywa odczyt zbyt głęboko zagnieżdżonego dokumentu — późniejsze przejścia po drzewie bywają rekurencyjne.</summary>
    private sealed class CzytnikZLimitem(XmlReader wewnetrzny) : XmlReader, IXmlLineInfo
    {
        private readonly IXmlLineInfo? _linie = wewnetrzny as IXmlLineInfo;

        public override int AttributeCount => wewnetrzny.AttributeCount;

        public override string BaseURI => wewnetrzny.BaseURI;

        public override int Depth => wewnetrzny.Depth;

        public override bool EOF => wewnetrzny.EOF;

        public override bool IsEmptyElement => wewnetrzny.IsEmptyElement;

        public override string LocalName => wewnetrzny.LocalName;

        public override string NamespaceURI => wewnetrzny.NamespaceURI;

        public override XmlNameTable NameTable => wewnetrzny.NameTable;

        public override XmlNodeType NodeType => wewnetrzny.NodeType;

        public override string Prefix => wewnetrzny.Prefix;

        public override ReadState ReadState => wewnetrzny.ReadState;

        public override string Value => wewnetrzny.Value;

        public int LineNumber => _linie?.LineNumber ?? 0;

        public int LinePosition => _linie?.LinePosition ?? 0;

        public bool HasLineInfo() => _linie?.HasLineInfo() ?? false;

        public override bool Read()
        {
            var jest = wewnetrzny.Read();
            return jest && wewnetrzny.Depth > MaksymalneZagniezdzenie
                ? throw new XmlException($"Elementy są zagnieżdżone głębiej niż na {MaksymalneZagniezdzenie} poziomy.", null, LineNumber, LinePosition)
                : jest;
        }

        public override string GetAttribute(int i) => wewnetrzny.GetAttribute(i);

        public override string? GetAttribute(string name) => wewnetrzny.GetAttribute(name);

        public override string? GetAttribute(string name, string? namespaceURI) => wewnetrzny.GetAttribute(name, namespaceURI);

        public override string? LookupNamespace(string prefix) => wewnetrzny.LookupNamespace(prefix);

        public override bool MoveToAttribute(string name) => wewnetrzny.MoveToAttribute(name);

        public override bool MoveToAttribute(string name, string? ns) => wewnetrzny.MoveToAttribute(name, ns);

        public override bool MoveToElement() => wewnetrzny.MoveToElement();

        public override bool MoveToFirstAttribute() => wewnetrzny.MoveToFirstAttribute();

        public override bool MoveToNextAttribute() => wewnetrzny.MoveToNextAttribute();

        public override bool ReadAttributeValue() => wewnetrzny.ReadAttributeValue();

        public override void ResolveEntity() => wewnetrzny.ResolveEntity();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                wewnetrzny.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
