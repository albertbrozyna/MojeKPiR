using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Domain.Symulacje;

/// <summary>Zakup w jednym roku: pieniądze, VAT, koszt i o ile niższe są przez ten koszt podatek i składka zdrowotna.</summary>
public sealed record RokZakupu(int Rok, decimal Zaplata, decimal VatOdliczony, decimal Koszt, decimal MniejPodatku, decimal MniejZdrowotnej, bool Strata);

/// <summary>Wynik wariantu w horyzoncie; <see cref="KosztPozniej"/> to odpisy po jego końcu, których oszczędności wynik nie obejmuje.</summary>
public sealed record WynikZakupu(IReadOnlyList<RokZakupu> Lata, decimal KosztPozniej)
{
    public decimal Zaplata => Lata.Sum(r => r.Zaplata);

    public decimal VatOdliczony => Lata.Sum(r => r.VatOdliczony);

    public decimal Koszt => Lata.Sum(r => r.Koszt);

    public decimal MniejPodatku => Lata.Sum(r => r.MniejPodatku);

    public decimal MniejZdrowotnej => Lata.Sum(r => r.MniejZdrowotnej);

    /// <summary>Ile zakup kosztuje firmę po odliczeniu VAT oraz niższym podatku i składce.</summary>
    public decimal KosztPoPodatkach => Zaplata - VatOdliczony - MniejPodatku - MniejZdrowotnej;
}

/// <summary>
/// „Co jeśli”: w każdym roku porównuje rozliczenie bez zakupu i z zakupem, tym samym rachunkiem co symulator form (<see cref="IFormaSymulacjiPit"/>). Dochód i zasady przyjmuje takie same
/// w każdym roku. Strata jednego roku nie obniża wyniku następnych.
/// </summary>
public static class SymulacjaZakupu
{
    public static WynikZakupu Oblicz(
        PrzedmiotZakupu przedmiot, IReadOnlyList<PrzeplywZakupu> przeplywy, IReadOnlyList<PozycjaPlanuAmortyzacji> plan, decimal wartoscAmortyzowana, int lata, IFormaSymulacjiPit forma,
        DaneSymulacjiPit dane, ZasadySymulacjiPit zasady)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        ArgumentNullException.ThrowIfNull(przeplywy);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(forma);
        ArgumentNullException.ThrowIfNull(dane);

        var odpisy = plan.GroupBy(p => p.Rok).ToDictionary(g => g.Key, g => g.Sum(p => LimitKosztu.Koszt(p.Kwota, p.Umorzenie - p.Kwota, wartoscAmortyzowana, przedmiot.LimitWartosci)));
        var bez = forma.OdPrzychodu ? null : forma.Oblicz(dane, zasady);
        var ostatni = przedmiot.Data.Year + lata - 1;
        var wynik = new List<RokZakupu>(lata);
        for (var rok = przedmiot.Data.Year; rok <= ostatni; rok++)
        {
            var ruchy = przeplywy.Where(p => p.Miesiac.Rok == rok).ToList();
            var koszt = ruchy.Sum(r => r.Koszt) + odpisy.GetValueOrDefault(rok);
            decimal podatek = 0m, zdrowotna = 0m;
            if (bez is not null && koszt > 0m)
            {
                var z = forma.Oblicz(dane with { Koszty = dane.Koszty + koszt }, zasady);
                (podatek, zdrowotna) = (bez.Podatek - z.Podatek, bez.SkladkaZdrowotna - z.SkladkaZdrowotna);
            }

            wynik.Add(new RokZakupu(
                rok, ruchy.Sum(r => r.Zaplata), ruchy.Sum(r => r.VatOdliczony), koszt, podatek, zdrowotna,
                bez is not null && koszt > 0m && dane.Przychod - dane.Koszty - dane.Fundusze - dane.SkladkiSpoleczne - koszt < 0m));
        }

        return new WynikZakupu(wynik, przeplywy.Where(p => p.Miesiac.Rok > ostatni).Sum(p => p.Koszt) + odpisy.Where(o => o.Key > ostatni).Sum(o => o.Value));
    }
}
