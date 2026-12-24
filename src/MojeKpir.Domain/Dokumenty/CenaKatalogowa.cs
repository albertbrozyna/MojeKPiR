namespace MojeKpir.Domain.Dokumenty;

/// <summary>
/// Przeliczenie ceny między katalogiem (zawsze netto) a pozycją faktury (netto albo brutto, zależnie od metody liczenia; ADR-100).
/// To podpowiedź ceny do pola formularza — sumy faktury liczy wyłącznie <see cref="Faktura.Przelicz"/>.
/// </summary>
public static class CenaKatalogowa
{
    private const int MiejscaGrosza = 2;

    /// <summary>Cena pozycji faktury z ceny netto katalogu; <c>null</c>, gdy bez stawki nie da się policzyć ceny brutto.</summary>
    public static decimal? NaFakture(decimal netto, string? stawka, MetodaLiczeniaFaktury metoda)
    {
        if (metoda == MetodaLiczeniaFaktury.OdNetto)
        {
            return Zaokraglij(netto, netto);
        }

        return Faktura.NormalizujStawke(stawka) is { } s ? Zaokraglij(netto * (100m + Procent(s)) / 100m, netto) : null;
    }

    /// <summary>Cena netto do katalogu z ceny pozycji faktury; <c>null</c>, gdy bez stawki nie da się jej wydzielić z ceny brutto.</summary>
    public static decimal? DoKatalogu(decimal cena, string? stawka, MetodaLiczeniaFaktury metoda)
    {
        if (metoda == MetodaLiczeniaFaktury.OdNetto)
        {
            return Zaokraglij(cena, cena);
        }

        return Faktura.NormalizujStawke(stawka) is { } s ? Zaokraglij(cena * 100m / (100m + Procent(s)), cena) : null;
    }

    /// <summary>Stawki bez procentu (np. zwolnienie) nie zmieniają ceny.</summary>
    private static decimal Procent(string stawka) => Faktura.ProcentStawki(stawka) ?? 0m;

    /// <summary>Do grosza, a gdy cena źródłowa jest dokładniejsza (np. za kWh) — z jej dokładnością; końcowe zera z bazy nie są dokładnością.</summary>
    private static decimal Zaokraglij(decimal cena, decimal zrodlo)
    {
        var miejsca = MiejscaGrosza;
        while (miejsca < Faktura.MiejscaCeny && decimal.Round(zrodlo, miejsca) != zrodlo)
        {
            miejsca++;
        }

        return decimal.Round(cena, miejsca, MidpointRounding.AwayFromZero);
    }
}
