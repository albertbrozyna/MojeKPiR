using MojeKpir.Domain.SrodkiTrwale;

namespace MojeKpir.Domain.Symulacje;

/// <summary>
/// Planowany zakup. <paramref name="LimitWartosci"/> — kwota z art. 23 ust. 1 pkt 4 ustawy o PIT, do której wartość samochodu osobowego jest kosztem; <c>null</c> — bez limitu.
/// </summary>
public sealed record PrzedmiotZakupu(DateOnly Data, decimal Netto, decimal StawkaVatProc, decimal OdliczenieVatProc, decimal? LimitWartosci = null)
{
    /// <summary>Cena nabycia: netto i VAT, którego nie można odliczyć (art. 22g ust. 3 i art. 23 ust. 5a ustawy o PIT).</summary>
    public decimal Wartosc => ZNieodliczonymVat(Netto);

    public decimal Vat(decimal netto) => Kwoty.Grosze(netto * StawkaVatProc / 100m);

    public decimal VatDoOdliczenia(decimal netto) => Kwoty.Grosze(Vat(netto) * OdliczenieVatProc / 100m);

    public decimal ZNieodliczonymVat(decimal netto) => netto + Vat(netto) - VatDoOdliczenia(netto);
}

/// <summary>Kredyt: wkład własny z pieniędzy firmy (kwota brutto), prowizja płatna przy uruchomieniu, równe raty na koniec miesiąca.</summary>
public sealed record WarunkiKredytu(decimal WkladWlasny, decimal Prowizja, decimal OprocentowanieProc, int Raty);

/// <summary>Leasing: wpłata początkowa i wykup jako procent ceny netto, równe raty miesięczne.</summary>
public sealed record WarunkiLeasingu(decimal WplataProc, decimal WykupProc, decimal OprocentowanieProc, int Raty);

public sealed record WarunkiFinansowania(WarunkiKredytu? Kredyt = null, WarunkiLeasingu? Leasing = null);

/// <summary>Ruch w miesiącu: pieniądze wychodzące (brutto), VAT do odliczenia i koszt podatkowy poza amortyzacją.</summary>
public sealed record PrzeplywZakupu(MiesiacAmortyzacji Miesiac, decimal Zaplata, decimal VatOdliczony, decimal Koszt);

/// <summary>Składnik amortyzowany u kupującego. <paramref name="PorownajMetody"/> — czy liczyć każdą dostępną metodę, czy tylko pierwszą (wykup z leasingu).</summary>
public sealed record SkladnikAmortyzowany(DateOnly Data, decimal Wartosc, bool PorownajMetody = true);

/// <summary>Sposób finansowania (rejestr, OCP): nowy sposób to nowa klasa.</summary>
public interface ISposobFinansowania
{
    string Kod { get; }

    int Kolejnosc { get; }

    /// <summary>Opłaty za używanie są kosztem tylko przy umowie nie krótszej niż część normatywnego okresu amortyzacji (art. 23b ust. 1 pkt 1 ustawy o PIT).</summary>
    bool MinimalnyOkres { get; }

    /// <summary>Liczba rat; <c>null</c>, gdy nie podano warunków tego finansowania.</summary>
    int? Raty(WarunkiFinansowania warunki);

    SkladnikAmortyzowany? Amortyzacja(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki);

    IReadOnlyList<PrzeplywZakupu> Przeplywy(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki);
}

/// <summary>Zapłata z pieniędzy firmy w miesiącu zakupu.</summary>
public sealed class ZakupZaGotowke : ISposobFinansowania
{
    public string Kod => "gotowka";

    public int Kolejnosc => 10;

    public bool MinimalnyOkres => false;

    public int? Raty(WarunkiFinansowania warunki) => 0;

    public SkladnikAmortyzowany? Amortyzacja(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        return new SkladnikAmortyzowany(przedmiot.Data, przedmiot.Wartosc);
    }

    public IReadOnlyList<PrzeplywZakupu> Przeplywy(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        return [new(MiesiacAmortyzacji.Z(przedmiot.Data), przedmiot.Netto + przedmiot.Vat(przedmiot.Netto), przedmiot.VatDoOdliczenia(przedmiot.Netto), 0m)];
    }
}

