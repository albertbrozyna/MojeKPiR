using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Wystawione faktury i zatwierdzone zakupy, które nie trafiły do księgi ani ewidencji przychodów: odrzucone przez auto-księgowanie albo w ogóle nierozpatrzone. Dokumenty pominięte
/// świadomie (metoda kasowa, zakupy ryczałtowca) i ujęte ręcznym zapisem nie są błędem. Dotyczy też dokumentów, które mają zapis VAT.
/// </summary>
internal sealed class KsiegowanieKontrola(
    IAutoksiegowanieRepository rejestr, IEnumerable<IZrodloDokumentowKsiegowania> zrodla, RejestrReguKsiegowania reguly, IZdrowieKsiegiOdczyt odczyt, ITranslator translator)
    : IKontrolaSpojnosci
{
    private const int MaksOdrzuconych = 1000;

    public string Kod => "ksiegowanie";

    public int Kolejnosc => 20;

    public string WymaganeUprawnienie => "kpir.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var ustalenia = new List<Ustalenie>();
        WpisyReczne? reczne = null;
        var odrzucone = await rejestr.ListAsync(StatusAutoksiegowania.Odrzucony, MaksOdrzuconych, cancellationToken).ConfigureAwait(false);
        foreach (var r in odrzucone.Where(r => r.DataZdarzenia is null || W(r.DataZdarzenia.Value)))
        {
            // Dokument anulowany po odrzuceniu nie ma już czego księgować.
            if (await zrodla.ZnajdzAsync(r.DokumentId, cancellationToken).ConfigureAwait(false) is not { } d || !W(r.DataZdarzenia ?? d.DataWystawienia))
            {
                continue;
            }

            reczne ??= await WpisyReczne.WczytajAsync(odczyt, kontekst, cancellationToken).ConfigureAwait(false);
            if (reczne.Ujmuja(d))
            {
                continue;
            }

            ustalenia.Add(Sprawa(
                d, $"{d.Id:N}:{r.Regula}", translator.T("zdrowie.ksiegowanie.odrzucony", d.Numer, r.KodPowodu is { } kod ? translator.T(kod) : string.Empty), r.DataZdarzenia ?? d.DataWystawienia,
                "/kpir/autoksiegowanie"));
        }

        foreach (var id in await odczyt.BezKsiegowaniaAsync(kontekst.Od, kontekst.Do, cancellationToken).ConfigureAwait(false))
        {
            if (await zrodla.ZnajdzAsync(id, cancellationToken).ConfigureAwait(false) is { } d && reguly.Dla(d).Any()
                && !(reczne ??= await WpisyReczne.WczytajAsync(odczyt, kontekst, cancellationToken).ConfigureAwait(false)).Ujmuja(d))
            {
                ustalenia.Add(Sprawa(d, $"{d.Id:N}", translator.T("zdrowie.ksiegowanie.nierozpatrzony", d.Numer), d.DataWystawienia, null));
            }
        }

        return new WynikKontroli(ustalenia, odrzucone.Count == MaksOdrzuconych ? translator.T("zdrowie.niepelna_lista", MaksOdrzuconych) : null);

        bool W(DateOnly dzien) => dzien >= kontekst.Od && dzien <= kontekst.Do;

        Ustalenie Sprawa(DokumentDoKsiegowania d, string klucz, string tekst, DateOnly dzien, string? inny)
        {
            var link = LinkiDokumentow.Dla(d.Agregat, d.Id, kontekst.MaUprawnienie);
            return new Ustalenie(klucz, PoziomUstalenia.Blad, tekst, dzien, inny ?? link);
        }
    }
}
