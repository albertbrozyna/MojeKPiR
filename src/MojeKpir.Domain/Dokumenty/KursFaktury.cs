namespace MojeKpir.Domain.Dokumenty;

/// <summary>
/// Kurs przeliczenia faktury w walucie obcej na złote (art. 31a ustawy o VAT, art. 11a ust. 1 ustawy o PIT, ADR-076). Kurs ręczny ma uzasadnienie
/// zamiast numeru tabeli.
/// </summary>
public sealed record KursFaktury(decimal Kurs, DateOnly? DataTabeli, string? NumerTabeli, string Zrodlo, string? Uzasadnienie)
{
    public const string ZrodloReczne = "Reczny";
    public const int MiejscaKursu = 6;
    public const decimal MaksymalnyKurs = 1_000_000m;
    public const int MaksymalnaDlugoscUzasadnienia = 256;

    public bool CzyReczny => Zrodlo == ZrodloReczne;

    /// <summary>Kwota w złotych, zaokrąglona do pełnych groszy (końcówki od 0,5 grosza w górę — art. 106e ust. 11 ustawy o VAT).</summary>
    public decimal NaZlote(decimal kwota) => decimal.Round(kwota * Kurs, 2, MidpointRounding.AwayFromZero);
}
