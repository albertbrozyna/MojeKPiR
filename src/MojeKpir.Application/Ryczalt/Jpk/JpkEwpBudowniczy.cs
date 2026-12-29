using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;

namespace MojeKpir.Application.Ryczalt.Jpk;

/// <summary>Dane do węzłów Naglowek i Podmiot1.</summary>
public sealed record NaglowekEwp(string Nip, string? Email, string? Telefon, PodatnikJpk Podatnik, byte CelZlozenia, DateOnly DataOd, DateOnly DataDo, DateTimeOffset Teraz);

/// <summary>Budowniczy XML JPK_EWP (4) ze schematu <c>schemas/jpk/EWP/4</c>.</summary>
public static class JpkEwpBudowniczy
{
    public const string PrzestrzenSchematu = "http://jpk.mf.gov.pl/wzor/2024/10/30/10301/";
    public const string PrzestrzenTypow = "http://crd.gov.pl/xml/schematy/dziedzinowe/mf/2022/01/05/eD/DefinicjeTypy/";

    private static readonly XNamespace Tns = PrzestrzenSchematu;
    private static readonly XNamespace Etd = PrzestrzenTypow;

    public static WynikGeneracjiJpk Zbuduj(RegulaJpkEwp regula, NaglowekEwp n, IReadOnlyList<WierszEwp> wiersze)
    {
        ArgumentNullException.ThrowIfNull(regula);
        ArgumentNullException.ThrowIfNull(n);
        ArgumentNullException.ThrowIfNull(wiersze);
        var suma = wiersze.Sum(w => w.Kwota);
        var dokument = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                Tns + "JPK",
                new XAttribute(XNamespace.Xmlns + "etd", PrzestrzenTypow),
                new XElement(
                    Tns + "Naglowek",
                    new XElement(Tns + "KodFormularza", new XAttribute("kodSystemowy", regula.KodSystemowy), new XAttribute("wersjaSchemy", regula.WersjaSchemy), regula.KodFormularza),
                    Pole("WariantFormularza", Calkowita(regula.Wariant)),
                    Pole("CelZlozenia", Calkowita(n.CelZlozenia)),
                    Pole("DataWytworzeniaJPK", n.Teraz.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
                    Pole("DataOd", Data(n.DataOd)),
                    Pole("DataDo", Data(n.DataDo)),
                    Pole("KodUrzedu", n.Podatnik.KodUrzedu)),
                new XElement(
                    Tns + "Podmiot1",
                    new XAttribute("rola", "Podatnik"),
                    new XElement(
                        Tns + "OsobaFizyczna",
                        new XElement(Etd + "NIP", n.Nip),
                        new XElement(Etd + "ImiePierwsze", n.Podatnik.ImiePierwsze),
                        new XElement(Etd + "Nazwisko", n.Podatnik.Nazwisko),
                        new XElement(Etd + "DataUrodzenia", Data(n.Podatnik.DataUrodzenia)),
                        Pole("Email", n.Email),
                        Pole("Telefon", n.Telefon)),
                    Pole("Kasowy_PIT", n.Podatnik.KasowyPit ? "1" : null)),
                wiersze.Select(Wiersz),
                new XElement(Tns + "EWPCtrl", Pole("LiczbaWierszy", Calkowita(wiersze.Count)), Pole("SumaPrzychodow", Kwota(suma)))));

        return new WynikGeneracjiJpk(regula.KodSystemowy, Serializuj(dokument), wiersze.Count, suma, []);
    }

    private static XElement Wiersz(WierszEwp w) => new(
        Tns + "EWPWiersz",
        Pole("K_1", Calkowita(w.Lp)),
        Pole("K_2", Data(w.DataWpisu)),
        Pole("K_3", Data(w.DataPrzychodu)),
        Pole("K_4", w.NumerDowodu),
        Pole("K_5", w.NumerKsef),
        Pole("K_6", w.KodKraju),
        Pole("K_7", w.Identyfikator),
        Pole("K_8", Kwota(w.Kwota)),
        Pole("K_9", w.Stawka),
        Pole("K_10", w.Uwagi));

    /// <summary>Element opcjonalny: bez wartości nie powstaje.</summary>
    private static XElement? Pole(string nazwa, string? wartosc) => string.IsNullOrWhiteSpace(wartosc) ? null : new XElement(Tns + nazwa, wartosc);

    private static string Calkowita(int liczba) => liczba.ToString(CultureInfo.InvariantCulture);

    private static string Data(DateOnly data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Kwota(decimal kwota) => decimal.Round(kwota, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    private static string Serializuj(XDocument dokument)
    {
        using var strumien = new MemoryStream();
        var ustawienia = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, IndentChars = "  ", NewLineChars = "\n", NewLineHandling = NewLineHandling.Replace };
        using (var pisarz = XmlWriter.Create(strumien, ustawienia))
        {
            dokument.Save(pisarz);
        }

        return Encoding.UTF8.GetString(strumien.ToArray());
    }
}
