using System.Text.RegularExpressions;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.UkladyUI;

/// <summary>
/// Walidacja układu względem katalogu pól zasobu (ADR-062). Reguły: nieznane pola odrzucane, pola wymagane (bez wartości domyślnej) nie mogą być ukryte,
/// etykiety to czysty tekst (bez &lt; &gt; i znaków sterujących), limity liczności/zakresów, spójność odwołań sekcja/zakładka. Układ nigdy nie nadaje uprawnień —
/// katalog jest budowany z uprawnieniami, a odpowiedź metadanych i tak filtruje pola po uprawnieniach.
/// </summary>
public static partial class UkladWalidator
{
    public const int MaksZakladek = 10;
    public const int MaksSekcji = 50;
    public const int MaksPol = 400;
    public const int MaksEtykiety = 80;
    public const int MaksPodpowiedzi = 300;
    public const int MaksWierszy = 200;
    public const int MaksKolejnosci = 10_000;

    public static readonly IReadOnlySet<string> Wyrownania = new HashSet<string>(["left", "center", "right"], StringComparer.Ordinal);
    public static readonly IReadOnlySet<string> Polozenia = new HashSet<string>(["top", "left", "right", "bottom"], StringComparer.Ordinal);

    public static Result Waliduj(UkladModel? model, string rodzaj, IReadOnlyList<UkladPoleKatalogDto> katalog)
    {
        if (model is null)
        {
            return Error.Validation("uklady.niepoprawny", "Brak treści układu.");
        }

        var bledy = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void B(string klucz, string komunikat)
        {
            if (!bledy.TryGetValue(klucz, out var l))
            {
                bledy[klucz] = l = [];
            }

            if (l.Count < 5)
            {
                l.Add(komunikat);
            }
        }

        if (model.WersjaSchematu != Domain.UkladyUI.ReguliUkladow.AktualnaWersjaSchematu)
        {
            B("wersjaSchematu", "Nieobsługiwana wersja schematu układu.");
        }

        var znane = katalog.ToDictionary(k => k.Klucz, StringComparer.Ordinal);
        if (rodzaj == RodzajeUkladu.Formularz)
        {
            WalidujFormularz(model, znane, B);
        }
        else
        {
            WalidujListe(model, znane, B);
        }

        return bledy.Count == 0
            ? Result.Success()
            : Error.Validation("uklady.niepoprawny", "Układ jest niepoprawny.", bledy.ToDictionary(p => p.Key, p => p.Value.ToArray(), StringComparer.Ordinal));
    }

    public static bool PoprawnaEtykieta(string? s, int max = MaksEtykiety) =>
        s is not null && s.Trim().Length is >= 1 && s.Length <= max && !s.Any(char.IsControl) && s.AsSpan().IndexOfAny('<', '>') < 0;

