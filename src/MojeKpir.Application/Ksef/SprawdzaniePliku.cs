using System.Text;
using System.Xml;
using System.Xml.Linq;
using MojeKpir.Application.Abstractions.Xml;

namespace MojeKpir.Application.Ksef;

/// <summary>Błąd pliku: <paramref name="Kod"/> — klucz <c>ksef.plik.*</c> wymogu KSeF albo <c>schemat</c>; <paramref name="Szczegoly"/> — komunikat walidatora XML lub XSD.</summary>
public sealed record BladPlikuFa(string Kod, int? Linia = null, int? Pozycja = null, string? Element = null, string? Szczegoly = null, IReadOnlyDictionary<string, object?>? Argumenty = null);

/// <summary>Sprawdzenie pliku faktury: wymogi KSeF wobec XML (<c>faktury/weryfikacja-faktury.md</c>) i zgodność ze schematem.</summary>
public sealed class SprawdzaniePlikuFa(IWalidatorXsd xsd)
{
    /// <summary>Dokument jest <c>null</c>, gdy pliku nie da się odczytać jako XML.</summary>
    public (XDocument? Dokument, IReadOnlyList<BladPlikuFa> Bledy) Sprawdz(byte[] tresc, RegulaFa regula)
    {
        ArgumentNullException.ThrowIfNull(tresc);
        ArgumentNullException.ThrowIfNull(regula);
        if (tresc.Length > regula.MaksRozmiarZZalacznikiem)
        {
            return (null, [Rozmiar(tresc.Length, regula.MaksRozmiarZZalacznikiem)]);
        }

        XDocument dokument;
        try
        {
            using var strumien = new MemoryStream(tresc, writable: false);
            dokument = BezpiecznyXml.Wczytaj(strumien, regula.MaksRozmiarZZalacznikiem);
        }
        catch (XmlException e)
        {
            return (null, [new BladPlikuFa("xml", e.LineNumber, e.LinePosition, Szczegoly: e.Message)]);
        }

        var bledy = Wymogi(tresc, dokument, regula).ToList();
        if (!OdczytFa.CzyFaktura(dokument))
        {
            bledy.Add(new BladPlikuFa("nie_faktura"));
            return (dokument, bledy);
        }

        if (dokument.Root!.Name.NamespaceName != regula.PrzestrzenNazw)
        {
            bledy.Add(new BladPlikuFa("inna_struktura", Argumenty: new Dictionary<string, object?> { ["struktura"] = regula.KodSystemowy }));
            return (dokument, bledy);
        }

        bledy.AddRange(xsd.Waliduj(regula.Schemat, dokument).Select(b => new BladPlikuFa("schemat", b.Linia, b.Pozycja, b.Element, b.Komunikat)));
        return (dokument, bledy);
    }

    private static IEnumerable<BladPlikuFa> Wymogi(byte[] tresc, XDocument dokument, RegulaFa regula)
    {
        var maks = dokument.Root!.Elements().Any(e => e.Name.LocalName == "Zalacznik") ? regula.MaksRozmiarZZalacznikiem : regula.MaksRozmiar;
        if (tresc.Length > maks)
        {
            yield return Rozmiar(tresc.Length, maks);
        }

        if (tresc.AsSpan().StartsWith(Encoding.UTF8.Preamble))
        {
            yield return new BladPlikuFa("bom");
        }

        if (!Utf8(tresc) || dokument.Declaration?.Encoding is { Length: > 0 } kodowanie && !kodowanie.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
        {
            yield return new BladPlikuFa("kodowanie");
        }

        if (dokument.DescendantNodes().OfType<XProcessingInstruction>().FirstOrDefault() is { } instrukcja)
        {
            yield return new BladPlikuFa("instrukcja", (instrukcja as IXmlLineInfo).LineNumber, (instrukcja as IXmlLineInfo).LinePosition);
        }

        var zakazany = dokument.Descendants().FirstOrDefault(e => !e.HasElements && Zakazany(e.Value));
        if (zakazany is not null)
        {
            yield return new BladPlikuFa("znaki", (zakazany as IXmlLineInfo).LineNumber, (zakazany as IXmlLineInfo).LinePosition, zakazany.Name.LocalName);
        }
    }

    private static bool Zakazany(string tekst) => tekst.EnumerateRunes().Any(r => !TekstFa.Dozwolony(r.Value));

    private static bool Utf8(byte[] tresc) => System.Text.Unicode.Utf8.IsValid(tresc);

    private static BladPlikuFa Rozmiar(int bajtow, int maks) =>
        new("rozmiar", Argumenty: new Dictionary<string, object?> { ["bajtow"] = bajtow, ["maks"] = maks });
}
