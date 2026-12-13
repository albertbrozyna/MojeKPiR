using System.Globalization;
using MojeKpir.Application.Ocr.Extractors;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Ocr;

/// <summary>Składanie szkicu z wyników ekstraktorów oraz walidacja szkicu poprawionego przez człowieka. Czysta logika, bez I/O.</summary>
public static class SzkicLogika
{
    public const int MaksWartosc = 300;
    public const int MaksPol = 40;
    public const int MaksKluczPola = 40;

    /// <summary>
    /// Scala wyniki ekstraktorów (dla pola wygrywa najwyższa pewność, remis — kolejność wejścia), normalizuje wartości (wynik niepoprawny jest odrzucany z ostrzeżeniem —
    /// wyjście ekstraktora jest niezaufane) i sprawdza spójność kwot.
    /// </summary>
    public static SzkicDokumentu Zloz(IEnumerable<IReadOnlyDictionary<string, PoleSzkicu>> wyniki, IEnumerable<string>? ostrzezeniaWstepne = null)
    {
        ArgumentNullException.ThrowIfNull(wyniki);
        var ostrzezenia = new List<string>(ostrzezeniaWstepne ?? []);
        var pola = new Dictionary<string, PoleSzkicu>(StringComparer.Ordinal);
        foreach (var wynik in wyniki)
        {
            foreach (var (klucz, pole) in wynik)
            {
                if (!KluczPoprawny(klucz) || pola.Count >= MaksPol && !pola.ContainsKey(klucz))
                {
                    ostrzezenia.Add("ocr.pole_pominiete");
                    continue;
                }

                var znormalizowane = Normalizuj(klucz, pole);
                if (znormalizowane is null)
                {
                    ostrzezenia.Add("ocr.pole_niepoprawne:" + klucz);
                    continue;
                }

                if (!pola.TryGetValue(klucz, out var obecne) || znormalizowane.Pewnosc > obecne.Pewnosc)
                {
                    pola[klucz] = znormalizowane;
                }
            }
        }

        SprawdzSpojnosc(pola, ostrzezenia);
        foreach (var wymagane in new[] { PolaSzkicu.NumerFaktury, PolaSzkicu.Brutto, PolaSzkicu.SprzedawcaNip })
        {
            if (!pola.ContainsKey(wymagane))
            {
                ostrzezenia.Add("ocr.brak_pola:" + wymagane);
            }
        }

        return new SzkicDokumentu(SzkicDokumentu.AktualnaWersja, pola, [.. ostrzezenia.Distinct(StringComparer.Ordinal)]);
    }

    private static bool KluczPoprawny(string klucz) =>
        klucz.Length is > 0 and <= MaksKluczPola && char.IsAsciiLetter(klucz[0]) && klucz.All(char.IsAsciiLetterOrDigit);

    private static void SprawdzSpojnosc(Dictionary<string, PoleSzkicu> pola, List<string> ostrzezenia)
    {
        if (Kwota(pola, PolaSzkicu.Netto) is { } netto && Kwota(pola, PolaSzkicu.Vat) is { } vat && Kwota(pola, PolaSzkicu.Brutto) is { } brutto)
        {
            var zgodne = netto + vat == brutto;
            foreach (var klucz in new[] { PolaSzkicu.Netto, PolaSzkicu.Vat, PolaSzkicu.Brutto })
            {
                var p = pola[klucz];
                pola[klucz] = p with { Pewnosc = zgodne ? Math.Max(p.Pewnosc, 0.95m) : Math.Min(p.Pewnosc, 0.4m) };
            }

            if (!zgodne)
            {
                ostrzezenia.Add("ocr.suma_niezgodna");
            }
        }

        if (pola.TryGetValue(PolaSzkicu.SprzedawcaNip, out var s) && pola.TryGetValue(PolaSzkicu.NabywcaNip, out var n) && s.Wartosc == n.Wartosc)
        {
            ostrzezenia.Add("ocr.nip_sprzedawcy_rowny_nabywcy");
        }
    }

    private static decimal? Kwota(Dictionary<string, PoleSzkicu> pola, string klucz) =>
        pola.TryGetValue(klucz, out var p) && decimal.TryParse(p.Wartosc, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var k) ? k : null;

    /// <summary>Normalizuje wartość znanych pól; <c>null</c> = wartość niepoprawna. Pola nieznane (z pluginów) są tylko przycinane.</summary>
    private static PoleSzkicu? Normalizuj(string klucz, PoleSzkicu pole)
    {
        if (string.IsNullOrWhiteSpace(pole.Wartosc))
        {
            return null;
        }

        var wartosc = pole.Wartosc.Trim();
        if (wartosc.Length > MaksWartosc || wartosc.Any(char.IsControl))
        {
            return null;
        }

        var pewnosc = Math.Clamp(pole.Pewnosc, 0m, 1m);
        string? znormalizowana = klucz switch
        {
            PolaSzkicu.SprzedawcaNip or PolaSzkicu.NabywcaNip => NipLubSurowy(wartosc, ref pewnosc),
            PolaSzkicu.Iban => Parsowanie.IbanPoprawny(wartosc, out var iban) ? iban : null,
            PolaSzkicu.Netto or PolaSzkicu.Vat or PolaSzkicu.Brutto => Parsowanie.KwotaPoprawna(wartosc, out var k) ? k : null,
            PolaSzkicu.DataWystawienia => Parsowanie.DataPoprawna(wartosc, out var d) ? d : null,
            PolaSzkicu.Waluta => Parsowanie.WalutaPoprawna(wartosc, out var w) ? w : null,
            _ => wartosc,
        };

        return znormalizowana is null
            ? null
            : new PoleSzkicu(
                znormalizowana, pewnosc, pole.Zrodlo, pole.Fragment is null ? null : Parsowanie.Fragment(pole.Fragment),
                pole.Ekstraktor is null ? null : Parsowanie.Fragment(pole.Ekstraktor, 50));
    }

