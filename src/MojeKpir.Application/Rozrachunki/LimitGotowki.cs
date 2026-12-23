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
}

internal sealed class PlatnosciRuleDefinitions : IRuleDefinitionProvider
{
    public IEnumerable<RuleDefinition> Definitions =>
        [new(PlatnosciRuleKeys.LimitGotowki.Name, typeof(decimal), "Wartość transakcji między przedsiębiorcami, powyżej której płaci się przez rachunek", "PLN")];
}

/// <summary>
/// Ostrzega o zapłacie poza rachunkiem płatniczym przy transakcji z przedsiębiorcą powyżej limitu (art. 19 Prawa przedsiębiorców); takiej części wydatku nie zalicza się do kosztów
/// (art. 22p ustawy o PIT). Za wartość transakcji program przyjmuje kwotę dokumentu — czy kilka dokumentów to jedna transakcja, ocenia człowiek, dlatego to ostrzeżenie, a nie blokada.
/// </summary>
public sealed class LimitGotowki(IRuleSetResolver reguly, IExchangeRateProvider kursy, IEnumerable<FormaPlatnosci> formy, ITranslator translator)
{
    public const string Koszt = "platnosc.ostrzezenie.gotowka_koszt";
    public const string Przyjecie = "platnosc.ostrzezenie.gotowka_przyjecie";

    public async Task<IReadOnlyList<string>> OstrzezeniaAsync(Platnosc p, IEnumerable<Rozrachunek> rozrachunki, CancellationToken ct)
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
            var kurs = r.Waluta == Faktura.WalutaKrajowa ? 1m
                : await kursy.OstatniPrzedDniemAsync(r.Waluta, r.DataDokumentu, null, ct).ConfigureAwait(false) is { IsSuccess: true } k ? k.Value.Kurs : 0m;
            if (r.Kwota * kurs > limit.Value)
            {
                wynik.Add(r.Rodzaj == RodzajRozrachunku.Zobowiazanie ? Koszt : Przyjecie);
            }
        }

        return [.. wynik.Select(k => translator.T(k))];
    }
}
