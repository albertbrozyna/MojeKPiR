using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.KursyWalut;

/// <summary>Tabela kursów średnich NBP: A (waluty główne, codziennie) lub B (pozostałe waluty, cotygodniowo).</summary>
public enum TabelaKursow
{
    A = 1,
    B = 2,
}

/// <summary>
/// Opublikowany kurs średni waluty obcej względem PLN (wartość za <see cref="Jednostek"/> jednostek waluty — dla NBP zawsze 1; JPY itp. są w tabeli A jako kurs za 1 jednostkę).
/// Surowy fakt z publikacji źródła; <b>bez interpretacji podatkowej</b> (który dzień kursu stosuje VAT/PIT — dane w BACKLOG V-12/V-30).
/// </summary>
public sealed record KursWaluty(string Waluta, TabelaKursow Tabela, DateOnly DataObowiazywania, string NumerTabeli, decimal Kurs)
{
    public const int Jednostek = 1;

    /// <summary>Walidacja kształtu (kod waluty ISO 4217 — 3 litery, kurs dodatni); nie sprawdza istnienia waluty (to wie źródło).</summary>
    public static Result<KursWaluty> Utworz(string? waluta, TabelaKursow tabela, DateOnly data, string? numerTabeli, decimal kurs)
    {
        var kod = waluta?.Trim().ToUpperInvariant();
        if (kod is not { Length: 3 } || !kod.All(char.IsAsciiLetterUpper))
        {
            return Error.Validation("kursy.waluta_niepoprawna", "Kod waluty to 3 litery (ISO 4217).");
        }

        if (kod == "PLN")
        {
            return Error.Validation("kursy.waluta_pln", "PLN jest walutą bazową — nie ma dla niej kursu.");
        }

        if (kurs <= 0)
        {
            return Error.Validation("kursy.kurs_niepoprawny", "Kurs musi być dodatni.");
        }

        if (string.IsNullOrWhiteSpace(numerTabeli) || numerTabeli.Length > 32)
        {
            return Error.Validation("kursy.numer_tabeli", "Numer tabeli jest wymagany (maks. 32 znaki).");
        }

        return new KursWaluty(kod, tabela, data, numerTabeli.Trim(), kurs);
    }
}

/// <summary>Czyste funkcje nad pobraną serią kursów (bez I/O, bez wiedzy o źródle).</summary>
public static class SeriaKursow
{
    /// <summary>
    /// Ostatni kurs opublikowany <b>przed</b> dniem <paramref name="dzien"/> (data obowiązywania ściśle wcześniejsza); <c>null</c>, gdy seria go nie zawiera.
    /// To wyłącznie wybór z szeregu publikacji — decyzja, czy dla danego zdarzenia podatkowego należy użyć tego kursu, nie należy do tej funkcji.
    /// </summary>
    public static KursWaluty? OstatniPrzedDniem(IEnumerable<KursWaluty> seria, string waluta, TabelaKursow tabela, DateOnly dzien)
    {
        ArgumentNullException.ThrowIfNull(seria);
        KursWaluty? najlepszy = null;
        foreach (var kurs in seria)
        {
            if (kurs.Tabela != tabela || !string.Equals(kurs.Waluta, waluta, StringComparison.OrdinalIgnoreCase) || kurs.DataObowiazywania >= dzien)
            {
                continue;
            }

            if (najlepszy is null || kurs.DataObowiazywania > najlepszy.DataObowiazywania)
            {
                najlepszy = kurs;
            }
        }

        return najlepszy;
    }
}