    /// <summary>NIP o złej sumie kontrolnej zostaje w szkicu (człowiek może go poprawić), ale z niską pewnością; akceptacja go odrzuci.</summary>
    private static string? NipLubSurowy(string wartosc, ref decimal pewnosc)
    {
        if (Parsowanie.NipPoprawny(wartosc, out var nip))
        {
            return nip;
        }

        var cyfry = new string(wartosc.Where(char.IsAsciiDigit).ToArray());
        if (cyfry.Length != 10)
        {
            return null;
        }

        pewnosc = Math.Min(pewnosc, 0.2m);
        return cyfry;
    }

    /// <summary>
    /// Szkic zatwierdzany przez człowieka: <paramref name="edytowane"/> to pełny końcowy zestaw pól (puste = usunięte). Wartości niezmienione zachowują pewność i źródło,
    /// zmienione dostają pewność 1 bez źródła (wpis ręczny). Błędy walidacji wskazują pole.
    /// </summary>
    public static Result<SzkicDokumentu> Zatwierdz(SzkicDokumentu zapisany, IReadOnlyDictionary<string, string?> edytowane)
    {
        ArgumentNullException.ThrowIfNull(zapisany);
        ArgumentNullException.ThrowIfNull(edytowane);
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var pola = new Dictionary<string, PoleSzkicu>(StringComparer.Ordinal);
        if (edytowane.Count > MaksPol)
        {
            return Error.Validation("ocr.za_duzo_pol", "Zbyt wiele pól szkicu.");
        }

        foreach (var (klucz, surowa) in edytowane)
        {
            if (!KluczPoprawny(klucz) || (!PolaSzkicu.Znane.Contains(klucz) && !zapisany.Pola.ContainsKey(klucz)))
            {
                bledy[klucz.Length > MaksKluczPola ? "pole" : klucz] = ["Nieznane pole szkicu."];
                continue;
            }

            if (string.IsNullOrWhiteSpace(surowa))
            {
                continue;
            }

            var wartosc = surowa.Trim();
            var pewnosc = 1m;
            var blad = Waliduj(klucz, wartosc, out var znormalizowana);
            if (blad is not null)
            {
                bledy[klucz] = [blad];
                continue;
            }

            if (zapisany.Pola.TryGetValue(klucz, out var poprzednie) && poprzednie.Wartosc == znormalizowana)
            {
                pola[klucz] = poprzednie;
            }
            else
            {
                pola[klucz] = new PoleSzkicu(znormalizowana, pewnosc, null, null, "reczne");
            }
        }

        if (bledy.Count == 0 && Kwota(pola, PolaSzkicu.Netto) is { } netto && Kwota(pola, PolaSzkicu.Vat) is { } vat && Kwota(pola, PolaSzkicu.Brutto) is { } brutto && netto + vat != brutto)
        {
            bledy[PolaSzkicu.Brutto] = ["Netto + VAT musi być równe brutto."];
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("ocr.szkic_niepoprawny", "Szkic zawiera niepoprawne wartości.", bledy);
        }

        return new SzkicDokumentu(SzkicDokumentu.AktualnaWersja, pola, []);
    }

    private static string? Waliduj(string klucz, string wartosc, out string znormalizowana)
    {
        znormalizowana = wartosc;
        if (wartosc.Length > MaksWartosc || wartosc.Any(char.IsControl))
        {
            return "Wartość jest zbyt długa albo zawiera znaki sterujące.";
        }

        switch (klucz)
        {
            case PolaSzkicu.SprzedawcaNip or PolaSzkicu.NabywcaNip:
                return Parsowanie.NipPoprawny(wartosc, out znormalizowana) ? null : "Niepoprawny NIP (10 cyfr, suma kontrolna).";
            case PolaSzkicu.Iban:
                return Parsowanie.IbanPoprawny(wartosc, out znormalizowana) ? null : "Niepoprawny IBAN.";
            case PolaSzkicu.Netto or PolaSzkicu.Vat or PolaSzkicu.Brutto:
                return Parsowanie.KwotaPoprawna(wartosc, out znormalizowana) ? null : "Kwota: liczba nieujemna z kropką dziesiętną i maks. 2 miejscami.";
            case PolaSzkicu.DataWystawienia:
                return Parsowanie.DataPoprawna(wartosc, out znormalizowana) ? null : "Data w formacie RRRR-MM-DD.";
            case PolaSzkicu.Waluta:
                return Parsowanie.WalutaPoprawna(wartosc, out znormalizowana) ? null : "Waluta: trzyliterowy kod ISO.";
            default:
                return null;
        }
    }
}
