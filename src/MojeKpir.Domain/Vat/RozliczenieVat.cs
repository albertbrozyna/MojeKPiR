using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Vat;

public readonly record struct RozliczenieVatId(Guid Value) : IStronglyTypedId;

[EventContract("vat.settlement_approved", 1)]
public sealed record RozliczenieVatZatwierdzone(Guid TenantId, Guid RozliczenieId, string Okres, int Wersja, decimal DoWplaty, decimal DoZwrotu, decimal DoPrzeniesienia)
    : IDomainEvent;

/// <summary>Termin zwrotu nadwyżki (art. 87 ustawy o VAT) — z danych reguły.</summary>
public sealed record TerminZwrotuVat(string Kod, int Dni, string Jednostka);

/// <summary>Zasady rozliczenia VAT z danych reguł (<c>vat.zasady_rozliczenia</c>): termin, zaokrąglenie i okno późniejszego odliczenia.</summary>
public sealed record ZasadyRozliczeniaVat(
    int DzienTerminu, int MiejscaZaokraglenia, int NastepneOkresyMiesieczne, int NastepneOkresyKwartalne, IReadOnlyList<TerminZwrotuVat> TerminyZwrotu)
{
    public decimal Zaokraglij(decimal kwota) => decimal.Round(kwota, MiejscaZaokraglenia, MidpointRounding.AwayFromZero);

    /// <summary>W ilu następnych okresach wolno odliczyć podatek po okresie powstania prawa (art. 86 ust. 11).</summary>
    public int NastepneOkresy(RodzajOkresu rodzaj) => rodzaj == RodzajOkresu.Miesiac ? NastepneOkresyMiesieczne : NastepneOkresyKwartalne;

    /// <summary>Termin deklaracji i zapłaty: dzień miesiąca następującego po okresie (art. 99 ust. 1–3, art. 103 ust. 1 i 2), bez przesunięcia na dzień roboczy.</summary>
    public DateOnly Termin(OkresPodatkowy okres) => okres.Nastepny().Poczatek.AddDays(DzienTerminu - 1);
}

/// <summary>Metoda kasowa: po ilu dniach od dostawy obowiązek powstaje bez zapłaty, gdy nabywca nie jest podatnikiem VAT czynnym (art. 21 ust. 1 pkt 2).</summary>
public sealed record ZasadyMetodyKasowejVat(int DniBezZaplaty);

public sealed record StawkaRozliczeniaVat(string Stawka, decimal Podstawa, decimal Podatek);

/// <summary>Decyzja podatnika o nadwyżce: ile do zwrotu i w jakim terminie; reszta przechodzi na następny okres (art. 87 ust. 1).</summary>
public sealed record DyspozycjaNadwyzkiVat(decimal DoZwrotu, string? TerminZwrotu);

/// <summary>Podatek naliczony do odliczenia w podziale na pola deklaracji: środki trwałe (P_40, P_41), pozostałe nabycia (P_42, P_43) i korekty podatku odliczonego wcześniej (P_44, P_45).</summary>
public sealed record ZakupyRozliczeniaVat(decimal NettoSrodkiTrwale, decimal VatSrodkiTrwale, decimal NettoPozostale, decimal VatPozostale, decimal KorektaSrodkiTrwale = 0m, decimal KorektaPozostale = 0m);

