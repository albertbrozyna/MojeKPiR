using MojeKpir.Application.Kalendarz;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>Terminy z kalendarza, które minęły w wybranym okresie i nie są oznaczone jako wykonane. Cudzych terminów prywatnych nie pokazuje.</summary>
internal sealed class TerminyKontrola(KalendarzZbieracz zbieracz, ITranslator translator) : IKontrolaSpojnosci
{
    public string Kod => "terminy";

    public int Kolejnosc => 90;

    public string WymaganeUprawnienie => "kalendarz.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var doDnia = kontekst.Do < kontekst.Dzis ? kontekst.Do : kontekst.Dzis.AddDays(-1);
        if (doDnia < kontekst.Od)
        {
            return WynikKontroli.BezUwag;
        }

        return new WynikKontroli(
        [
            .. (await zbieracz.ZbierzAsync(kontekst.Od, doDnia, doDnia, cancellationToken).ConfigureAwait(false))
                .Where(w => !w.Wpis.Wykonany && (w.Adresat is null || w.Adresat == kontekst.UzytkownikId))
                .Select(w => new Ustalenie(
                    w.Wpis.Id, PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.terminy.po_terminie", w.Wpis.Tytul), w.Wpis.Data,
                    w.Uprawnienie is null || kontekst.MaUprawnienie(w.Uprawnienie) ? w.Wpis.Link ?? "/kalendarz" : "/kalendarz")),
        ]);
    }
}
