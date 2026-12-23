using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.KursyWalut;
using MojeKpir.Application.Reguly;
using MojeKpir.Domain.Kalendarz;
using MojeKpir.Domain.Reguly;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.SharedKernel.Results;

namespace MojeKpir.Application.Rozrachunki;

/// <summary>Próg rekompensaty: kwota w euro dla należności powyżej (albo od) podanej wartości w złotych.</summary>
public sealed record ProgRekompensaty(decimal Euro, decimal Powyzej, bool Wlacznie);

public static class WindykacjaRuleKeys
{
    public static readonly RuleKey<decimal> OdsetkiUstawowe = new("windykacja.odsetki_ustawowe");
    public static readonly RuleKey<decimal> OdsetkiHandlowe = new("windykacja.odsetki_handlowe");
    public static readonly RuleKey<decimal> OdsetkiHandloweLeczniczy = new("windykacja.odsetki_handlowe_leczniczy");
    public static readonly RuleKey<IReadOnlyList<ProgRekompensaty>> Rekompensata = new("windykacja.rekompensata");
}

internal sealed class WindykacjaRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
    [
        new(WindykacjaRuleKeys.OdsetkiUstawowe.Name, typeof(decimal), "Odsetki ustawowe za opóźnienie (art. 481 k.c.)", "% rocznie"),
        new(WindykacjaRuleKeys.OdsetkiHandlowe.Name, typeof(decimal), "Odsetki ustawowe za opóźnienie w transakcjach handlowych", "% rocznie"),
        new(WindykacjaRuleKeys.OdsetkiHandloweLeczniczy.Name, typeof(decimal), "Odsetki w transakcjach handlowych — dłużnik publiczny leczniczy", "% rocznie"),
        new(WindykacjaRuleKeys.Rekompensata.Name, typeof(IReadOnlyList<ProgRekompensaty>), "Rekompensata za koszty odzyskiwania należności", "EUR"),
    ];
}

/// <summary>Rodzaj odsetek (nazwa z tłumaczenia <c>windykacja.odsetki.&lt;kod&gt;</c>); kolejny, np. umowne z pluginu, dochodzi rejestracją w DI. Rekompensata należy się tylko w transakcjach handlowych.</summary>
public sealed record RodzajOdsetek(string Kod, RuleKey<decimal> Stopa, bool ZRekompensata, int Kolejnosc)
{
    public const string Brak = "brak";
    public const string Handlowe = "handlowe";
    public const string Ustawowe = "ustawowe";
}

/// <summary>Liczy odsetki i rekompensatę dla należności po terminie; okres ujęty w wystawionej nocie nie wchodzi drugi raz.</summary>
public sealed class NaliczanieWindykacji(IRozrachunkiRepository rozrachunki, IRuleSetResolver reguly, IRuleStore magazyn, IExchangeRateProvider kursy, DniWolneKatalog dniWolne)
{
    public async Task<Result<IReadOnlyList<PozycjaPisma>>> PozycjeAsync(
        IReadOnlyList<Rozrachunek> naleznosci, IReadOnlyCollection<PismoWindykacyjne> noty, RodzajOdsetek? rodzaj, bool rekompensata, DateOnly dzien, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(naleznosci);
        var wynik = new List<PozycjaPisma>();
        foreach (var r in naleznosci)
        {
            var termin = r.Termin!.Value;
            var pozycja = new PozycjaPisma(r.Id.Value, r.Numer, r.DataDokumentu, termin, r.Kwota, r.Saldo, [], null);
            if (rodzaj is null || r.Zrodlo == ZrodloRozrachunku.Nota)
            {
                wynik.Add(pozycja);
                continue;
            }

            // Termin w sobotę albo święto upływa w następnym dniu roboczym (art. 115 k.c.).
            var pierwszy = DzienRoboczy.Przesun(termin, PrzesuniecieNaDzienRoboczy.Nastepny, dniWolne.CzyWolny).AddDays(1);
            var ujete = noty.SelectMany(n => n.Pozycje).Where(p => p.RozrachunekId == r.Id.Value).ToList();
            var od = ujete.SelectMany(p => p.Okresy).Select(o => o.Do.AddDays(1)).Append(pierwszy).Max();
            var zaplaty = (await rozrachunki.PlatnosciRozrachunkuAsync(r.Id, ct).ConfigureAwait(false))
                .Select(p => (p.Data, Kwota: p.Alokacje.Where(a => a.RozrachunekId == r.Id).Sum(a => a.Kwota) * (r.Splaca(p.Kierunek) ? 1 : -1))).ToList();
            if (od <= dzien)
            {
                var stopy = await StopyAsync(rodzaj, od, dzien, ct).ConfigureAwait(false);
                if (stopy.IsFailure)
                {
                    return stopy.Error;
                }

                pozycja = pozycja with { Okresy = OdsetkiZaOpoznienie.Licz(r.Kwota, zaplaty, stopy.Value, od, dzien) };
            }

            var bylaZaleglosc = pozycja.Okresy.Count > 0 || ujete.Count > 0;
            if (rekompensata && rodzaj.ZRekompensata && bylaZaleglosc && ujete.TrueForAll(p => p.Rekompensata is null))
            {
                var kwota = await RekompensataAsync(r.Kwota, pierwszy, ct).ConfigureAwait(false);
                if (kwota.IsFailure)
                {
                    return kwota.Error;
                }

                pozycja = pozycja with { Rekompensata = kwota.Value };
            }

            wynik.Add(pozycja);
        }

        return wynik;
    }