/// <summary>Kwoty rozliczenia okresu w pełnych złotych (art. 63 § 1 Ordynacji podatkowej).</summary>
public sealed record KwotyRozliczeniaVat(
    IReadOnlyList<StawkaRozliczeniaVat> Stawki, decimal VatNalezny, decimal VatNaliczony, decimal ZPrzeniesienia, decimal DoWplaty, decimal Nadwyzka,
    decimal DoZwrotu, decimal DoPrzeniesienia, string? TerminZwrotu, ZakupyRozliczeniaVat? Zakupy = null)
{
    public bool TakieSame(KwotyRozliczeniaVat inne)
    {
        ArgumentNullException.ThrowIfNull(inne);
        IReadOnlyList<StawkaRozliczeniaVat> puste = [];

        // Wersje zatwierdzone przed wprowadzeniem podziału zakupów go nie mają — sam jego brak nie wymaga korekty.
        var zakupy = Zakupy is null || inne.Zakupy is null || Zakupy == inne.Zakupy;
        return zakupy && this with { Stawki = puste, Zakupy = null } == inne with { Stawki = puste, Zakupy = null } && Stawki.SequenceEqual(inne.Stawki);
    }

    public static Result<KwotyRozliczeniaVat> Oblicz(
        IReadOnlyCollection<ZapisVat> zapisy, decimal zPrzeniesienia, DyspozycjaNadwyzkiVat dyspozycja, ZasadyRozliczeniaVat zasady)
    {
        ArgumentNullException.ThrowIfNull(zapisy);
        ArgumentNullException.ThrowIfNull(dyspozycja);
        ArgumentNullException.ThrowIfNull(zasady);
        if (zPrzeniesienia < 0m || zasady.Zaokraglij(zPrzeniesienia) != zPrzeniesienia)
        {
            return Blad("zPrzeniesienia", "Kwota z poprzedniego okresu to nieujemna kwota w pełnych złotych.");
        }

        var ujete = zapisy.Where(z => z.Status == StatusZapisuVat.Ujety).ToList();
        IReadOnlyList<StawkaRozliczeniaVat> stawki =
        [
            .. ujete.Where(z => z.Rejestr == RejestrVat.Sprzedaz).SelectMany(z => z.Stawki).GroupBy(s => s.Stawka, StringComparer.Ordinal)
                .Select(g => new StawkaRozliczeniaVat(g.Key, zasady.Zaokraglij(g.Sum(s => s.Netto)), zasady.Zaokraglij(g.Sum(s => s.Vat))))
                .OrderBy(s => s.Stawka, StringComparer.Ordinal),
        ];
        var nalezny = stawki.Sum(s => s.Podatek);
        var nabycia = ujete.Where(z => z.Rejestr == RejestrVat.Zakup).SelectMany(z => z.Stawki).ToLookup(s => (s.SrodkiTrwale, s.Korekta));
        var zakupy = new ZakupyRozliczeniaVat(
            zasady.Zaokraglij(nabycia[(true, false)].Sum(s => s.Netto)), zasady.Zaokraglij(nabycia[(true, false)].Sum(s => s.Odliczenie)),
            zasady.Zaokraglij(nabycia[(false, false)].Sum(s => s.Netto)), zasady.Zaokraglij(nabycia[(false, false)].Sum(s => s.Odliczenie)),
            zasady.Zaokraglij(nabycia[(true, true)].Sum(s => s.Odliczenie)), zasady.Zaokraglij(nabycia[(false, true)].Sum(s => s.Odliczenie)));
        var naliczony = zakupy.VatSrodkiTrwale + zakupy.VatPozostale + zakupy.KorektaSrodkiTrwale + zakupy.KorektaPozostale;
        var wynik = nalezny - naliczony - zPrzeniesienia;
        var nadwyzka = Math.Max(-wynik, 0m);
        if (dyspozycja.DoZwrotu < 0m || dyspozycja.DoZwrotu > nadwyzka || zasady.Zaokraglij(dyspozycja.DoZwrotu) != dyspozycja.DoZwrotu)
        {
            return Blad("doZwrotu", $"Do zwrotu można wskazać kwotę w pełnych złotych od 0 do {nadwyzka:0}.");
        }

        if (dyspozycja.DoZwrotu > 0m && zasady.TerminyZwrotu.All(t => t.Kod != dyspozycja.TerminZwrotu))
        {
            return Blad("terminZwrotu", "Wybierz termin zwrotu z listy.");
        }

        return new KwotyRozliczeniaVat(
            stawki, nalezny, naliczony, zPrzeniesienia, Math.Max(wynik, 0m), nadwyzka, dyspozycja.DoZwrotu, nadwyzka - dyspozycja.DoZwrotu,
            dyspozycja.DoZwrotu > 0m ? dyspozycja.TerminZwrotu : null, zakupy);
    }

    private static Error Blad(string pole, string opis) =>
        Error.Validation("vat.rozliczenie_niepoprawne", "Dane rozliczenia VAT są niepoprawne.", new Dictionary<string, string[]> { [pole] = [opis] });
}

