using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Reguly;

/// <summary>Klucz reguły o znanym typie wartości; nazwa w formacie <c>modul.nazwa</c> (małe litery, cyfry, podkreślenie).</summary>
public readonly record struct RuleKey<T>(string Name)
{
    public override string ToString() => Name;
}

public enum StatusReguly
{
    Niezweryfikowana = 0,
    Zweryfikowana = 1,
}

/// <summary>Źródło wartości reguły: akt prawny, jednostka redakcyjna i adres (obowiązkowe dla każdej wartości).</summary>
public sealed record ZrodloReguly(string Url, string Akt, string Jednostka);

/// <summary>Próg/przedział podatkowy: od (włącznie), do (wyłącznie, null = bez górnej granicy), stawka i kwota stała — ogólna struktura dla skali, ryczałtu i składki zdrowotnej.</summary>
public sealed record ProgPodatkowy(decimal Od, decimal? Do, decimal Stawka, decimal KwotaStala);

/// <summary>Definicja terminu: np. „dzień N miesiąca następującego po okresie”, „ostatni dzień miesiąca”; z opcją przesunięcia na dzień roboczy (wyliczenia w 12b).</summary>
public sealed record TerminDefinicja(RodzajTerminu Rodzaj, int Dzien, int PrzesuniecieMiesiecy, bool PrzesunNaDzienRoboczy);

public enum RodzajTerminu
{
    DzienMiesiacaNastepujacegoPoOkresie = 1,
    OstatniDzienMiesiaca = 2,
    DzienStaly = 3,
}

/// <summary>
/// Wartość reguły podatkowej z datą obowiązywania (przedział domknięty <c>[ObowiazujeOd, ObowiazujeDo]</c>; <c>null</c> = bezterminowo).
/// Wartość zweryfikowana jest niemutowalna — zmiana przepisu to nowy rekord z nowym przedziałem.
/// </summary>
public sealed class WartoscReguly
{
    public WartoscReguly(string klucz, string wartoscJson, DateOnly obowiazujeOd, DateOnly? obowiazujeDo, ZrodloReguly zrodlo, DateOnly? zweryfikowanoDnia, StatusReguly status)
    {
        Klucz = klucz;
        WartoscJson = wartoscJson;
        ObowiazujeOd = obowiazujeOd;
        ObowiazujeDo = obowiazujeDo;
        Zrodlo = zrodlo;
        ZweryfikowanoDnia = zweryfikowanoDnia;
        Status = status;
    }

    public string Klucz { get; }

    /// <summary>Wartość w kanonicznym JSON (typ wynika z definicji klucza).</summary>
    public string WartoscJson { get; }

    public DateOnly ObowiazujeOd { get; }

    public DateOnly? ObowiazujeDo { get; }

    public ZrodloReguly Zrodlo { get; }

    public DateOnly? ZweryfikowanoDnia { get; }

    public StatusReguly Status { get; }

    public bool Obowiazuje(DateOnly data) => data >= ObowiazujeOd && (ObowiazujeDo is null || data <= ObowiazujeDo);

    /// <summary>Walidacja pojedynczego rekordu: źródło, przedział i spójność statusu z datą weryfikacji.</summary>
    public Result Waliduj()
    {
        if (string.IsNullOrWhiteSpace(Klucz) || !FormatKlucza.IsMatch(Klucz))
        {
            return Error.Validation("regula.klucz_niepoprawny", $"Niepoprawny klucz reguły '{Klucz}' (format: modul.nazwa).");
        }

        if (string.IsNullOrWhiteSpace(Zrodlo.Url) || string.IsNullOrWhiteSpace(Zrodlo.Akt) || string.IsNullOrWhiteSpace(Zrodlo.Jednostka))
        {
            return Error.Validation("regula.brak_zrodla", $"Reguła '{Klucz}' wymaga źródła (url, akt, jednostka).");
        }

        if (ObowiazujeDo is { } to && to < ObowiazujeOd)
        {
            return Error.Validation("regula.przedzial_niepoprawny", $"Reguła '{Klucz}': koniec obowiązywania przed początkiem.");
        }

        if ((Status == StatusReguly.Zweryfikowana) != (ZweryfikowanoDnia is not null))
        {
            return Error.Validation("regula.weryfikacja_niespojna", $"Reguła '{Klucz}': status zweryfikowana wymaga daty weryfikacji i odwrotnie.");
        }

        return Result.Success();
    }

