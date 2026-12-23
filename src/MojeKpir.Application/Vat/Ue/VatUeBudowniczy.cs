using System.Globalization;
using System.Xml.Linq;
using MojeKpir.Application.Jpk;
using MojeKpir.Domain.Vat;

namespace MojeKpir.Application.Vat.Ue;

/// <summary><paramref name="Poprzednia"/> — pozycje poprzedniej wersji; <c>null</c> oznacza pierwszą informację (VAT-UE), inaczej powstaje korekta (VAT-UEK).</summary>
public sealed record WejscieVatUe(
    ZasadyInformacjiUe Zasady, DateOnly Miesiac, string Nip, PodatnikJpk Podatnik, IReadOnlyList<PozycjaVatUe> Pozycje, IReadOnlyList<PozycjaVatUe>? Poprzednia);

/// <summary>Czysty budowniczy XML informacji VAT-UE (5) i korekty VAT-UEK (5); nazwy grup, pól i identyfikatory struktur pochodzą z reguły <c>vat.informacja_ue</c>.</summary>
public static class VatUeBudowniczy
{
    private const string BezTransakcjiTrojstronnych = "1";

    public static string Zbuduj(WejscieVatUe w)
    {
        ArgumentNullException.ThrowIfNull(w);
        var struktura = w.Poprzednia is null ? w.Zasady.Informacja : w.Zasady.Korekta;
        XNamespace ns = struktura.PrzestrzenNazw;
        XNamespace etd = w.Zasady.PrzestrzenTypow;
        var korzen = new XElement(
            ns + "Deklaracja",
            new XAttribute(XNamespace.Xmlns + "etd", etd.NamespaceName),
            new XElement(
                ns + "Naglowek",
                new XElement(
                    ns + "KodFormularza", new XAttribute("kodSystemowy", struktura.KodSystemowy), new XAttribute("wersjaSchemy", struktura.WersjaSchemy), struktura.KodFormularza),
                new XElement(ns + "WariantFormularza", Liczba(struktura.Wariant)),
                new XElement(ns + "Rok", Liczba(w.Miesiac.Year)),
                new XElement(ns + "Miesiac", Liczba(w.Miesiac.Month)),
                new XElement(ns + "CelZlozenia", "1"),
                new XElement(ns + "KodUrzedu", w.Podatnik.KodUrzedu)),
            new XElement(
                ns + "Podmiot1",
                new XAttribute("rola", "Podatnik"),
                new XElement(
                    etd + "OsobaFizyczna",
                    new XElement(etd + "NIP", w.Nip),
                    new XElement(etd + "ImiePierwsze", w.Podatnik.ImiePierwsze),
                    new XElement(etd + "Nazwisko", w.Podatnik.Nazwisko),
                    new XElement(etd + "DataUrodzenia", w.Podatnik.DataUrodzenia.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))),
            new XElement(ns + "PozycjeSzczegolowe", w.Zasady.Sekcje.SelectMany(s => Grupy(ns, s, w))),
            new XElement(ns + "Pouczenie", "1"));
        return (new XDeclaration("1.0", "UTF-8", null) + "\n" + korzen).ReplaceLineEndings("\n");
    }

    private static IEnumerable<XElement> Grupy(XNamespace ns, SekcjaVatUe s, WejscieVatUe w)
    {
        if (w.Poprzednia is null)
        {
            return w.Pozycje.Where(p => p.Sekcja == s.Kod).Select(p => new XElement(ns + s.Grupa, Pola(ns, s, string.Empty, p)));
        }

        return ZestawienieVatUe.Porownaj(w.Poprzednia, w.Pozycje).Where(z => (z.Bylo ?? z.Jest)!.Sekcja == s.Kod)
            .Select(z => new XElement(ns + s.Grupa, Pola(ns, s, "B", z.Bylo), Pola(ns, s, "J", z.Jest)));
    }

    private static IEnumerable<XElement> Pola(XNamespace ns, SekcjaVatUe s, string stan, PozycjaVatUe? p)
    {
        if (p is null)
        {
            yield break;
        }

        XElement Pole(string litera, string wartosc) => new(ns + $"P_{s.Symbol}{stan}{litera}", wartosc);
        yield return Pole("a", p.Kraj);
        yield return Pole("b", p.Numer);
        yield return Pole("c", p.Kwota.ToString("0", CultureInfo.InvariantCulture));
        if (s.Trojstronne)
        {
            yield return Pole("d", BezTransakcjiTrojstronnych);
        }
    }

    private static string Liczba(int liczba) => liczba.ToString(CultureInfo.InvariantCulture);
}