    private async Task<Result<List<StopaOdsetek>>> StopyAsync(RodzajOdsetek rodzaj, DateOnly od, DateOnly dzien, CancellationToken ct)
    {
        var zmiany = (await magazyn.ListAsync(rodzaj.Stopa.Name, ct).ConfigureAwait(false)).Where(w => w.Klucz == rodzaj.Stopa.Name).ToList();
        var wynik = new List<StopaOdsetek>();

        // Dzień po końcu obowiązywania też sprawdzamy: brak ogłoszonej stopy ma być błędem, a nie cichym liczeniem po starej.
        foreach (var data in zmiany.Select(z => z.ObowiazujeOd).Concat(zmiany.Where(z => z.ObowiazujeDo is not null).Select(z => z.ObowiazujeDo!.Value.AddDays(1)))
            .Where(d => d > od && d <= dzien).Append(od).Distinct().Order())
        {
            var stopa = (await reguly.ForAsync(data, ct).ConfigureAwait(false)).Get(rodzaj.Stopa);
            if (stopa.IsFailure)
            {
                return Error.BusinessRule("windykacja.brak_stopy", "Program nie ma stopy odsetek na cały okres opóźnienia.").WithArgs(("dzien", data));
            }

            wynik.Add(new StopaOdsetek(data, stopa.Value));
        }

        return wynik;
    }

    /// <summary>Kurs euro z ostatniego dnia roboczego miesiąca poprzedzającego miesiąc wymagalności (art. 10 ust. 1a).</summary>
    private async Task<Result<RekompensataPozycji>> RekompensataAsync(decimal kwota, DateOnly wymagalnosc, CancellationToken ct)
    {
        var progi = (await reguly.ForAsync(wymagalnosc, ct).ConfigureAwait(false)).Get(WindykacjaRuleKeys.Rekompensata);
        if (progi.IsFailure)
        {
            return progi.Error;
        }

        var euro = progi.Value.Where(p => p.Wlacznie ? kwota >= p.Powyzej : kwota > p.Powyzej).Max(p => p.Euro);
        var kurs = await kursy.OstatniPrzedDniemAsync("EUR", new DateOnly(wymagalnosc.Year, wymagalnosc.Month, 1), null, ct).ConfigureAwait(false);
        return kurs.IsFailure
            ? kurs.Error
            : new RekompensataPozycji(euro, kurs.Value.Kurs, kurs.Value.NumerTabeli, kurs.Value.DataObowiazywania, decimal.Round(euro * kurs.Value.Kurs, 2, MidpointRounding.AwayFromZero));
    }
}