/// <summary>
/// Zatwierdzona wersja rozliczenia VAT okresu (ADR-032). Rekord jest tylko dopisywany: korekta to kolejna wersja z uzasadnieniem, obejmująca wszystkie zapisy
/// okresu. Rozliczenie robocze nie jest zapisywane — liczy się na bieżąco z ewidencji.
/// </summary>
public sealed class RozliczenieVat : AggregateRoot<RozliczenieVatId>, ITenantOwned
{
    private RozliczenieVat()
        : base(new RozliczenieVatId(Guid.AllBitsSet))
    {
    }

    private RozliczenieVat(RozliczenieVatId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public DateOnly OkresOd { get; private set; }

    public RodzajOkresu RodzajOkresu { get; private set; }

    public int Wersja { get; private set; }

    public KwotyRozliczeniaVat Kwoty { get; private set; } = null!;

    public decimal DoWplaty { get; private set; }

    public decimal DoPrzeniesienia { get; private set; }

    public string? Uzasadnienie { get; private set; }

    public DateTimeOffset ZatwierdzonoO { get; private set; }

    public OkresPodatkowy Okres => OkresPodatkowy.Dla(OkresOd, RodzajOkresu);

    /// <summary>Zatwierdza kolejną wersję: korekta wymaga uzasadnienia i faktycznej zmiany (nowe zapisy albo inne kwoty).</summary>
    public static Result<RozliczenieVat> Zatwierdz(
        RozliczenieVatId id, TenantId tenantId, OkresPodatkowy okres, RozliczenieVat? poprzedniaWersja, KwotyRozliczeniaVat kwoty, bool noweZapisy, string? uzasadnienie,
        DateTimeOffset teraz)
    {
        ArgumentNullException.ThrowIfNull(kwoty);
        if (poprzedniaWersja is not null)
        {
            if (!noweZapisy && poprzedniaWersja.Kwoty.TakieSame(kwoty))
            {
                return Error.BusinessRule("vat.rozliczenie_bez_zmian", "Rozliczenie jest zatwierdzone i nic się w nim nie zmieniło.");
            }

            if (string.IsNullOrWhiteSpace(uzasadnienie))
            {
                return Error.Validation(
                    "vat.rozliczenie_niepoprawne", "Dane rozliczenia VAT są niepoprawne.", new Dictionary<string, string[]> { ["uzasadnienie"] = ["Korekta wymaga uzasadnienia."] });
            }
        }

        var r = new RozliczenieVat(id)
        {
            TenantId = tenantId, OkresOd = okres.Poczatek, RodzajOkresu = okres.Rodzaj, Wersja = (poprzedniaWersja?.Wersja ?? 0) + 1, Kwoty = kwoty,
            DoWplaty = kwoty.DoWplaty, DoPrzeniesienia = kwoty.DoPrzeniesienia, ZatwierdzonoO = teraz,
            Uzasadnienie = string.IsNullOrWhiteSpace(uzasadnienie) ? null : uzasadnienie.Trim(),
        };
        r.Raise(new RozliczenieVatZatwierdzone(tenantId.Value, id.Value, okres.ToString(), r.Wersja, kwoty.DoWplaty, kwoty.DoZwrotu, kwoty.DoPrzeniesienia));
        return r;
    }
}
