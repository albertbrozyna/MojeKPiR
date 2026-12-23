using MojeKpir.Domain.Kalendarz;

namespace MojeKpir.Application.Kalendarz.Zrodla;

/// <summary>
/// Przykładowe źródło dla demonstracji i testów rozszerzalności. NIEZWERYFIKOWANE i wyłączone domyślnie: dane nie pochodzą z przepisów,
/// to wyłącznie ilustracja cyklicznego terminu przesuwanego na dzień roboczy. Nie używać do planowania obowiązków podatkowych.
/// </summary>
internal sealed class PrzykladNiezweryfikowaneZrodlo : IDeadlineSource
{
    public const int DzienPrzykladu = 20;

    public string Kod => "przyklad-niezweryfikowany";

    public string Nazwa => "Przykład (niezweryfikowany)";

    public StatusZrodlaTerminow Status => StatusZrodlaTerminow.Niezweryfikowane;

    public bool WlaczoneDomyslnie => false;

    public string? Uwagi => "Tylko ilustracja mechanizmu: nie jest to termin z przepisów. Nie polegaj na tych datach.";

    public IReadOnlyList<TerminZrodla> Terminy(DateOnly od, DateOnly @do, Func<DateOnly, bool> czyWolny)
    {
        var wynik = new List<TerminZrodla>();
        for (var miesiac = new DateOnly(od.Year, od.Month, 1); miesiac <= @do; miesiac = miesiac.AddMonths(1))
        {
            var data = DzienRoboczy.Przesun(new DateOnly(miesiac.Year, miesiac.Month, DzienPrzykladu), PrzesuniecieNaDzienRoboczy.Nastepny, czyWolny);
            if (data >= od && data <= @do)
            {
                wynik.Add(new TerminZrodla($"przyklad:{miesiac:yyyy-MM}", "[PRZYKŁAD, niezweryfikowane] Termin przykładowy", data, "Ilustracja terminu cyklicznego (20. dzień miesiąca, przesunięcie na dzień roboczy).", "brak — dane przykładowe"));
            }
        }

        return wynik;
    }
}
