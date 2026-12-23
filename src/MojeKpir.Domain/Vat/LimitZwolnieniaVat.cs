namespace MojeKpir.Domain.Vat;

/// <summary>Sprzedaż jednego dokumentu w złotych bez podatku (korekta — ze znakiem).</summary>
public sealed record SprzedazDoLimitu(DateOnly Data, string Numer, decimal Netto, decimal NettoZwolnionePrzedmiotowo);

public sealed record StanLimituZwolnieniaVat(
    decimal Limit, decimal Sprzedaz, decimal ZwolnionaPrzedmiotowo, decimal Wykorzystanie, SprzedazDoLimitu? Przekroczenie);

/// <summary>Limit zwolnienia podmiotowego (art. 113 ust. 1, 5, 9 i 10 ustawy o VAT) — czyste obliczenia.</summary>
public static class LimitZwolnieniaVat
{
    /// <summary>Limit w roku rozpoczęcia działalności: proporcjonalnie do liczby dni od rozpoczęcia do końca roku.</summary>
    public static decimal LimitRoku(decimal limitRoczny, int rok, DateOnly? rozpoczecie)
    {
        if (rozpoczecie is not { } start || start.Year != rok)
        {
            return limitRoczny;
        }

        var koniec = new DateOnly(rok, 12, 31);
        return decimal.Round(limitRoczny * (koniec.DayNumber - start.DayNumber + 1) / koniec.DayOfYear, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// Stan limitu narastająco; <see cref="StanLimituZwolnieniaVat.Przekroczenie"/> to pierwszy dokument, którym sprzedaż przekroczyła limit (od tej czynności
    /// zwolnienie traci moc). Sprzedaż zwolniona przedmiotowo jest wliczana ostrożnie — część jej rodzajów wyłącza art. 113 ust. 2 pkt 2.
    /// </summary>
    public static StanLimituZwolnieniaVat Oblicz(decimal limit, IEnumerable<SprzedazDoLimitu> sprzedaz)
    {
        ArgumentNullException.ThrowIfNull(sprzedaz);
        decimal suma = 0m, zwolniona = 0m;
        SprzedazDoLimitu? przekroczenie = null;
        foreach (var s in sprzedaz.OrderBy(s => s.Data).ThenBy(s => s.Numer, StringComparer.Ordinal))
        {
            suma += s.Netto;
            zwolniona += s.NettoZwolnionePrzedmiotowo;
            if (przekroczenie is null && suma > limit)
            {
                przekroczenie = s;
            }
        }

        return new(limit, suma, zwolniona, limit == 0m ? 0m : decimal.Round(suma * 100m / limit, 2, MidpointRounding.AwayFromZero), przekroczenie);
    }
}
