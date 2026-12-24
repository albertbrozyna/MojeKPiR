using MojeKpir.Application.KursyWalut;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Rozrachunki;

namespace MojeKpir.Application.Rozrachunki;

public static class PlatnosciRuleKeys
{
    public static readonly RuleKey<decimal> LimitGotowki = new("platnosci.limit_gotowki");
    public static readonly RuleKey<DateOnly> WykazKosztDo = new("platnosci.wykaz_koszt_do");
}

internal sealed class PlatnosciRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(PlatnosciRuleKeys.LimitGotowki.Name, typeof(decimal), "Wartość transakcji między przedsiębiorcami, powyżej której płaci się przez rachunek", "PLN"),
        new(PlatnosciRuleKeys.WykazKosztDo.Name, typeof(DateOnly), "Ostatni dzień wystawienia faktury, której zapłata na rachunek spoza wykazu podatników VAT nie jest kosztem", "data"),
    ];
}

/// <summary>Ostrzeżenie przy płatności; kolejne (także z pluginu) dochodzą rejestracją w DI. Nie blokuje zapisu.</summary>
public interface IOstrzezeniePlatnosci
{
    /// <summary>Teksty w języku użytkownika.</summary>
    Task<IReadOnlyList<string>> OstrzezeniaAsync(Platnosc p, IReadOnlyCollection<Rozrachunek> rozrachunki, CancellationToken ct);
}

/// <summary>Ostrzeżenia ze wszystkich źródeł.</summary>
public sealed class OstrzezeniaPlatnosci(IEnumerable<IOstrzezeniePlatnosci> zrodla)
{
    public async Task<IReadOnlyList<string>> WszystkieAsync(Platnosc p, IReadOnlyCollection<Rozrachunek> rozrachunki, CancellationToken ct)
    {
        var wynik = new List<string>();
        foreach (var z in zrodla)
        {
            wynik.AddRange(await z.OstrzezeniaAsync(p, rozrachunki, ct).ConfigureAwait(false));
        }

        return wynik;
    }
}

/// <summary>Wartość transakcji do porównania z limitem: kwota dokumentu w złotych (po kursie sprzed dnia dokumentu); bez kursu 0.</summary>
public sealed class WartoscTransakcji(IExchangeRateProvider kursy)
{
    public async Task<decimal> WZlotychAsync(Rozrachunek r, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(r);
        return r.Waluta == Faktura.WalutaKrajowa ? r.Kwota
            : await kursy.OstatniPrzedDniemAsync(r.Waluta, r.DataDokumentu, null, ct).ConfigureAwait(false) is { IsSuccess: true } k ? r.Kwota * k.Value.Kurs : 0m;
    }
}

/// <summary>
/// Ostrzega o zapłacie poza rachunkiem płatniczym przy transakcji z przedsiębiorcą powyżej limitu (art. 19 Prawa przedsiębiorców); takiej części wydatku nie zalicza się do kosztów
/// (art. 22p ustawy o PIT). Za wartość transakcji program przyjmuje kwotę dokumentu — czy kilka dokumentów to jedna transakcja, ocenia człowiek, dlatego to ostrzeżenie, a nie blokada.
/// </summary>
public sealed class LimitGotowki(IRuleSetResolver reguly, WartoscTransakcji wartosc, IEnumerable<FormaPlatnosci> formy, ITranslator translator) : IOstrzezeniePlatnosci
{
    public const string Koszt = "platnosc.ostrzezenie.gotowka_koszt";
    public const string Przyjecie = "platnosc.ostrzezenie.gotowka_przyjecie";

    public async Task<IReadOnlyList<string>> OstrzezeniaAsync(Platnosc p, IReadOnlyCollection<Rozrachunek> rozrachunki, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(rozrachunki);
        if (p.Anulowana || !formy.Any(f => f.Kod == p.Forma && f.PozaRachunkiem)
            || (await reguly.ForAsync(p.Data, ct).ConfigureAwait(false)).Get(PlatnosciRuleKeys.LimitGotowki) is not { IsSuccess: true } limit)
        {
            return [];
        }

        var wynik = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in rozrachunki.Where(r => r.KontrahentNip is not null && r.Splaca(p.Kierunek) && p.Alokacje.Any(a => a.RozrachunekId == r.Id)))
        {
            if (await wartosc.WZlotychAsync(r, ct).ConfigureAwait(false) > limit.Value)
            {
                wynik.Add(r.Rodzaj == RodzajRozrachunku.Zobowiazanie ? Koszt : Przyjecie);
            }
        }

        return [.. wynik.Select(k => translator.T(k))];
    }
}
