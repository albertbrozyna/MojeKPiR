using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;
using MojeKpir.Domain.Kpir;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Kpir.Jpk;

/// <summary>Dane węzła PKPIRInfo (P_1…P_4) — wyliczone przez generator wg objaśnienia 22 wzoru księgi.</summary>
public sealed record InfoPkpir(decimal SpisPoczatkowy, decimal SpisKoncowy, decimal Koszty, decimal Dochod);

/// <summary>Spis z natury sporządzony w ciągu roku podatkowego (węzeł PKPIRSpis: P_5A, P_5B).</summary>
public sealed record SpisWCiaguRoku(DateOnly Data, decimal Wartosc);

/// <summary>Dane firmy do węzła Podmiot1 (profil firmy) i dane podatnika podane przy generowaniu.</summary>
public sealed record PodmiotJpk(string Nip, string? Email, string? Telefon, PodatnikJpk Podatnik);

/// <summary>Wejście budowniczego — wszystko, czego potrzeba do wyprodukowania XML (bez dostępu do danych).</summary>
public sealed record WejscieJpkPkpir(
    WzorKpir Wzor,
    RegulaJpkPkpir Regula,
    IReadOnlyList<WpisKpir> Wpisy,
    IReadOnlyList<SpisWCiaguRoku> Spisy,
    InfoPkpir Info,
    PodmiotJpk Podmiot,
    byte CelZlozenia,
    DateOnly DataOd,
    DateOnly DataDo,
    DateTimeOffset Teraz);

/// <summary>
/// Czysty budowniczy XML JPK_PKPIR (3) ze schematu <c>schemas/jpk/PKPIR/3</c>. Mapowanie kolumn księgi na elementy K_n pochodzi z danych wzoru
/// (<see cref="PoleKpir.PolaJpk"/>); w kodzie jest wyłącznie struktura schematu (nazwy i kolejność elementów). Pola rolnicze (K_9A, K_14A, Rolnik_PIT,
/// SumaPrzychodow2) są puste — przestały obowiązywać po rozporządzeniu z 2025 r. (broszura KAS). Para K_16A/K_16B (opis i wartość) jest zawsze kompletna — gwarantuje to domena zapisu (kolumna 18: wszystkie pola albo żadne).
/// </summary>
public static class PkpirJpkBudowniczy
{
    public const string PrzestrzenSchematu = "http://jpk.mf.gov.pl/wzor/2024/10/30/10302/";
    public const string PrzestrzenTypow = "http://crd.gov.pl/xml/schematy/dziedzinowe/mf/2022/01/05/eD/DefinicjeTypy/";

    /// <summary>Kolejność elementów wiersza wg schematu (xsd:sequence w PKPIRWiersz); pola rolnicze K_9A i K_14A są w sekwencji, ale nie są wypełniane.</summary>
    private static readonly string[] KolejnoscWiersza =
        ["K_1", "K_2", "K_3A", "K_3B", "K_4A", "K_4B", "K_5A", "K_5B", "K_6", "K_7", "K_8", "K_9", "K_10", "K_11", "K_12", "K_13", "K_14", "K_15", "K_16A", "K_16B", "K_17"];

    private static readonly string[] ObowiazkoweTeksty = ["K_3A", "K_5A", "K_5B"];

    private static readonly XNamespace Tns = PrzestrzenSchematu;
    private static readonly XNamespace Etd = PrzestrzenTypow;