/// <summary>
/// Kredyt na cenę brutto pomniejszoną o wkład własny. Kosztem są zapłacone odsetki (art. 23 ust. 1 pkt 32 ustawy o PIT), a nie raty kapitału; prowizja sprzed oddania do używania
/// zwiększa wartość początkową (art. 22g ust. 3).
/// </summary>
public sealed class ZakupNaKredyt : ISposobFinansowania
{
    public string Kod => "kredyt";

    public int Kolejnosc => 20;

    public bool MinimalnyOkres => false;

    public int? Raty(WarunkiFinansowania warunki) => warunki?.Kredyt?.Raty;

    public SkladnikAmortyzowany? Amortyzacja(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        ArgumentNullException.ThrowIfNull(warunki);
        return new SkladnikAmortyzowany(przedmiot.Data, przedmiot.Wartosc + warunki.Kredyt!.Prowizja);
    }

    public IReadOnlyList<PrzeplywZakupu> Przeplywy(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        ArgumentNullException.ThrowIfNull(warunki);
        var k = warunki.Kredyt!;
        var start = MiesiacAmortyzacji.Z(przedmiot.Data);
        var brutto = przedmiot.Netto + przedmiot.Vat(przedmiot.Netto);
        return
        [
            new(start, k.WkladWlasny + k.Prowizja, przedmiot.VatDoOdliczenia(przedmiot.Netto), 0m),
            .. Kwoty.Harmonogram(brutto - k.WkladWlasny, 0m, k.OprocentowanieProc, k.Raty).Select((r, i) => new PrzeplywZakupu(Kwoty.Przesun(start, i + 1), r.Kapital + r.Odsetki, 0m, r.Odsetki)),
        ];
    }
}

/// <summary>
/// Leasing operacyjny (art. 23b ustawy o PIT): kosztem są opłaty z nieodliczonym VAT; przy samochodzie osobowym część spłacająca jego wartość podlega limitowi (art. 23 ust. 1 pkt 47a
/// i ust. 5c). Przedmiot amortyzuje leasingodawca, a kupujący dopiero to, co zapłaci za wykup.
/// </summary>
public sealed class LeasingOperacyjny : ISposobFinansowania
{
    public string Kod => "leasing_operacyjny";

    public int Kolejnosc => 30;

    public bool MinimalnyOkres => true;

    public int? Raty(WarunkiFinansowania warunki) => warunki?.Leasing?.Raty;

    public SkladnikAmortyzowany? Amortyzacja(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        ArgumentNullException.ThrowIfNull(warunki);
        var wykup = Kwoty.Procent(przedmiot.Netto, warunki.Leasing!.WykupProc);
        return wykup == 0m ? null : new SkladnikAmortyzowany(przedmiot.Data.AddMonths(warunki.Leasing.Raty), przedmiot.ZNieodliczonymVat(wykup), PorownajMetody: false);
    }

    public IReadOnlyList<PrzeplywZakupu> Przeplywy(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        ArgumentNullException.ThrowIfNull(warunki);
        var l = warunki.Leasing!;
        var start = MiesiacAmortyzacji.Z(przedmiot.Data);
        var wplata = Kwoty.Procent(przedmiot.Netto, l.WplataProc);
        var wykup = Kwoty.Procent(przedmiot.Netto, l.WykupProc);
        var splacono = 0m;
        return
        [
            Oplata(start, wplata, 0m),
            .. Kwoty.Harmonogram(przedmiot.Netto - wplata, wykup, l.OprocentowanieProc, l.Raty).Select((r, i) => Oplata(Kwoty.Przesun(start, i + 1), r.Kapital, r.Odsetki)),
            new(Kwoty.Przesun(start, l.Raty), wykup + przedmiot.Vat(wykup), przedmiot.VatDoOdliczenia(wykup), 0m),
        ];

        PrzeplywZakupu Oplata(MiesiacAmortyzacji m, decimal kapital, decimal odsetki)
        {
            var splata = przedmiot.ZNieodliczonymVat(kapital);
            var koszt = LimitKosztu.Koszt(splata, splacono, przedmiot.Wartosc, przedmiot.LimitWartosci);
            splacono += splata;
            return new(
                m, kapital + przedmiot.Vat(kapital) + odsetki + przedmiot.Vat(odsetki), przedmiot.VatDoOdliczenia(kapital) + przedmiot.VatDoOdliczenia(odsetki),
                koszt + przedmiot.ZNieodliczonymVat(odsetki));
        }
    }
}

