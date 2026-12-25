using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Dokumenty;

/// <summary>Udział pozycji w kwotach faktury; kwoty w złotych, <c>null</c> — faktura w walucie bez kursu. Korekta daje wiersze ze znakiem.</summary>
public sealed record SprzedazPozycji(string? Nazwa, string? Jednostka, string StawkaVat, Guid? PozycjaKataloguId, decimal Ilosc, decimal? Netto, decimal? Vat);

/// <summary>
/// Podział kwot faktury na jej pozycje. Suma podziału jest zawsze równa podsumowaniu dokumentu (grosze z zaokrągleń trafiają do największej pozycji).
/// Zaliczka i faktura końcowa obejmują tylko część zamówienia, więc ich kwota dzieli się proporcjonalnie do wartości pozycji, a ilość liczy dopiero faktura końcowa.
/// </summary>
public static class PodzialSprzedazy
{
    private sealed record Udzial(PozycjaFaktury Pozycja, decimal Waga, decimal Ilosc);

    public static IReadOnlyList<SprzedazPozycji> Podziel(Faktura faktura)
    {
        ArgumentNullException.ThrowIfNull(faktura);
        var zamowienie = faktura.Zamowienie is not null;
        var bezIlosci = faktura.Rodzaj == RodzajFaktury.Zaliczkowa;
        var udzialy = faktura.Pozycje.Select(p => new Udzial(p, p.Wartosc, bezIlosci ? 0m : p.Ilosc))
            .Concat((faktura.Korekta?.PozycjePrzed ?? []).Select(p => new Udzial(p, zamowienie ? 0m : -p.Wartosc, bezIlosci ? 0m : -p.Ilosc)))
            .ToList();
        var sumy = faktura.PodsumowaniePln?.ToDictionary(s => s.StawkaVat, StringComparer.Ordinal);
        var kurs = faktura.Waluta == Faktura.WalutaKrajowa ? 1m : faktura.Kurs?.Kurs ?? 0m;
        var wynik = new List<SprzedazPozycji>(udzialy.Count);
        foreach (var grupa in udzialy.GroupBy(u => u.Pozycja.StawkaVat, StringComparer.Ordinal))
        {
            var lista = grupa.ToList();
            if (sumy is null)
            {
                wynik.AddRange(lista.Select(u => Wiersz(u, null, null)));
                continue;
            }

            sumy.Remove(grupa.Key, out var suma);
            var stopa = (Faktura.ProcentStawki(grupa.Key) ?? 0m) / 100m;
            var brutto = faktura.MetodaLiczenia == MetodaLiczeniaFaktury.OdBrutto;
            var netto = Rozdziel(suma?.Netto ?? 0m, lista, zamowienie ? null : kurs * (brutto ? 1m / (1m + stopa) : 1m));
            var vat = Rozdziel(suma?.Vat ?? 0m, lista, zamowienie ? null : kurs * (brutto ? stopa / (1m + stopa) : stopa));
            wynik.AddRange(lista.Select((u, i) => Wiersz(u, netto[i], vat[i])));
        }

        // Stawka bez pozycji (np. korekta zaliczki, która usunęła ostatnią pozycję) — kwota nie może zniknąć z sumy.
        wynik.AddRange((sumy?.Values ?? Enumerable.Empty<SumaStawki>()).Where(s => s.Netto != 0m || s.Vat != 0m)
            .Select(s => new SprzedazPozycji(null, null, s.StawkaVat, null, 0m, s.Netto, s.Vat)));
        return wynik;
    }

    /// <summary>Dzieli kwotę: wg stałego mnożnika wartości pozycji albo — gdy <paramref name="mnoznik"/> jest pusty — proporcjonalnie do wag.</summary>
    private static decimal[] Rozdziel(decimal kwota, List<Udzial> udzialy, decimal? mnoznik)
    {
        var suma = udzialy.Sum(u => u.Waga);
        var m = mnoznik ?? (suma == 0m ? 0m : kwota / suma);
        var czesci = udzialy.Select(u => decimal.Round(u.Waga * m, 2, MidpointRounding.AwayFromZero)).ToArray();
        var najwieksza = 0;
        for (var i = 1; i < udzialy.Count; i++)
        {
            if (Math.Abs(udzialy[i].Waga) > Math.Abs(udzialy[najwieksza].Waga))
            {
                najwieksza = i;
            }
        }

        czesci[najwieksza] += kwota - czesci.Sum();
        return czesci;
    }

    private static SprzedazPozycji Wiersz(Udzial u, decimal? netto, decimal? vat) =>
        new(u.Pozycja.Nazwa, u.Pozycja.Jednostka, u.Pozycja.StawkaVat, u.Pozycja.PozycjaKataloguId, u.Ilosc, netto, vat);
}
