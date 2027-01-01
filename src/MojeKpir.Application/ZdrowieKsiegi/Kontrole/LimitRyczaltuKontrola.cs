using Microsoft.Extensions.Options;
using MojeKpir.Application.Pit;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Zus;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Firmy;
using MojeKpir.Application.Firmy;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Limit przychodu dla ryczałtu (art. 6 ust. 4 pkt 1 ustawy o ryczałcie): przychód roku poprzedniego decyduje o bieżącym, a przychód bieżącego — o następnym.
/// Kwota na rok następny wynika z kursu z 1 października; dopóki nie ma jej w regułach, porównujemy z obecną i mówimy o tym w uwadze.
/// </summary>
internal sealed class LimitRyczaltuKontrola(LiczenieRyczaltu ryczalt, LiczenieZus zus, IRuleSetResolver reguly, IOptions<ZdrowieKsiegiOptions> opcje, ITranslator translator) : IKontrolaSpojnosci
{
    public string Kod => "limit_ryczaltu";

    public int Kolejnosc => 65;

    public string WymaganeUprawnienie => "ryczalt.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var rok = kontekst.Do.Year;
        if (kontekst.Od > kontekst.Dzis || (await zus.StanAsync(cancellationToken).ConfigureAwait(false)).Firma?.NaDzien(RodzajUstawienia.FormaOpodatkowania, kontekst.Do)?.Wartosc != StawkiRyczaltu.Forma)
        {
            return WynikKontroli.BezUwag;
        }

        var obecny = (await reguly.ForAsync(new DateOnly(rok, 12, 31), cancellationToken).ConfigureAwait(false)).Ryczalt();
        if (obecny.IsFailure)
        {
            return WynikKontroli.Niesprawdzona(translator.Translate(obecny.Error));
        }

        var ustalenia = new List<Ustalenie>();
        if (await ryczalt.PrzychodRokuAsync(rok - 1, 12, cancellationToken).ConfigureAwait(false) > obecny.Value.LimitPrzychodu)
        {
            ustalenia.Add(new Ustalenie($"{rok}:utracony", PoziomUstalenia.Blad, translator.T("zdrowie.limit_ryczaltu.utracony", Tekst(rok - 1), Kwota(obecny.Value.LimitPrzychodu), Tekst(rok)), Link: "/ryczalt"));
        }

        var nastepny = (await reguly.ForAsync(new DateOnly(rok + 1, 1, 1), cancellationToken).ConfigureAwait(false)).Ryczalt();
        var limit = nastepny.IsSuccess ? nastepny.Value.LimitPrzychodu : obecny.Value.LimitPrzychodu;
        var przychod = await ryczalt.PrzychodRokuAsync(rok, kontekst.Do.Month, cancellationToken).ConfigureAwait(false);
        if (przychod > limit)
        {
            ustalenia.Add(new Ustalenie(
                $"{rok}:przekroczony", PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.limit_ryczaltu.przekroczony", Kwota(przychod), Kwota(limit), Tekst(rok + 1)), Link: "/ryczalt"));
        }
        else if (przychod * 100m >= limit * opcje.Value.ProgLimitu)
        {
            ustalenia.Add(new Ustalenie($"{rok}:blisko", PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.limit_ryczaltu.blisko", Kwota(przychod), Kwota(limit), Tekst(rok + 1)), Link: "/ryczalt"));
        }

        return new WynikKontroli(ustalenia, nastepny.IsSuccess ? null : translator.T("zdrowie.limit_ryczaltu.brak_kwoty", Tekst(rok + 1)));

        string Kwota(decimal k) => translator.FormatMoney(k, Faktura.WalutaKrajowa);
        string Tekst(int r) => r.ToString(translator.Culture);
    }
}