/// <summary>
/// Leasing finansowy (art. 23f ustawy o PIT): amortyzuje kupujący, kosztem z rat jest tylko część odsetkowa. W VAT to dostawa towaru (art. 7 ust. 1 pkt 2 i ust. 9 ustawy o VAT),
/// więc podatek od wszystkich opłat płaci się przy odbiorze.
/// </summary>
public sealed class LeasingFinansowy : ISposobFinansowania
{
    public string Kod => "leasing_finansowy";

    public int Kolejnosc => 40;

    public bool MinimalnyOkres => false;

    public int? Raty(WarunkiFinansowania warunki) => warunki?.Leasing?.Raty;

    public SkladnikAmortyzowany? Amortyzacja(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        ArgumentNullException.ThrowIfNull(warunki);
        var oplaty = przedmiot.Netto + Harmonogram(przedmiot, warunki.Leasing!).Sum(r => r.Odsetki);
        return new SkladnikAmortyzowany(przedmiot.Data, przedmiot.Netto + przedmiot.Vat(oplaty) - przedmiot.VatDoOdliczenia(oplaty));
    }

    public IReadOnlyList<PrzeplywZakupu> Przeplywy(PrzedmiotZakupu przedmiot, WarunkiFinansowania warunki)
    {
        ArgumentNullException.ThrowIfNull(przedmiot);
        ArgumentNullException.ThrowIfNull(warunki);
        var l = warunki.Leasing!;
        var start = MiesiacAmortyzacji.Z(przedmiot.Data);
        var raty = Harmonogram(przedmiot, l);
        var oplaty = przedmiot.Netto + raty.Sum(r => r.Odsetki);
        return
        [
            new(start, Kwoty.Procent(przedmiot.Netto, l.WplataProc) + przedmiot.Vat(oplaty), przedmiot.VatDoOdliczenia(oplaty), 0m),
            .. raty.Select((r, i) => new PrzeplywZakupu(Kwoty.Przesun(start, i + 1), r.Kapital + r.Odsetki, 0m, r.Odsetki)),
            new(Kwoty.Przesun(start, l.Raty), Kwoty.Procent(przedmiot.Netto, l.WykupProc), 0m, 0m),
        ];
    }

    private static IReadOnlyList<RataZakupu> Harmonogram(PrzedmiotZakupu p, WarunkiLeasingu l) =>
        Kwoty.Harmonogram(p.Netto - Kwoty.Procent(p.Netto, l.WplataProc), Kwoty.Procent(p.Netto, l.WykupProc), l.OprocentowanieProc, l.Raty);
}

public readonly record struct RataZakupu(decimal Kapital, decimal Odsetki);

internal static class Kwoty
{
    public static decimal Grosze(decimal kwota) => decimal.Round(kwota, 2, MidpointRounding.AwayFromZero);

    public static decimal Procent(decimal kwota, decimal procent) => Grosze(kwota * procent / 100m);

    public static MiesiacAmortyzacji Przesun(MiesiacAmortyzacji m, int miesiecy)
    {
        var indeks = m.Indeks + miesiecy;
        return new MiesiacAmortyzacji(indeks / 12, (indeks % 12) + 1);
    }

    /// <summary>Równe raty od <paramref name="kapital"/> do <paramref name="pozostaje"/> (wykup); różnicę z zaokrągleń wyrównuje ostatnia rata.</summary>
    public static IReadOnlyList<RataZakupu> Harmonogram(decimal kapital, decimal pozostaje, decimal oprocentowanieProc, int raty)
    {
        var stopa = oprocentowanieProc / 1200m;
        var wzrost = 1m;
        for (var i = 0; i < raty; i++)
        {
            wzrost *= 1m + stopa;
        }

        var rata = Grosze(stopa == 0m ? (kapital - pozostaje) / raty : (kapital - (pozostaje / wzrost)) * stopa / (1m - (1m / wzrost)));
        var wynik = new List<RataZakupu>(raty);
        var saldo = kapital;
        for (var i = 1; i <= raty; i++)
        {
            var odsetki = Grosze(saldo * stopa);
            var splata = i == raty ? saldo - pozostaje : Math.Min(rata - odsetki, saldo - pozostaje);
            wynik.Add(new RataZakupu(splata, odsetki));
            saldo -= splata;
        }

        return wynik;
    }
}