    private static void WalidujFormularz(UkladModel m, Dictionary<string, UkladPoleKatalogDto> znane, Action<string, string> b)
    {
        if (m.Kolumny.Count > 0 || m.Sortowanie is not null)
        {
            b("kolumny", "Układ formularza nie może zawierać kolumn ani sortowania.");
        }

        if (m.Zakladki.Count > MaksZakladek)
        {
            b("zakladki", $"Najwyżej {MaksZakladek} zakładek.");
        }

        if (m.Sekcje.Count > MaksSekcji)
        {
            b("sekcje", $"Najwyżej {MaksSekcji} sekcji.");
        }

        if (m.Pola.Count > MaksPol)
        {
            b("pola", $"Najwyżej {MaksPol} pól.");
            return;
        }

        var zakladki = new HashSet<string>(StringComparer.Ordinal);
        foreach (var z in m.Zakladki.Take(MaksZakladek))
        {
            if (!PoprawnyId(z.Id) || !zakladki.Add(z.Id))
            {
                b("zakladki", $"Identyfikator zakładki „{Skrot(z.Id)}” jest niepoprawny lub zduplikowany ([a-z0-9_-], do 32 znaków).");
            }

            if (!PoprawnaEtykieta(z.Etykieta))
            {
                b("zakladki", $"Etykieta zakładki: 1–{MaksEtykiety} znaków, bez < > i znaków sterujących.");
            }

            ZakresKolejnosci(z.Kolejnosc, "zakladki", b);
        }

        var sekcje = new HashSet<string>(StringComparer.Ordinal);
        foreach (var s in m.Sekcje.Take(MaksSekcji))
        {
            if (!PoprawnyId(s.Id) || !sekcje.Add(s.Id))
            {
                b("sekcje", $"Identyfikator sekcji „{Skrot(s.Id)}” jest niepoprawny lub zduplikowany.");
            }

            if (s.Etykieta is not null && !PoprawnaEtykieta(s.Etykieta))
            {
                b("sekcje", $"Etykieta sekcji: 1–{MaksEtykiety} znaków, bez < > i znaków sterujących.");
            }

            if (s.Zakladka is not null && !zakladki.Contains(s.Zakladka))
            {
                b("sekcje", $"Sekcja „{Skrot(s.Id)}” wskazuje nieistniejącą zakładkę.");
            }

            if (s.Kolumny is < 1 or > 12)
            {
                b("sekcje", "Liczba kolumn sekcji: 1–12.");
            }

            ZakresKolejnosci(s.Kolejnosc, "sekcje", b);
        }

        var widziane = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in m.Pola)
        {
            var klucz = $"pola[{Skrot(p.Klucz)}]";
            if (p.Klucz is null || !znane.TryGetValue(p.Klucz, out var wpis))
            {
                b(klucz, "Nieznane pole (nie ma go w katalogu tego zasobu).");
                continue;
            }

            if (!widziane.Add(p.Klucz))
            {
                b(klucz, "Pole występuje więcej niż raz.");
            }

            if (!p.Widoczne && !wpis.MoznaUkryc)
            {
                b(klucz, "Pole wymagane nie może być ukryte (chyba że ma wartość domyślną lub uzupełnia je serwer).");
            }

            if (p.Etykieta is not null && !PoprawnaEtykieta(p.Etykieta))
            {
                b(klucz, $"Etykieta: 1–{MaksEtykiety} znaków, bez < > i znaków sterujących.");
            }

            if (p.Podpowiedz is not null && !PoprawnaEtykieta(p.Podpowiedz, MaksPodpowiedzi))
            {
                b(klucz, $"Podpowiedź: 1–{MaksPodpowiedzi} znaków, bez < > i znaków sterujących.");
            }

            if (p.Sekcja is not null && !sekcje.Contains(p.Sekcja))
            {
                b(klucz, "Pole wskazuje nieistniejącą sekcję.");
            }

            if (p.Wiersz is { } w && (w < 1 || w > MaksWierszy))
            {
                b(klucz, $"Wiersz: 1–{MaksWierszy}.");
            }

            if (p.Kolumna is { } k && (k < 1 || k > 12))
            {
                b(klucz, "Kolumna: 1–12.");
            }

            if (p.Szerokosc is { } sz && (sz < 1 || sz > 12))
            {
                b(klucz, "Szerokość (rozpiętość kolumn): 1–12.");
            }

            if (p.Kolumna is { } k2 && p.Szerokosc is { } sz2 && k2 + sz2 - 1 > 12)
            {
                b(klucz, "Pole wychodzi poza siatkę (kolumna + szerokość − 1 ≤ 12).");
            }

            if (p.Wyrownanie is not null && !Wyrownania.Contains(p.Wyrownanie))
            {
                b(klucz, "Wyrównanie: left, center lub right.");
            }

            if (p.Polozenie is not null && !Polozenia.Contains(p.Polozenie))
            {
                b(klucz, "Położenie etykiety: top, left, right lub bottom.");
            }

            ZakresKolejnosci(p.Kolejnosc, klucz, b);
        }
    }

    private static void WalidujListe(UkladModel m, Dictionary<string, UkladPoleKatalogDto> znane, Action<string, string> b)
    {
        if (m.Zakladki.Count > 0 || m.Sekcje.Count > 0 || m.Pola.Count > 0)
        {
            b("pola", "Układ listy nie może zawierać zakładek, sekcji ani pól formularza.");
        }

        if (m.Kolumny.Count > MaksPol)
        {
            b("kolumny", $"Najwyżej {MaksPol} kolumn.");
            return;
        }

        var widziane = new HashSet<string>(StringComparer.Ordinal);
        foreach (var c in m.Kolumny)
        {
            var klucz = $"kolumny[{Skrot(c.Klucz)}]";
            if (c.Klucz is null || !znane.ContainsKey(c.Klucz))
            {
                b(klucz, "Nieznana kolumna (nie ma jej w katalogu tego zasobu).");
                continue;
            }

            if (!widziane.Add(c.Klucz))
            {
                b(klucz, "Kolumna występuje więcej niż raz.");
            }

            if (c.Etykieta is not null && !PoprawnaEtykieta(c.Etykieta))
            {
                b(klucz, $"Etykieta: 1–{MaksEtykiety} znaków, bez < > i znaków sterujących.");
            }

            if (c.Szerokosc is { } sz && (sz < 40 || sz > 800))
            {
                b(klucz, "Szerokość kolumny: 40–800 px.");
            }

            if (c.Wyrownanie is not null && !Wyrownania.Contains(c.Wyrownanie))
            {
                b(klucz, "Wyrównanie: left, center lub right.");
            }

            ZakresKolejnosci(c.Kolejnosc, klucz, b);
        }

        if (m.Kolumny.Count > 0 && m.Kolumny.All(c => !c.Widoczna))
        {
            b("kolumny", "Co najmniej jedna kolumna musi być widoczna.");
        }

        if (m.Sortowanie is { } s)
        {
            if (!znane.TryGetValue(s.Klucz ?? string.Empty, out var wpis) || !wpis.Sortowalne)
            {
                b("sortowanie", "Sortowanie domyślne wskazuje kolumnę nieznaną lub niesortowalną.");
            }

            if (s.Kierunek is not ("asc" or "desc"))
            {
                b("sortowanie", "Kierunek sortowania: asc lub desc.");
            }
        }
    }

    private static void ZakresKolejnosci(int kolejnosc, string klucz, Action<string, string> b)
    {
        if (kolejnosc is < -MaksKolejnosci or > MaksKolejnosci)
        {
            b(klucz, $"Kolejność: {-MaksKolejnosci}…{MaksKolejnosci}.");
        }
    }

    private static bool PoprawnyId(string? s) => s is not null && IdRegex().IsMatch(s);

    /// <summary>Skraca wartość wstawianą do komunikatu (dane użytkownika nie trafiają w całości do odpowiedzi).</summary>
    private static string Skrot(string? s) => s is null ? string.Empty : s.Length <= 40 ? new string([.. s.Where(c => !char.IsControl(c))]) : string.Concat(s.AsSpan(0, 40), "…");

    [GeneratedRegex("^[a-z0-9_-]{1,32}$")]
    private static partial Regex IdRegex();
}
