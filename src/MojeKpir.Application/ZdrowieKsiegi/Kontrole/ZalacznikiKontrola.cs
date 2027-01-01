using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Application.Zalaczniki;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Zatwierdzone zakupy bez skanu. Pomija faktury z numerem KSeF (oryginał jest w KSeF) i dowody wewnętrzne (wystawia je firma). Firma, która nie dodała jeszcze żadnego pliku
/// do zakupu, przechowuje dowody poza programem — wtedy kontrola niczego nie zgłasza, tylko o tym mówi.
/// </summary>
internal sealed class ZalacznikiKontrola(IDokumentZakupuRepository zakupy, IZalacznikRepository zalaczniki, ITranslator translator) : IKontrolaSpojnosci
{
    private const int MaksDokumentow = 1000;

    public string Kod => "zalaczniki";

    public int Kolejnosc => 68;

    public string WymaganeUprawnienie => "zakupy.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        if (!kontekst.MaUprawnienie("zalaczniki.odczyt"))
        {
            return WynikKontroli.Niesprawdzona(translator.T("zdrowie.zalaczniki.brak_dostepu"));
        }

        if ((await zalaczniki.SearchAsync(new KryteriaZalacznikow([ZakupySupport.TypZasobu], null, null, null, false, 0, 1), cancellationToken).ConfigureAwait(false)).Count == 0)
        {
            return new WynikKontroli([], translator.T("zdrowie.zalaczniki.poza_programem"));
        }

        var dokumenty = await zakupy.SearchAsync(
            new KryteriaZakupow(null, StatusDokumentuZakupu.Zatwierdzony, null, kontekst.Od, kontekst.Do, null, "dataWystawienia", false, 0, MaksDokumentow), cancellationToken).ConfigureAwait(false);
        var wymagane = dokumenty.Where(d => d.NumerKsef is null && d.DowodWewnetrzny is null).ToList();
        var zPlikiem = await zalaczniki.WlascicieleZPlikamiAsync(ZakupySupport.TypZasobu, [.. wymagane.Select(d => d.Id.Value)], cancellationToken).ConfigureAwait(false);
        return new WynikKontroli(
            [
                .. wymagane.Where(d => !zPlikiem.Contains(d.Id.Value)).Select(d => new Ustalenie(
                    $"{d.Id.Value:N}", PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.zalaczniki.brak", d.NumerObcy, d.Dostawca?.Nazwa ?? string.Empty), d.DataWystawienia, $"/zakupy/{d.Id.Value}")),
            ],
            dokumenty.Count >= MaksDokumentow ? translator.T("zdrowie.niepelna_lista", MaksDokumentow) : null);
    }
}
