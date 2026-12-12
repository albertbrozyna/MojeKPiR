using System.Text.Json.Serialization;

namespace MojeKpir.Application.Ocr;

/// <summary>Prostokąt na stronie, współrzędne znormalizowane 0..1 względem rozmiaru strony (lewy górny róg, oś Y w dół) — niezależne od DPI i silnika.</summary>
public sealed record RegionOcr(int Strona, decimal X, decimal Y, decimal Szerokosc, decimal Wysokosc);

/// <summary>Jedna linia rozpoznanego tekstu z położeniem; <c>Pewnosc</c> 0..1 (silnik bez oceny, np. warstwa tekstowa PDF, podaje 1).</summary>
public sealed record LiniaOcr(string Tekst, RegionOcr Region, decimal Pewnosc);

/// <summary>
/// Tekst dokumentu wraz z pozycjami (wejście ekstraktorów). Treść pochodzi z niezaufanego pliku. <c>Linie</c> to segmenty tekstu (silnik dzieli wiersz na
/// kolumny przy dużych odstępach — przydatne dla sprzedawcy/nabywcy), a <see cref="Wiersze"/> to te same segmenty scalone z powrotem w pełne wiersze (tabele, kwoty).
/// </summary>
public sealed record TekstDokumentu(IReadOnlyList<LiniaOcr> Linie, string Silnik, int LiczbaStron)
{
    private const decimal ProgWiersza = 0.006m;

    public string Pelny => string.Join('\n', Linie.Select(l => l.Tekst));

    /// <summary>Segmenty o tym samym położeniu pionowym złączone (trzy spacje) w kolejności od lewej do prawej.</summary>
    public IReadOnlyList<LiniaOcr> Wiersze
    {
        get
        {
            var wynik = new List<LiniaOcr>();
            var grupa = new List<LiniaOcr>();
            foreach (var l in Linie)
            {
                if (grupa.Count > 0 && (grupa[0].Region.Strona != l.Region.Strona || Math.Abs(grupa[0].Region.Y - l.Region.Y) > ProgWiersza))
                {
                    wynik.Add(Scal(grupa));
                    grupa = [];
                }

                grupa.Add(l);
            }

            if (grupa.Count > 0)
            {
                wynik.Add(Scal(grupa));
            }

            return wynik;
        }
    }

    private static LiniaOcr Scal(List<LiniaOcr> grupa)
    {
        if (grupa.Count == 1)
        {
            return grupa[0];
        }

        var wgX = grupa.OrderBy(l => l.Region.X).ToList();
        var lewo = wgX.Min(l => l.Region.X);
        var prawo = wgX.Max(l => l.Region.X + l.Region.Szerokosc);
        var gora = wgX.Min(l => l.Region.Y);
        var dol = wgX.Max(l => l.Region.Y + l.Region.Wysokosc);
        return new LiniaOcr(
            string.Join("   ", wgX.Select(l => l.Tekst)), new RegionOcr(wgX[0].Region.Strona, lewo, gora, prawo - lewo, dol - gora), wgX.Min(l => l.Pewnosc));
    }
}

/// <summary>Wejście silnika: bajty pliku (już zweryfikowane po sygnaturze i rozmiarze) i limity.</summary>
public sealed record WejscieOcr(ReadOnlyMemory<byte> Tresc, string TypTresci, int MaksStron, string Jezyk);

/// <summary>Błąd rozpoznawania z kodem stabilnym dla API (<c>ocr.*</c>); komunikat nie zawiera treści dokumentu.</summary>
public sealed class OcrException(string kod) : Exception(kod)
{
    public string Kod { get; } = kod;
}

/// <summary>Znormalizowane nazwy pól szkicu dokumentu (klucze słownika <see cref="SzkicDokumentu.Pola"/>); plugin może dodać własne klucze.</summary>
public static class PolaSzkicu
{
    public const string NumerFaktury = "numerFaktury";
    public const string DataWystawienia = "dataWystawienia";
    public const string SprzedawcaNazwa = "sprzedawcaNazwa";
    public const string SprzedawcaNip = "sprzedawcaNip";
    public const string NabywcaNazwa = "nabywcaNazwa";
    public const string NabywcaNip = "nabywcaNip";
    public const string Waluta = "waluta";
    public const string Netto = "netto";
    public const string Vat = "vat";
    public const string Brutto = "brutto";
    public const string Iban = "iban";

    public static readonly IReadOnlyList<string> Znane =
        [NumerFaktury, DataWystawienia, SprzedawcaNazwa, SprzedawcaNip, NabywcaNazwa, NabywcaNip, Waluta, Netto, Vat, Brutto, Iban];
}

/// <summary>
/// Pole szkicu: wartość znormalizowana (kwoty jako tekst dziesiętny z kropką, data ISO, NIP 10 cyfr, IBAN bez spacji), pewność 0..1,
/// wskazówka źródłowa (region i fragment tekstu) oraz ekstraktor, który ją zaproponował. Pewność 1 i brak źródła = wpisane ręcznie.
/// </summary>
public sealed record PoleSzkicu(string? Wartosc, decimal Pewnosc, RegionOcr? Zrodlo, string? Fragment, string? Ekstraktor);

/// <summary>
/// Szkic dokumentu (propozycja, nic nie jest księgowane). Zaakceptowany szkic jest zapisywany w tej samej postaci jako <c>SzkicDokumentu</c>
/// dla przyszłego modułu dokumentów zakupu (05c).
/// </summary>
public sealed record SzkicDokumentu(int Wersja, IReadOnlyDictionary<string, PoleSzkicu> Pola, IReadOnlyList<string> Ostrzezenia)
{
    public const int AktualnaWersja = 1;

    [JsonIgnore]
    public static SzkicDokumentu Pusty => new(AktualnaWersja, new Dictionary<string, PoleSzkicu>(), []);

    public string? Wartosc(string pole) => Pola.TryGetValue(pole, out var p) ? p.Wartosc : null;
}
