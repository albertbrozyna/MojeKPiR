using MojeKpir.Domain.Pit;
using MojeKpir.Domain.SharedKernel.Events;
using MojeKpir.Domain.SharedKernel.Okresy;
using MojeKpir.Domain.SharedKernel.Primitives;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Domain.Ryczalt;

/// <summary>Kwoty narastająco od początku roku; <paramref name="Przychody"/> wg kodów stawek.</summary>
public sealed record DaneRyczaltu(IReadOnlyDictionary<string, decimal> Przychody, decimal Straty, decimal SkladkiSpoleczne, decimal ZdrowotnaZaplacona, decimal Odliczenia);

/// <summary>Przychód jednej stopy procentowej z przypadającą na niego częścią odliczeń.</summary>
public sealed record PozycjaRyczaltu(decimal Stopa, decimal Przychod, decimal Odliczenia, decimal Podstawa, decimal Podatek);

/// <summary>Obliczenie ryczałtu; odliczenia pokazane w wysokości wykorzystanej. Przychód przy stawce z ujemną sumą nie tworzy podstawy.</summary>
public sealed record KwotyRyczaltu(
    decimal Przychod, decimal Straty, decimal SkladkiSpoleczne, decimal Zdrowotna, decimal Odliczenia, decimal Podstawa, decimal Podatek, IReadOnlyList<PozycjaRyczaltu> Pozycje)
{
    public static KwotyRyczaltu Oblicz(DaneRyczaltu dane, RyczaltPit zasady)
    {
        ArgumentNullException.ThrowIfNull(dane);
        ArgumentNullException.ThrowIfNull(zasady);
        var wgStop = StopyRyczaltu.Rozbij(zasady.Stawki, dane.Przychody).Where(p => p.Value != 0m).ToList();
        var ogolem = wgStop.Sum(p => Math.Max(p.Value, 0m));
        var pozostalo = ogolem;

        decimal Odlicz(decimal kwota)
        {
            var odliczone = Math.Clamp(kwota, 0m, pozostalo);
            pozostalo -= odliczone;
            return odliczone;
        }

        var straty = Odlicz(dane.Straty);
        var spoleczne = Odlicz(dane.SkladkiSpoleczne);
        var inne = Odlicz(dane.Odliczenia);
        var zdrowotna = Odlicz(decimal.Round(dane.ZdrowotnaZaplacona * zasady.OdliczanaCzescZdrowotnejProc / 100m, 2, MidpointRounding.AwayFromZero));

        // Odliczenia dzielą się między stawki w stosunku przychodów (art. 11 ust. 3); grosze z zaokrągleń trafiają tam, gdzie mieszczą się w przychodzie.
        var razem = ogolem - pozostalo;
        var czesci = wgStop.Select(p => ogolem == 0m ? 0m : decimal.Round(razem * Math.Max(p.Value, 0m) / ogolem, 2, MidpointRounding.AwayFromZero)).ToArray();
        var reszta = razem - czesci.Sum();
        foreach (var i in Enumerable.Range(0, czesci.Length).OrderByDescending(i => wgStop[i].Value))
        {
            var zmiana = Math.Clamp(reszta, -czesci[i], Math.Max(wgStop[i].Value, 0m) - czesci[i]);
            czesci[i] += zmiana;
            reszta -= zmiana;
        }

        // Podstawę i podatek zaokrągla się do pełnych złotych (art. 63 § 1 Ordynacji podatkowej).
        var pozycje = wgStop.Select((p, i) =>
        {
            var podstawa = Zlote(Math.Max(p.Value, 0m) - czesci[i]);
            return new PozycjaRyczaltu(p.Key, p.Value, czesci[i], podstawa, podstawa * p.Key / 100m);
        }).ToList();
        return new(dane.Przychody.Values.Sum(), straty, spoleczne, zdrowotna, inne, pozycje.Sum(p => p.Podstawa), Zlote(pozycje.Sum(p => p.Podatek)), pozycje);
    }

    public bool Equals(KwotyRyczaltu? other) =>
        other is not null && (Przychod, Straty, SkladkiSpoleczne, Zdrowotna, Odliczenia, Podstawa, Podatek)
            == (other.Przychod, other.Straty, other.SkladkiSpoleczne, other.Zdrowotna, other.Odliczenia, other.Podstawa, other.Podatek) && Pozycje.SequenceEqual(other.Pozycje);

    public override int GetHashCode() => HashCode.Combine(Przychod, Podstawa, Podatek, Pozycje.Count);

    private static decimal Zlote(decimal kwota) => decimal.Round(kwota, 0, MidpointRounding.AwayFromZero);
}

