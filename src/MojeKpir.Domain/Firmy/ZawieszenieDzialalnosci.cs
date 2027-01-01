namespace MojeKpir.Domain.Firmy;

/// <summary>
/// Zawieszenie działalności zapisane jako okres firmy (ten sam rejestr co ulgi). Trwa od dnia zawieszenia do dnia poprzedzającego wznowienie
/// (art. 24 ust. 7 ustawy – Prawo przedsiębiorców).
/// </summary>
public static class ZawieszenieDzialalnosci
{
    public const string Rodzaj = "Zawieszenie";

    public static bool Dzien(IEnumerable<UlgaFirmy> okresy, DateOnly dzien) =>
        okresy.Any(o => o.Rodzaj == Rodzaj && o.Od <= dzien && (o.Do is null || o.Do >= dzien));

    /// <summary>Czy zawieszenie obejmuje każdy dzień zakresu (także kilka okresów następujących po sobie).</summary>
    public static bool CalyOkres(IReadOnlyCollection<UlgaFirmy> okresy, DateOnly od, DateOnly doDnia)
    {
        ArgumentNullException.ThrowIfNull(okresy);
        var dzien = od;
        foreach (var o in okresy.Where(o => o.Rodzaj == Rodzaj).OrderBy(o => o.Od))
        {
            if (o.Od > dzien)
            {
                break;
            }

            if (o.Do is null || o.Do >= doDnia)
            {
                return true;
            }

            if (o.Do >= dzien)
            {
                dzien = o.Do.Value.AddDays(1);
            }
        }

        return false;
    }
}
