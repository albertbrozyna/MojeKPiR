using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;

namespace MojeKpir.Application.SrodkiTrwale.Jpk;

/// <summary>Dane do węzłów Naglowek i Podmiot1.</summary>
public sealed record NaglowekSt(string Nip, string? Email, string? Telefon, PodatnikJpk Podatnik, byte CelZlozenia, DateOnly DataOd, DateOnly DataDo, DateTimeOffset Teraz);

/// <summary>
/// Budowniczy XML JPK_ST (1) ze schematu <c>schemas/jpk/ST/1</c> — węzeł PKPIR (ewidencja prowadzących księgę) albo EWP (wykaz przy ryczałcie, bez metody
/// i odpisów). Pola G_16 (zaktualizowane odpisy) i G_22/F_16 = 1 (reklasyfikacja) nie mają odpowiednika w ewidencji: O-10c-1.
/// </summary>
public static class JpkStBudowniczy
{
    public const string PrzestrzenSchematu = "http://jpk.mf.gov.pl/wzor/2024/11/26/11262/";
    public const string PrzestrzenTypow = "http://crd.gov.pl/xml/schematy/dziedzinowe/mf/2022/01/05/eD/DefinicjeTypy/";
    private const string BezReklasyfikacji = "2";

    private static readonly XNamespace Tns = PrzestrzenSchematu;
    private static readonly XNamespace Etd = PrzestrzenTypow;

    /// <summary><paramref name="wykaz"/> — reguła wykazu, gdy firma jest na ryczałcie; <c>null</c> dla prowadzących księgę.</summary>
    public static WynikGeneracjiJpk Zbuduj(RegulaJpkSt regula, NaglowekSt n, IReadOnlyList<WierszSt> wiersze, RegulaWykazuSt? wykaz = null)
    {
        ArgumentNullException.ThrowIfNull(regula);
        ArgumentNullException.ThrowIfNull(n);
        ArgumentNullException.ThrowIfNull(wiersze);
        var dokument = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                Tns + "JPK",
                new XAttribute(XNamespace.Xmlns + "etd", PrzestrzenTypow),
                new XElement(
                    Tns + "Naglowek",
                    new XElement(Tns + "KodFormularza", new XAttribute("kodSystemowy", regula.KodSystemowy), new XAttribute("wersjaSchemy", regula.WersjaSchemy), regula.KodFormularza),
                    Pole("WariantFormularza", regula.Wariant.ToString(CultureInfo.InvariantCulture)),
                    Pole("CelZlozenia", n.CelZlozenia.ToString(CultureInfo.InvariantCulture)),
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
                    Pole("ZnacznikST", wykaz?.Znacznik ?? regula.Znacznik)),
                wykaz is null
                    ? new XElement(Tns + "PKPIR", wiersze.Select((w, i) => Wiersz(w, i + 1)))
                    : new XElement(Tns + "EWP", wiersze.Select((w, i) => WierszWykazu(w, i + 1)))));

        return new WynikGeneracjiJpk(regula.KodSystemowy, Serializuj(dokument), wiersze.Count, 0m, []);
    }

    private static XElement Wiersz(WierszSt w, int lp) => new(
        Tns + "Wiersz",
        Pole("G_1", lp.ToString(CultureInfo.InvariantCulture)),
        Pole(w.Wnip ? "G_3" : "G_2", Data(w.DataNabycia)),
        Pole("G_4", Data(w.DataPrzyjecia)),
        Pole("G_5", w.Dokument),
        Pole("G_6", w.SposobNabycia),
        Pole("G_7", w.Nazwa),
        Pole("G_8", w.SymbolKst),
        Pole("G_9", w.Metoda),
        Pole("G_10", Liczba(w.StawkaPodstawowa)),
        Pole("G_11", Liczba(w.StawkaPoKorekcie)),
        Pole("G_12", Liczba(w.WartoscPoczatkowa)),
        Pole("G_13", Liczba(w.WartoscZaktualizowana)),
        Pole("G_14", Liczba(w.OdpisyRoku)),
        Pole("G_15", Liczba(w.OdpisyNarastajaco)),
        Pole("G_17", Liczba(w.ZmianaWartosci)),
        w.Wykreslenie is { } u
            ? new object?[]
            {
                Pole("G_18", Data(u.Data)), Pole("G_19", u.Przyczyna), Pole("G_20", u.Dokument), u.NumerKsef is null ? null : new XElement(Tns + "KSeF", Pole("G_21", u.NumerKsef)),
            }
            : null,
        Pole("G_22", BezReklasyfikacji));

    private static XElement WierszWykazu(WierszSt w, int lp) => new(
        Tns + "Wiersz",
        Pole("F_1", lp.ToString(CultureInfo.InvariantCulture)),
        Pole(w.Wnip ? "F_3" : "F_2", Data(w.DataNabycia)),
        Pole("F_4", Data(w.DataPrzyjecia)),
        Pole("F_5", w.Dokument),
        Pole("F_6", w.SposobNabycia),
        Pole("F_7", w.Nazwa),
        Pole("F_8", w.SymbolKst),
        Pole("F_9", Liczba(w.StawkaPodstawowa)),
        Pole("F_10", Liczba(w.WartoscPoczatkowa)),
        Pole("F_11", Liczba(w.WartoscZaktualizowana)),
        w.Wykreslenie is { } u
            ? new object?[]
            {
                Pole("F_12", Data(u.Data)), Pole("F_13", u.Przyczyna), Pole("F_14", u.Dokument), u.NumerKsef is null ? null : new XElement(Tns + "KSeF", Pole("F_15", u.NumerKsef)),
            }
            : null,
        Pole("F_16", BezReklasyfikacji));

    /// <summary>Element opcjonalny: bez wartości nie powstaje.</summary>
    private static XElement? Pole(string nazwa, string? wartosc) => string.IsNullOrWhiteSpace(wartosc) ? null : new XElement(Tns + nazwa, wartosc);

    private static string Data(DateOnly data) => data.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string? Liczba(decimal? kwota) => kwota is { } k ? decimal.Round(k, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture) : null;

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