public readonly record struct RyczaltOkresuId(Guid Value) : IStronglyTypedId;

[EventContract("ryczalt.period_tax_approved", 1)]
public sealed record RyczaltOkresuZatwierdzony(Guid TenantId, Guid RyczaltId, string Okres, int Wersja, decimal Kwota) : IDomainEvent;

/// <summary>Zatwierdzona wersja ryczałtu za miesiąc albo kwartał. Rekord jest tylko dopisywany: korekta to kolejna wersja z uzasadnieniem.</summary>
public sealed class RyczaltOkresu : AggregateRoot<RyczaltOkresuId>, ITenantOwned
{
    public const int MaksymalnaDlugoscUzasadnienia = 300;

    private RyczaltOkresu()
        : base(new RyczaltOkresuId(Guid.AllBitsSet))
    {
    }

    private RyczaltOkresu(RyczaltOkresuId id)
        : base(id)
    {
    }

    public TenantId TenantId { get; private set; }

    public string Okres { get; private set; } = string.Empty;

    public int Rok { get; private set; }

    public DateOnly KoniecOkresu { get; private set; }

    public int Wersja { get; private set; }

    public KwotyRyczaltu Kwoty { get; private set; } = null!;

    public decimal Poprzednie { get; private set; }

    public decimal Kwota { get; private set; }

    public string? Uzasadnienie { get; private set; }

    public DateTimeOffset ZatwierdzonoO { get; private set; }

    /// <summary>Podatek od początku roku pomniejszony o należny za wcześniejsze okresy; nigdy ujemny.</summary>
    public static decimal DoZaplaty(KwotyRyczaltu kwoty, decimal poprzednie)
    {
        ArgumentNullException.ThrowIfNull(kwoty);
        return Math.Max(kwoty.Podatek - poprzednie, 0m);
    }

    public bool Zgodny(KwotyRyczaltu kwoty, decimal poprzednie) => Kwoty.Equals(kwoty) && Poprzednie == poprzednie;

    public static Result<RyczaltOkresu> Zatwierdz(
        RyczaltOkresuId id, TenantId tenantId, OkresPodatkowy okres, RyczaltOkresu? ostatni, KwotyRyczaltu kwoty, decimal poprzednie, string? uzasadnienie, DateTimeOffset teraz)
    {
        if (ostatni is not null)
        {
            if (ostatni.Zgodny(kwoty, poprzednie))
            {
                return Error.BusinessRule("ryczalt.bez_zmian", "Ryczałt za ten okres jest zatwierdzony i nic się w nim nie zmieniło.");
            }

            if (string.IsNullOrWhiteSpace(uzasadnienie))
            {
                return Error.Validation(
                    "ryczalt.okres_niepoprawny", "Dane rozliczenia są niepoprawne.", new Dictionary<string, string[]> { ["uzasadnienie"] = ["Korekta wymaga uzasadnienia."] });
            }
        }

        var r = new RyczaltOkresu(id)
        {
            TenantId = tenantId, Okres = okres.ToString(), Rok = okres.Rok, KoniecOkresu = okres.Koniec, Wersja = (ostatni?.Wersja ?? 0) + 1, Kwoty = kwoty, Poprzednie = poprzednie,
            Kwota = DoZaplaty(kwoty, poprzednie), ZatwierdzonoO = teraz, Uzasadnienie = string.IsNullOrWhiteSpace(uzasadnienie) ? null : uzasadnienie.Trim(),
        };
        r.Raise(new RyczaltOkresuZatwierdzony(tenantId.Value, id.Value, r.Okres, r.Wersja, r.Kwota));
        return r;
    }
}
