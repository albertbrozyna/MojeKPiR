using Microsoft.Extensions.Options;
using MojeKpir.Domain.SharedKernel.Results;
using MojeKpir.Domain.Wymiana;

namespace MojeKpir.Application.Wymiana;

/// <summary>Zlecenie importu/podglądu: plik + (profil albo jawne opcje i mapowanie) + tryb. Wartości jawne zastępują wartości z profilu.</summary>
public sealed record ZadanieImportu(
    string Encja, string? Format, PlikWymiany Plik, Guid? ProfilId, OpcjeFormatu? Opcje, IReadOnlyDictionary<string, string>? Mapowanie, string? Tryb, bool PominBledne = false);

internal sealed record WierszAnalizy(int Nr, IReadOnlyDictionary<string, string?> Wartosci, ExchangeRowAction Akcja, ExchangeRowCheck Check, string? Uwaga);

internal sealed record AnalizaImportu(
    IExchangeEntity Encja, IDataExchangeFormat Format, OpcjeFormatu Opcje, ProfilWymiany? Profil, ExchangeImportMode Tryb, IReadOnlyDictionary<string, string> Mapowanie, TabularData Dane,
    IReadOnlyList<WierszAnalizy> Wiersze, int Puste)
{
    public int Nowe => Wiersze.Count(w => w.Akcja == ExchangeRowAction.Create);

    public int Aktualizacje => Wiersze.Count(w => w.Akcja == ExchangeRowAction.Update);

    public int DuplikatyWPliku => Wiersze.Count(w => w.Akcja == ExchangeRowAction.Skip && w.Uwaga is not null && w.Uwaga.StartsWith("duplikat w pliku", StringComparison.Ordinal));

    public int DuplikatyWBazie => Wiersze.Count(w => w.Akcja == ExchangeRowAction.Skip) - DuplikatyWPliku;

    public int Bledne => Wiersze.Count(w => w.Akcja == ExchangeRowAction.Error);

    public string TrybKod => Tryb == ExchangeImportMode.Update ? "aktualizuj" : "pomin";
}

/// <summary>
/// Wspólny rdzeń podglądu i zatwierdzenia importu: wybór formatu, odczyt, rozwiązanie mapowania (profil → jawne → propozycja), sprawdzenie każdego wiersza bez zapisu
/// i wykrycie duplikatów w pliku (pierwsze wystąpienie wygrywa). Nie zapisuje niczego — zapis wykonuje wyłącznie komenda zatwierdzenia.
/// </summary>
internal sealed class ImportAnalyzer(RejestrFormatowWymiany formaty, IProfilWymianyRepository profile, IOptions<WymianaOptions> options)
{
    public static Result<ExchangeImportMode> ParseTryb(string? tryb) => (tryb?.Trim().ToLowerInvariant()) switch
    {
        null or "" or "pomin" => ExchangeImportMode.Skip,
        "aktualizuj" => ExchangeImportMode.Update,
        _ => Error.Validation("wymiana.tryb", "Tryb: pomin (domyślnie) albo aktualizuj."),
    };

    /// <summary>Format, opcje i dane tabelaryczne z pliku (bez mapowania) — wspólne dla rozpoznania pliku i analizy.</summary>
    public async Task<Result<(IDataExchangeFormat Format, OpcjeFormatu Opcje, ProfilWymiany? Profil, TabularData Dane)>> OdczytajAsync(
        string encja, string? kodFormatu, PlikWymiany plik, Guid? profilId, OpcjeFormatu? jawneOpcje, CancellationToken cancellationToken)
    {
        ProfilWymiany? profil = null;
        if (profilId is { } pid)
        {
            profil = await profile.GetAsync(new ProfilWymianyId(pid), cancellationToken).ConfigureAwait(false);
            if (profil is null)
            {
                return WymianaSupport.ProfilNieIstnieje;
            }

            if (!string.Equals(profil.Encja, encja, StringComparison.Ordinal))
            {
                return Error.Validation("wymiana.profil.encja_niezgodna", "Profil dotyczy innej encji.");
            }
        }

        var kod = string.IsNullOrWhiteSpace(kodFormatu) ? profil?.Format : kodFormatu.Trim();
        var format = kod is not null ? formaty.Find(kod) : formaty.Detect(plik.Nazwa, plik.Tresc);
        if (format is null)
        {
            return kod is null
                ? Error.Validation("wymiana.format_nierozpoznany", "Nie rozpoznano formatu pliku — wskaż format jawnie.")
                : WymianaSupport.FormatNieIstnieje;
        }

        if (!format.CanRead)
        {
            return Error.Validation("wymiana.format_bez_importu", $"Format „{format.Code}” nie obsługuje importu.");
        }

        var opcje = jawneOpcje ?? profil?.Opcje ?? new OpcjeFormatu();
        var poprawne = opcje.Waliduj();
        if (poprawne.IsFailure)
        {
            return poprawne.Error;
        }

        if (format.InvariantValues)
        {
            opcje = opcje with { FormatDaty = "yyyy-MM-dd", SeparatorDziesietny = "." };
        }

        var dane = format.Read(plik.Tresc, opcje, options.Value.Limity);
        if (dane.IsFailure)
        {
            return dane.Error;
        }

        if (dane.Value.Truncated)
        {
            return Error.Validation("wymiana.za_wiele_wierszy", $"Plik ma więcej niż {options.Value.MaksWierszy} wierszy danych — podziel go na mniejsze.");
        }

        if (dane.Value.EntityCode is { } deklarowana && !string.Equals(deklarowana, encja, StringComparison.Ordinal))
        {
            return Error.Validation("wymiana.encja_niezgodna", $"Plik dotyczy encji „{deklarowana}”, a import wskazuje „{encja}”.");
        }

        return (format, opcje, profil, dane.Value);
    }

