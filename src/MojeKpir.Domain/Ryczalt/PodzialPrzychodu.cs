using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Domain.Ryczalt;

/// <summary>Podział przychodu z faktury na stawki ryczałtu wg stawek pozycji (netto, w złotych).</summary>
public static class PodzialPrzychodu
{
    /// <summary>
    /// Suma podziału zgadza się co do grosza z netto dokumentu w złotych. Pozycja bez stawki dostaje <paramref name="domyslna"/>; <c>null</c> — gdy brak kursu waluty albo
    /// stawki. Korekta dzieli różnicę pozycji po i przed.
    /// </summary>
    public static IReadOnlyDictionary<string, decimal>? Faktury(Faktura faktura, string? domyslna)
    {
        ArgumentNullException.ThrowIfNull(faktura);
        if (faktura.NaZlote(faktura.WartoscSprzedazy) is not { } sumy)
        {
            return null;
        }

        var pozycje = faktura.Pozycje.Select(p => (Pozycja: p, Znak: 1m)).Concat((faktura.Korekta?.PozycjePrzed ?? []).Select(p => (Pozycja: p, Znak: -1m)))
            .Select(p => (p.Pozycja.StawkaVat, Stawka: p.Pozycja.StawkaRyczaltu ?? domyslna, Netto: p.Znak * Netto(p.Pozycja, faktura.MetodaLiczenia))).ToList();
        if (pozycje.Any(p => p.Stawka is null))
        {
            return null;
        }

        var kurs = faktura.Waluta == Faktura.WalutaKrajowa ? 1m : faktura.Kurs!.Kurs;
        var wynik = new Dictionary<string, decimal>();
        foreach (var vat in pozycje.GroupBy(p => p.StawkaVat, StringComparer.Ordinal))
        {
            var czesci = vat.GroupBy(p => p.Stawka!, StringComparer.Ordinal)
                .Select(g => (Stawka: g.Key, Waga: g.Sum(p => Math.Abs(p.Netto)), Kwota: decimal.Round(g.Sum(p => p.Netto) * kurs, 2, MidpointRounding.AwayFromZero)))
                .OrderByDescending(c => c.Waga).ThenBy(c => c.Stawka, StringComparer.Ordinal).ToList();
            var reszta = (sumy.FirstOrDefault(s => s.StawkaVat == vat.Key)?.Netto ?? 0m) - czesci.Sum(c => c.Kwota);
            foreach (var (stawka, _, kwota) in czesci)
            {
                wynik[stawka] = wynik.GetValueOrDefault(stawka) + kwota + reszta;
                reszta = 0m;
            }
        }

        return wynik.Where(w => w.Value != 0m).ToDictionary(w => w.Key, w => w.Value);
    }

    /// <summary>Kwota rozłożona w stosunku wag (np. różnica kursowa wg stawek faktury); grosze z zaokrągleń trafiają do największej wagi.</summary>
    public static IReadOnlyDictionary<string, decimal> Proporcjonalnie(decimal kwota, IReadOnlyDictionary<string, decimal> wagi)
    {
        ArgumentNullException.ThrowIfNull(wagi);
        var suma = wagi.Values.Sum(Math.Abs);
        if (suma == 0m)
        {
            return new Dictionary<string, decimal>();
        }

        var czesci = wagi.OrderByDescending(w => Math.Abs(w.Value)).ThenBy(w => w.Key, StringComparer.Ordinal)
            .Select(w => (w.Key, Kwota: decimal.Round(kwota * Math.Abs(w.Value) / suma, 2, MidpointRounding.AwayFromZero))).ToList();
        var reszta = kwota - czesci.Sum(c => c.Kwota);
        return czesci.Select((c, i) => (c.Key, Kwota: i == 0 ? c.Kwota + reszta : c.Kwota)).Where(c => c.Kwota != 0m).ToDictionary(c => c.Key, c => c.Kwota);
    }

    private static decimal Netto(PozycjaFaktury p, MetodaLiczeniaFaktury metoda) =>
        metoda == MetodaLiczeniaFaktury.OdBrutto && Faktura.ProcentStawki(p.StawkaVat) is { } procent ? p.Wartosc * 100m / (100m + procent) : p.Wartosc;
}