    /// <summary>Czy rekord to ten sam fakt co <paramref name="inny"/> (identyczna treść) — warunek idempotentnego seedowania.</summary>
    public bool TaSamaTresc(WartoscReguly inny) =>
        Klucz == inny.Klucz && WartoscJson == inny.WartoscJson && ObowiazujeOd == inny.ObowiazujeOd && ObowiazujeDo == inny.ObowiazujeDo
        && Zrodlo == inny.Zrodlo && ZweryfikowanoDnia == inny.ZweryfikowanoDnia && Status == inny.Status;

    /// <summary>Czy <paramref name="nowa"/> tylko zamyka ten bezterminowy przedział (przepis zmienił się od następnego dnia), nie ruszając wartości ani źródła.</summary>
    public bool ZamykaJa(WartoscReguly nowa)
    {
        ArgumentNullException.ThrowIfNull(nowa);
        return ObowiazujeDo is null && nowa.ObowiazujeDo is { } koniec
            && TaSamaTresc(new WartoscReguly(nowa.Klucz, nowa.WartoscJson, nowa.ObowiazujeOd, null, nowa.Zrodlo, nowa.ZweryfikowanoDnia, nowa.Status)) && koniec >= ObowiazujeOd;
    }

    private static readonly System.Text.RegularExpressions.Regex FormatKlucza =
        new("^[a-z][a-z0-9]*\\.[a-z][a-z0-9_]*$", System.Text.RegularExpressions.RegexOptions.Compiled | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
}

/// <summary>Historia wartości jednego klucza: brak nakładania przedziałów i rozwiązywanie na dzień.</summary>
public static class HistoriaReguly
{
    /// <summary>Błąd, gdy przedziały wartości tego samego klucza nakładają się.</summary>
    public static Result WalidujBrakNakladania(IEnumerable<WartoscReguly> wartosci)
    {
        ArgumentNullException.ThrowIfNull(wartosci);
        foreach (var grupa in wartosci.GroupBy(w => w.Klucz, StringComparer.Ordinal))
        {
            var lista = grupa.OrderBy(w => w.ObowiazujeOd).ToList();
            for (var i = 1; i < lista.Count; i++)
            {
                var poprzednia = lista[i - 1];
                if (poprzednia.ObowiazujeDo is null || poprzednia.ObowiazujeDo >= lista[i].ObowiazujeOd)
                {
                    return Error.Conflict("regula.nakladanie", $"Reguła '{grupa.Key}': przedziały {poprzednia.ObowiazujeOd}…{poprzednia.ObowiazujeDo} i {lista[i].ObowiazujeOd}… nakładają się.");
                }
            }
        }

        return Result.Success();
    }

    /// <summary>Wartość obowiązująca w dniu <paramref name="data"/> albo błąd — brak wartości nie ma domyślnej.</summary>
    public static Result<WartoscReguly> Rozwiaz(IEnumerable<WartoscReguly> wartosci, string klucz, DateOnly data)
    {
        ArgumentNullException.ThrowIfNull(wartosci);
        var pasujace = wartosci.Where(w => w.Klucz == klucz && w.Obowiazuje(data)).ToList();
        return pasujace.Count switch
        {
            0 => Error.NotFound("regula.brak_wartosci", $"Brak wartości reguły '{klucz}' na dzień {data:yyyy-MM-dd}."),
            1 => pasujace[0],
            _ => Error.Conflict("regula.nakladanie", $"Reguła '{klucz}' ma więcej niż jedną wartość na dzień {data:yyyy-MM-dd}."),
        };
    }
}
