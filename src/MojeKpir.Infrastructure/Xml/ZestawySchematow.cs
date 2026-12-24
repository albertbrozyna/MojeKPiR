using System.Collections.Concurrent;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using MojeKpir.Application.Abstractions.Xml;

namespace MojeKpir.Infrastructure.Xml;

/// <summary>
/// Schematy XSD wbudowane w assembly pod nazwą <c>schemas/{obszar}/{rodzina}/{wersja}/{plik}</c>; schemat główny to plik <c>Schemat_*.xsd</c>.
/// Importy i include wskazują adresy <c>http://crd.gov.pl/…</c> — rozwiązywane do wbudowanych plików po nazwie, bez dostępu do sieci.
/// </summary>
internal static class ZestawySchematow
{
    private const string Prefiks = "schemas/";

    private static readonly Assembly Zasoby = typeof(ZestawySchematow).Assembly;

    /// <summary>Nazwa znormalizowana (ukośniki) → nazwa zasobu.</summary>
    private static readonly Dictionary<string, string> Pliki = Zasoby.GetManifestResourceNames()
        .Select(n => (Nazwa: n.Replace('\\', '/'), Zasob: n))
        .Where(p => p.Nazwa.StartsWith(Prefiks, StringComparison.Ordinal) && p.Nazwa.EndsWith(".xsd", StringComparison.Ordinal))
        .ToDictionary(p => p.Nazwa, p => p.Zasob, StringComparer.Ordinal);

    /// <summary>Kod schematu <c>obszar/rodzina/wersja</c> → plik główny.</summary>
    private static readonly Dictionary<string, string> Glowne = Pliki.Keys
        .Where(n => n[(n.LastIndexOf('/') + 1)..].StartsWith("Schemat_", StringComparison.Ordinal))
        .ToDictionary(n => n[Prefiks.Length..n.LastIndexOf('/')], StringComparer.Ordinal);

    private static readonly ConcurrentDictionary<string, Lazy<XmlSchemaSet>> Zestawy = new(StringComparer.Ordinal);

    public static bool Zawiera(string schemat) => Glowne.ContainsKey(schemat);

    public static void Waliduj(string schemat, XDocument dokument, ValidationEventHandler obsluga) =>
        dokument.Validate(Zestawy.GetOrAdd(schemat, static s => new Lazy<XmlSchemaSet>(() => Zbuduj(s))).Value, obsluga);

    private static XmlSchemaSet Zbuduj(string schemat)
    {
        if (!Glowne.TryGetValue(schemat, out var plik))
        {
            throw new InvalidOperationException($"Nieznany schemat '{schemat}'.");
        }

        var resolver = new WbudowanyResolver(plik[..(plik.LastIndexOf('/') + 1)]);
        var zestaw = new XmlSchemaSet { XmlResolver = resolver };
        using var strumien = Zasoby.GetManifestResourceStream(Pliki[plik])!;
        using var czytnik = XmlReader.Create(strumien, new XmlReaderSettings { XmlResolver = resolver, DtdProcessing = DtdProcessing.Prohibit });
        zestaw.Add(null, czytnik);
        zestaw.Compile();
        return zestaw;
    }

    private sealed class WbudowanyResolver(string katalog) : XmlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            ArgumentNullException.ThrowIfNull(absoluteUri);
            var plik = Path.GetFileName(absoluteUri.IsAbsoluteUri ? absoluteUri.AbsolutePath : absoluteUri.OriginalString);
            return Pliki.TryGetValue(katalog + plik, out var zasob)
                ? Zasoby.GetManifestResourceStream(zasob)
                : throw new FileNotFoundException($"Brak wbudowanego pliku schematu '{plik}'.");
        }
    }
}

internal sealed class WalidatorXsd : IWalidatorXsd
{
    /// <summary>Uszkodzony duży plik daje błąd na każdym elemencie — więcej wpisów nie pomaga go naprawić.</summary>
    private const int MaksymalnaLiczbaBledow = 200;

    public bool Obsluguje(string schemat) => ZestawySchematow.Zawiera(schemat);

    public IReadOnlyList<BladXsd> Waliduj(string schemat, XDocument dokument)
    {
        ArgumentNullException.ThrowIfNull(dokument);
        var bledy = new List<BladXsd>();
        ZestawySchematow.Waliduj(schemat, dokument, (sender, args) =>
        {
            if (bledy.Count < MaksymalnaLiczbaBledow)
            {
                var info = sender as IXmlLineInfo;
                bledy.Add(new BladXsd(info?.LineNumber ?? 0, info?.LinePosition ?? 0, (sender as XElement ?? (sender as XObject)?.Parent)?.Name.LocalName, args.Message));
            }
        });
        return bledy;
    }
}
