using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.Firmy;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Rozrachunki;
using MojeKpir.Domain.Ryczalt;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Zapisy ewidencji przychodów utworzone z faktur: czy nadal istnieją, czy nikt ich nie wystornował i czy suma przychodu zgadza się z dokumentem. Podziału na stawki
/// nie porównujemy, bo stawkę w szkicu można zmienić świadomie, a stawka domyślna firmy mogła się zmienić po zaksięgowaniu.
/// </summary>
internal sealed class ZgodnoscEwidencjiKontrola(
    IZdrowieKsiegiOdczyt odczyt, IEnumerable<IZrodloDokumentowKsiegowania> zrodla, IFakturaRepository faktury, IRozniceKursoweRepository roznice, StawkiRyczaltu stawki, ITranslator translator)
    : IKontrolaSpojnosci
{
    private const int Limit = 1000;

    public string Kod => "zgodnosc_ewidencji";

    public int Kolejnosc => 26;

    public string WymaganeUprawnienie => "ryczalt.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var ksiegowania = await odczyt.KsiegowaniaEwidencjiAsync(kontekst.Od, kontekst.Do, Limit, cancellationToken).ConfigureAwait(false);
        var ustalenia = new List<Ustalenie>();
        WpisyReczne? reczne = null;
        foreach (var k in ksiegowania)
        {
            // Dokument anulowany po zaksięgowaniu ma własny obieg, a szkic usunięty przed przejściem na ryczałt należał do księgi.
            if (await zrodla.ZnajdzAsync(k.DokumentId, cancellationToken).ConfigureAwait(false) is not { } d
                || (k.Wpis is null && !await stawki.CzyRyczaltAsync(k.Data, cancellationToken).ConfigureAwait(false)))
            {
                continue;
            }

            if (k.Wpis is { } wpis && !k.Wystornowany)
            {
                var wEwidencji = wpis.Kwoty.Values.Sum();
                if (await PrzychodAsync(d, wpis, cancellationToken).ConfigureAwait(false) is { } zDokumentu && zDokumentu != wEwidencji)
                {
                    Dodaj(d, k, PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.zgodnosc_ewidencji.kwota", d.Numer, Zl(wEwidencji), Zl(zDokumentu)), $"/ewidencja-przychodow/{wpis.Id.Value}");
                }

                continue;
            }

            reczne ??= await WpisyReczne.WczytajAsync(odczyt, kontekst, cancellationToken).ConfigureAwait(false);
            if (!reczne.Ujmuja(d))
            {
                Dodaj(d, k, PoziomUstalenia.Blad, translator.T(k.Wpis is null ? "zdrowie.zgodnosc_ewidencji.usuniety" : "zdrowie.zgodnosc.storno", d.Numer), null);
            }
        }

        return new WynikKontroli(ustalenia, ksiegowania.Count == Limit ? translator.T("zdrowie.niepelna_lista", Limit) : null);

        void Dodaj(DokumentDoKsiegowania d, KsiegowanieWEwidencji k, PoziomUstalenia poziom, string tekst, string? link) =>
            ustalenia.Add(new Ustalenie($"{d.Id:N}:{k.Regula}", poziom, tekst, k.Data, link ?? LinkiDokumentow.Dla(d.Agregat, d.Id, kontekst.MaUprawnienie)));

        string Zl(decimal kwota) => translator.FormatMoney(kwota, Faktura.WalutaKrajowa);
    }

    /// <summary>Przychód, który auto-księgowanie wpisałoby dziś; stawka nie wpływa na sumę, więc pozycjom bez stawki wystarcza dowolna z zapisu.</summary>
    private async Task<decimal?> PrzychodAsync(DokumentDoKsiegowania dokument, WpisEwidencji wpis, CancellationToken ct)
    {
        if (dokument.Agregat == RoznicaKursowaPostingRule.Agregat)
        {
            return await roznice.GetAsync(new RoznicaKursowaId(dokument.Id), ct).ConfigureAwait(false) is { } r ? (r.Rodzaj == RodzajRoznicyKursowej.Ujemna ? -r.Kwota : r.Kwota) : null;
        }

        return await faktury.GetAsync(new FakturaId(dokument.Id), ct).ConfigureAwait(false) is { } f ? PodzialPrzychodu.Faktury(f, wpis.Kwoty.Keys.FirstOrDefault())?.Values.Sum() : null;
    }
}
