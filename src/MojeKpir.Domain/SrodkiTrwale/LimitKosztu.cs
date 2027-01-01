namespace MojeKpir.Domain.SrodkiTrwale;

/// <summary>
/// Koszt podatkowy spłaty rozłożonej w czasie, gdy kosztem jest tylko część wartości (np. samochód ponad limit z art. 23 ust. 1 pkt 4 ustawy o PIT).
/// Liczony narastająco: suma kosztów nigdy nie przekracza limitu, bo zaokrąglenia kolejnych miesięcy się nie sumują.
/// </summary>
public static class LimitKosztu
{
    /// <summary>Część bieżącej kwoty będąca kosztem podatkowym.</summary>
    /// <param name="kwota">Bieżący odpis albo spłata.</param>
    /// <param name="wczesniej">Suma wcześniejszych odpisów albo spłat.</param>
    /// <param name="wartosc">Cała wartość początkowa.</param>
    /// <param name="limit">Część wartości będąca kosztem; <c>null</c> — bez limitu.</param>
    public static decimal Koszt(decimal kwota, decimal wczesniej, decimal wartosc, decimal? limit) =>
        limit is { } l && l < wartosc ? Dotychczas(wczesniej + kwota, wartosc, l) - Dotychczas(wczesniej, wartosc, l) : kwota;

    private static decimal Dotychczas(decimal suma, decimal wartosc, decimal limit) => decimal.Round(Math.Min(suma, wartosc) * limit / wartosc, 2, MidpointRounding.AwayFromZero);
}
