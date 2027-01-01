using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>Płatności z ostrzeżeniem z rejestru <see cref="IOstrzezeniePlatnosci"/>, np. gotówka powyżej limitu transakcji między przedsiębiorcami.</summary>
internal sealed class PlatnosciKontrola(IRozrachunkiRepository rozrachunki, OstrzezeniaPlatnosci ostrzezenia, ITranslator translator) : IKontrolaSpojnosci
{
    private const int Limit = 2000;

    public string Kod => "platnosci";

    public int Kolejnosc => 80;

    public string WymaganeUprawnienie => "rozrachunki.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var platnosci = await rozrachunki.SzukajAsync(new KryteriaPlatnosci(null, null, null, kontekst.Od, kontekst.Do, null, "data", false, 0, Limit), cancellationToken).ConfigureAwait(false);
        var powiazane = (await rozrachunki.RozrachunkiAsync([.. platnosci.SelectMany(p => p.Alokacje).Select(a => a.RozrachunekId).Distinct()], cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.Id);
        var ustalenia = new List<Ustalenie>();
        foreach (var p in platnosci.Where(p => !p.Anulowana))
        {
            var jej = p.Alokacje.Select(a => powiazane.GetValueOrDefault(a.RozrachunekId)).OfType<Domain.Rozrachunki.Rozrachunek>().Distinct().ToList();
            foreach (var tekst in await ostrzezenia.WszystkieAsync(p, jej, cancellationToken).ConfigureAwait(false))
            {
                ustalenia.Add(new Ustalenie(
                    $"{p.Id.Value:N}", PoziomUstalenia.Ostrzezenie,
                    translator.T("zdrowie.platnosci.sprawa", p.KontrahentNazwa ?? jej.FirstOrDefault()?.KontrahentNazwa ?? "—", translator.FormatMoney(p.Kwota, p.Waluta), tekst), p.Data,
                    $"/platnosci/{p.Id.Value}"));
            }
        }

        return new WynikKontroli(ustalenia, platnosci.Count >= Limit ? translator.T("zdrowie.niepelna_lista", Limit) : null);
    }
}