    public static Result<WynikGeneracjiJpk> Zbuduj(WejscieJpkPkpir wejscie)
    {
        ArgumentNullException.ThrowIfNull(wejscie);
        if (wejscie.Wpisy.Count == 0)
        {
            return Error.BusinessRule("kpir.jpk_pusta_ksiega", "W okresie nie ma zaksięgowanych zapisów — schemat JPK_PKPIR wymaga co najmniej jednego wiersza.")
                .WithArgs(("od", Data(wejscie.DataOd)), ("do", Data(wejscie.DataDo)));
        }

        var pola = wejscie.Wzor.Pola.Where(p => p.PolaJpk is { Count: > 0 }).ToList();
        var nieznane = pola.SelectMany(p => p.PolaJpk!).Where(j => !KolejnoscWiersza.Contains(j)).ToList();
        if (nieznane.Count > 0)
        {
            return Error.Validation("kpir.jpk_mapowanie", "Wzór księgi wskazuje pole spoza schematu JPK_PKPIR.").WithArgs(("pola", string.Join(", ", nieznane)));
        }

        var uzupelnione = new SortedSet<string>(StringComparer.Ordinal);
        var wiersze = new List<XElement>(wejscie.Wpisy.Count);
        foreach (var wpis in wejscie.Wpisy)
        {
            var wartosci = Wartosci(pola, wpis);
            foreach (var kod in ObowiazkoweTeksty.Where(k => !wartosci.ContainsKey(k)))
            {
                if (!wejscie.Regula.UzupelnienieBrakow.TryGetValue(kod, out var wartosc))
                {
                    return Error.BusinessRule(
                        "kpir.jpk_brak_pola_obowiazkowego", "Zapis nie ma wartości pola obowiązkowego w schemacie JPK_PKPIR, a reguła nie wskazuje uzupełnienia.")
                        .WithArgs(("lp", wpis.Lp ?? 0), ("pole", kod));
                }

                wartosci[kod] = wartosc;
                uzupelnione.Add(kod);
            }

            wiersze.Add(new XElement(Tns + "PKPIRWiersz", KolejnoscWiersza.Where(wartosci.ContainsKey).Select(k => new XElement(Tns + k, wartosci[k]))));
        }

        var polePrzychodu = pola.FirstOrDefault(p => p.PolaJpk![0] == "K_9");
        var suma = polePrzychodu is null ? 0m : wejscie.Wpisy.Sum(w => w.Kwoty.GetValueOrDefault(polePrzychodu.Kod));
        var dokument = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                Tns + "JPK",
                new XAttribute(XNamespace.Xmlns + "etd", PrzestrzenTypow),
                Naglowek(wejscie),
                Podmiot(wejscie.Podmiot),
                new XElement(
                    Tns + "PKPIRInfo",
                    new XElement(Tns + "P_1", Kwota(wejscie.Info.SpisPoczatkowy)),
                    new XElement(Tns + "P_2", Kwota(wejscie.Info.SpisKoncowy)),
                    new XElement(Tns + "P_3", Kwota(wejscie.Info.Koszty)),
                    new XElement(Tns + "P_4", Kwota(wejscie.Info.Dochod))),
                wejscie.Spisy.OrderBy(s => s.Data).Select(s => new XElement(Tns + "PKPIRSpis", new XElement(Tns + "P_5A", Data(s.Data)), new XElement(Tns + "P_5B", Kwota(s.Wartosc)))),
                wiersze,
                new XElement(
                    Tns + "PKPIRCtrl",
                    new XElement(Tns + "LiczbaWierszy", wiersze.Count.ToString(CultureInfo.InvariantCulture)),
                    new XElement(Tns + "SumaPrzychodow", Kwota(suma)))));

        var ostrzezenia = new List<OstrzezenieJpk>();
        if (uzupelnione.Count > 0)
        {
            ostrzezenia.Add(new OstrzezenieJpk("jpk.ostrzezenie.uzupelniono_pola", new Dictionary<string, object?> { ["pola"] = string.Join(", ", uzupelnione) }));
        }

        return new WynikGeneracjiJpk(wejscie.Regula.KodSystemowy, Serializuj(dokument), wiersze.Count, suma, ostrzezenia);
    }

    private static XElement Naglowek(WejscieJpkPkpir w) => new(
        Tns + "Naglowek",
        new XElement(
            Tns + "KodFormularza",
            new XAttribute("kodSystemowy", w.Regula.KodSystemowy),
            new XAttribute("wersjaSchemy", w.Regula.WersjaSchemy),
            w.Regula.KodFormularza),
        new XElement(Tns + "WariantFormularza", w.Regula.Wariant.ToString(CultureInfo.InvariantCulture)),
        new XElement(Tns + "CelZlozenia", w.CelZlozenia.ToString(CultureInfo.InvariantCulture)),
        new XElement(Tns + "DataWytworzeniaJPK", w.Teraz.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)),
        new XElement(Tns + "DataOd", Data(w.DataOd)),
        new XElement(Tns + "DataDo", Data(w.DataDo)),
        new XElement(Tns + "KodUrzedu", w.Podmiot.Podatnik.KodUrzedu));

    private static XElement Podmiot(PodmiotJpk p)
    {
        var osoba = new XElement(
            Tns + "OsobaFizyczna",
            new XElement(Etd + "NIP", p.Nip),
            new XElement(Etd + "ImiePierwsze", p.Podatnik.ImiePierwsze),
            new XElement(Etd + "Nazwisko", p.Podatnik.Nazwisko),
            new XElement(Etd + "DataUrodzenia", Data(p.Podatnik.DataUrodzenia)));
        if (p.Email is not null)
        {
            osoba.Add(new XElement(Tns + "Email", p.Email));
        }

        if (p.Telefon is not null)
        {
            osoba.Add(new XElement(Tns + "Telefon", p.Telefon));
        }

        var podmiot = new XElement(Tns + "Podmiot1", new XAttribute("rola", "Podatnik"), osoba);
        if (p.Podatnik.KasowyPit)
        {
            podmiot.Add(new XElement(Tns + "Kasowy_PIT", "1"));
        }

        return podmiot;
    }

    /// <summary>Wartości pól JPK jednego zapisu wg mapowania wzoru; kwoty zerowe i puste teksty są pomijane (elementy opcjonalne).</summary>
    private static Dictionary<string, string> Wartosci(IReadOnlyList<PoleKpir> pola, WpisKpir wpis)
    {
        var wynik = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pole in pola)
        {
            var jpk = pole.PolaJpk!;
            switch (pole.Rodzaj)
            {
                case RodzajPolaKpir.LiczbaPorzadkowa when wpis.Lp is { } lp:
                    wynik[jpk[0]] = lp.ToString(CultureInfo.InvariantCulture);
                    break;
                case RodzajPolaKpir.Data:
                    wynik[jpk[0]] = Data(wpis.DataZdarzenia);
                    break;
                case RodzajPolaKpir.Kwota when wpis.Kwoty.TryGetValue(pole.Kod, out var kwota):
                    wynik[jpk[0]] = Kwota(kwota);
                    break;
                case RodzajPolaKpir.IdentyfikatorPodatkowy when wpis.Teksty.TryGetValue(pole.Kod, out var numer) && jpk.Count == 2:
                    wynik[jpk[0]] = wpis.KodKrajuIdentyfikatora ?? "PL";
                    wynik[jpk[1]] = numer;
                    break;
                case RodzajPolaKpir.Tekst or RodzajPolaKpir.NumerKsef when wpis.Teksty.TryGetValue(pole.Kod, out var tekst) && !string.IsNullOrWhiteSpace(tekst):
                    wynik[jpk[0]] = tekst;
                    break;
                default:
                    break;
            }
        }

        return wynik;
    }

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
