using MojeKpir.Application.Ksef.Uzgodnienie;
using MojeKpir.Application.Tlumaczenia;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>Otwarte różnice między KSeF a programem — te same co na ekranie uzgodnienia (ADR-101), bez informacyjnych. Nie łączy się z KSeF.</summary>
internal sealed class KsefKontrola(UzgadnianieKsef uzgadnianie, ITranslator translator) : IKontrolaSpojnosci
{
    public string Kod => "ksef";

    public int Kolejnosc => 70;

    public string WymaganeUprawnienie => "ksef.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var (sprzedaz, zakupy) = (kontekst.MaUprawnienie("faktury.odczyt"), kontekst.MaUprawnienie("zakupy.odczyt"));
        if (!sprzedaz && !zakupy)
        {
            return WynikKontroli.Niesprawdzona(translator.T("zdrowie.brak_uprawnienia"));
        }

        if (!(await uzgadnianie.SrodowiskoAsync(cancellationToken).ConfigureAwait(false)).Polaczenie)
        {
            return WynikKontroli.Niesprawdzona(translator.T("zdrowie.ksef.brak_polaczenia"));
        }

        var wynik = await uzgadnianie.PoliczAsync(kontekst.Od, kontekst.Do, sprzedaz, zakupy, cancellationToken).ConfigureAwait(false);
        var podsumowanie = UzgodnienieSupport.Podsumuj(wynik, sprzedaz, zakupy, translator);
        List<string> uwagi = [.. new[] { podsumowanie.Sprzedaz, podsumowanie.Zakupy }.OfType<StronaUzgodnieniaDto>().SelectMany(s => s.Uwagi).Distinct(StringComparer.Ordinal)];
        if (!sprzedaz || !zakupy)
        {
            uwagi.Add(translator.T("zdrowie.ksef.jedna_strona"));
        }

        return new WynikKontroli(
            [
                .. wynik.Roznice.Where(r => r is { Otwarta: true, Roznica.Waga: WagaRoznicy.Blad or WagaRoznicy.Ostrzezenie }).Select(r => new Ustalenie(
                    r.Id, r.Roznica.Waga == WagaRoznicy.Blad ? PoziomUstalenia.Blad : PoziomUstalenia.Ostrzezenie,
                    translator.T("zdrowie.ksef.roznica", UzgodnienieSupport.Tytul(translator, r.Regula.Kod), r.Roznica.Numer), r.Roznica.Data, $"/ksef/uzgodnienie/{Uri.EscapeDataString(r.Id)}")),
            ],
            uwagi.Count == 0 ? null : string.Join(" ", uwagi));
    }
}