    public async Task<Result<AnalizaImportu>> AnalizujAsync(IExchangeEntity encja, ZadanieImportu zadanie, CancellationToken cancellationToken)
    {
        var tryb = ParseTryb(zadanie.Tryb);
        if (tryb.IsFailure)
        {
            return tryb.Error;
        }

        var odczyt = await OdczytajAsync(encja.Code, zadanie.Format, zadanie.Plik, zadanie.ProfilId, zadanie.Opcje, cancellationToken).ConfigureAwait(false);
        if (odczyt.IsFailure)
        {
            return odczyt.Error;
        }

        var (format, opcje, profil, dane) = odczyt.Value;
        var pola = await encja.FieldsAsync(cancellationToken).ConfigureAwait(false);
        var mapowanie = zadanie.Mapowanie is { Count: > 0 } jawne
            ? jawne
            : profil?.Mapowanie is { Count: > 0 } zProfilu ? zProfilu : WymianaSupport.Suggest(dane.Headers, pola);
        var indeksy = RozwiazMapowanie(mapowanie, dane, opcje, pola);
        if (indeksy.IsFailure)
        {
            return indeksy.Error;
        }

        var ctx = new ExchangeRowContext(tryb.Value, opcje);
        var wiersze = new List<WierszAnalizy>(dane.Rows.Count);
        var widziane = new Dictionary<string, int>(StringComparer.Ordinal);
        var puste = 0;
        for (var i = 0; i < dane.Rows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var nr = i + 1;
            var wartosci = new Dictionary<string, string?>(StringComparer.Ordinal);
            foreach (var (indeks, pole) in indeksy.Value)
            {
                wartosci[pole] = indeks < dane.Rows[i].Count ? dane.Rows[i][indeks] : null;
            }

            if (wartosci.Values.All(v => v is null))
            {
                puste++;
                continue;
            }

            var check = await encja.CheckAsync(wartosci, ctx, cancellationToken).ConfigureAwait(false);
            var akcja = check.Action;
            string? uwaga = check.Note;
            if (check.IdentityKey is { } klucz && akcja != ExchangeRowAction.Error)
            {
                if (widziane.TryGetValue(klucz, out var pierwszy))
                {
                    akcja = ExchangeRowAction.Skip;
                    uwaga = $"duplikat w pliku (pierwsze wystąpienie: wiersz {pierwszy})";
                }
                else
                {
                    widziane[klucz] = nr;
                }
            }

            wiersze.Add(new WierszAnalizy(nr, wartosci, akcja, check, uwaga));
        }

        return new AnalizaImportu(encja, format, opcje, profil, tryb.Value, mapowanie, dane, wiersze, puste);
    }

    /// <summary>Kolumna pliku (nagłówek bez wielkości liter albo <c>#N</c>) → indeks, pole encji; sprawdza znajomość pól i pokrycie pól wymaganych.</summary>
    internal static Result<List<(int Index, string Field)>> RozwiazMapowanie(IReadOnlyDictionary<string, string> mapowanie, TabularData dane, OpcjeFormatu opcje, IReadOnlyList<ExchangeField> pola)
    {
        if (mapowanie.Count == 0)
        {
            return Error.Validation("wymiana.mapowanie.brak", "Nie ustalono mapowania kolumn — zmapuj co najmniej jedną kolumnę.");
        }

        var poprawne = ProfilWymiany.WalidujMapowanie(mapowanie, opcje.MaNaglowek);
        if (poprawne.IsFailure)
        {
            return poprawne.Error;
        }

        var wynik = new List<(int, string)>();
        var bledy = new Dictionary<string, string[]>(StringComparer.Ordinal);
        var znane = pola.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var (kolumna, pole) in mapowanie)
        {
            var klucz = pole.Trim();
            if (!znane.Contains(klucz))
            {
                bledy[$"mapowanie.{kolumna}"] = [$"Nieznane pole „{klucz}”."];
                continue;
            }

            var indeks = -1;
            if (kolumna.StartsWith('#') && ProfilWymiany.PoprawnyNumerKolumny(kolumna))
            {
                indeks = int.Parse(kolumna.AsSpan(1), System.Globalization.CultureInfo.InvariantCulture) - 1;
                if (indeks >= dane.ColumnCount)
                {
                    bledy[$"mapowanie.{kolumna}"] = [$"Plik ma tylko {dane.ColumnCount} kolumn."];
                    continue;
                }
            }
            else
            {
                var szukana = kolumna.Trim();
                for (var i = 0; i < dane.Headers.Count; i++)
                {
                    if (string.Equals(dane.Headers[i].Trim(), szukana, StringComparison.OrdinalIgnoreCase))
                    {
                        indeks = i;
                        break;
                    }
                }

                if (indeks < 0)
                {
                    bledy[$"mapowanie.{kolumna}"] = [$"W pliku nie ma kolumny „{kolumna}”."];
                    continue;
                }
            }

            wynik.Add((indeks, klucz));
        }

        if (bledy.Count > 0)
        {
            return Error.Validation("wymiana.mapowanie.niepoprawne", "Mapowanie nie pasuje do pliku lub encji.", bledy);
        }

        var zmapowane = wynik.Select(w => w.Item2).ToHashSet(StringComparer.Ordinal);
        var brakujace = pola.Where(p => p.Required && !zmapowane.Contains(p.Key)).Select(p => p.Label).ToList();
        return brakujace.Count > 0
            ? Error.Validation("wymiana.mapowanie.brak_wymaganego", $"Nie zmapowano wymaganych pól: {string.Join(", ", brakujace)}.")
            : wynik;
    }
}
