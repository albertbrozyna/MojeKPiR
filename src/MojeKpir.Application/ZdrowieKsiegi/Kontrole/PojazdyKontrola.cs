using MojeKpir.Application.Pojazdy;
using MojeKpir.Application.SrodkiTrwale;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Braki w kartach pojazdów, od których zależą limity i odliczenia (emisja CO2, VAT-26, ewidencja przebiegu), oraz samochody w środkach trwałych bez karty pojazdu — ich odpisy
/// trafiają w koszty bez limitu wartości. Stan na dziś, bo karta pojazdu nie ma historii tych braków.
/// </summary>
internal sealed class PojazdyKontrola(
    IPojazdRepository pojazdy, PojazdOdczyt odczyt, ISrodekTrwalyRepository srodki, IEnumerable<IOgraniczenieAmortyzacji> ograniczenia, ITranslator translator) : IKontrolaSpojnosci
{
    public string Kod => "pojazdy";

    public int Kolejnosc => 67;

    public string WymaganeUprawnienie => "pojazdy.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var ustalenia = new List<Ustalenie>();
        foreach (var p in (await pojazdy.ListAsync(true, cancellationToken).ConfigureAwait(false)).Where(p => p.DataOd <= kontekst.Do))
        {
            var karta = await odczyt.ZAsync(p, cancellationToken).ConfigureAwait(false);
            if (karta.IsFailure)
            {
                return WynikKontroli.Niesprawdzona(translator.Translate(karta.Error));
            }

            ustalenia.AddRange(karta.Value.Ostrzezenia.Select(o => new Ustalenie(
                $"{p.Id.Value:N}:{o}", PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.pojazdy.uwaga", p.NumerRejestracyjny, o), Link: $"/pojazdy/{p.Id.Value}")));
        }

        if (!kontekst.MaUprawnienie("srodki-trwale.odczyt"))
        {
            return new WynikKontroli(ustalenia, translator.T("zdrowie.pojazdy.bez_srodkow"));
        }

        var amortyzowane = (await srodki.DoAmortyzacjiAsync(new DateOnly(kontekst.Do.Year, kontekst.Do.Month, 1), cancellationToken).ConfigureAwait(false)).ToDictionary(s => s.Id.Value);
        foreach (var o in ograniczenia)
        {
            foreach (var (id, ograniczenie) in await o.DlaAsync([.. amortyzowane.Values], kontekst.Do, cancellationToken).ConfigureAwait(false))
            {
                if (ograniczenie.Ostrzezenie is { Code: "pojazd.brak_karty" } brak)
                {
                    ustalenia.Add(new Ustalenie(
                        $"{id:N}:{brak.Code}", PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.pojazdy.uwaga", amortyzowane[id].NumerInwentarzowy, translator.Translate(brak)), Link: $"/srodki-trwale/{id}"));
                }
            }
        }

        return new WynikKontroli(ustalenia);
    }
}
