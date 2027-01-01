using MojeKpir.Application.Kpir.Autoksiegowanie;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Zapisy księgi utworzone z dokumentów: czy nadal istnieją, czy nikt ich nie wystornował i czy mają kwoty wynikające z dokumentu. Zmieniona kwota może być
/// celowa (np. część prywatna), dlatego to ostrzeżenie. Ewidencji VAT nie porównujemy osobno: jej zapisów nie da się edytować, więc zawsze odpowiadają dokumentowi.
/// </summary>
internal sealed class ZgodnoscKsiegiKontrola(IZdrowieKsiegiOdczyt odczyt, IEnumerable<IZrodloDokumentowKsiegowania> zrodla, KwotyZDokumentu kwoty, IEnumerable<ICelKsiegowania> cele, ITranslator translator)
    : IKontrolaSpojnosci
{
    private const int Limit = 1000;

    public string Kod => "zgodnosc_ksiegi";

    public int Kolejnosc => 25;

    public string WymaganeUprawnienie => "kpir.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var ksiegowania = await odczyt.KsiegowaniaKpirAsync(kontekst.Od, kontekst.Do, Limit, cancellationToken).ConfigureAwait(false);
        var ustalenia = new List<Ustalenie>();
        WpisyReczne? reczne = null;
        foreach (var k in ksiegowania)
        {
            // Dokument anulowany po zaksięgowaniu ma własny obieg (storno albo korekta), więc nie ma z czym porównywać.
            if (await zrodla.ZnajdzAsync(k.DokumentId, cancellationToken).ConfigureAwait(false) is not { } d)
            {
                continue;
            }

            if (k.Wpis is { } wpis && !k.Wystornowany)
            {
                if (await kwoty.PoliczAsync(d, k.Regula, cancellationToken).ConfigureAwait(false) is { } oczekiwane)
                {
                    var (wKsiedze, zDokumentu) = (KwotyZDokumentu.Wlasne(oczekiwane.Wzor, wpis.Kwoty), oczekiwane.Kwoty);
                    if (wKsiedze.Count != zDokumentu.Count || zDokumentu.Any(x => wKsiedze.GetValueOrDefault(x.Key) != x.Value))
                    {
                        Dodaj(d, k, PoziomUstalenia.Ostrzezenie, translator.T("zdrowie.zgodnosc.kwota", d.Numer, Opis(wKsiedze), Opis(zDokumentu)), $"/kpir/zapis/{wpis.Id.Value}");
                    }
                }

                continue;
            }

            // Szkic usunięty z ewidencji przychodów, nie z księgi.
            if (k.Wpis is null && await InnyCelAsync(k.Data).ConfigureAwait(false))
            {
                continue;
            }

            reczne ??= await WpisyReczne.WczytajAsync(odczyt, kontekst, cancellationToken).ConfigureAwait(false);
            if (!reczne.Ujmuja(d))
            {
                Dodaj(d, k, PoziomUstalenia.Blad, translator.T(k.Wpis is null ? "zdrowie.zgodnosc.usuniety" : "zdrowie.zgodnosc.storno", d.Numer), null);
            }
        }

        return new WynikKontroli(ustalenia, ksiegowania.Count == Limit ? translator.T("zdrowie.niepelna_lista", Limit) : null);

        async Task<bool> InnyCelAsync(DateOnly data)
        {
            foreach (var cel in cele)
            {
                if (await cel.ObslugujeAsync(data, cancellationToken).ConfigureAwait(false))
                {
                    return true;
                }
            }

            return false;
        }

        void Dodaj(DokumentDoKsiegowania d, KsiegowanieZDokumentu k, PoziomUstalenia poziom, string tekst, string? link) =>
            ustalenia.Add(new Ustalenie($"{d.Id:N}:{k.Regula}", poziom, tekst, k.Data, link ?? LinkiDokumentow.Dla(d.Agregat, d.Id, kontekst.MaUprawnienie)));

        // Kilka kolumn naraz (np. towary i uboczne koszty) podajemy po kolei, bo sama suma ukryłaby zamianę kolumn.
        string Opis(IReadOnlyDictionary<string, decimal> wartosci) => wartosci.Count == 0
            ? translator.FormatMoney(0m, Faktura.WalutaKrajowa)
            : string.Join(" + ", wartosci.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => $"{translator.T($"kpir.pole.{x.Key}")} {translator.FormatMoney(x.Value, Faktura.WalutaKrajowa)}"));
    }
}

internal static class ZrodlaDokumentow
{
    public static async Task<DokumentDoKsiegowania?> ZnajdzAsync(this IEnumerable<IZrodloDokumentowKsiegowania> zrodla, Guid id, CancellationToken cancellationToken)
    {
        foreach (var z in zrodla)
        {
            if (await z.ZnajdzAsync(id, cancellationToken).ConfigureAwait(false) is { } d)
            {
                return d;
            }
        }

        return null;
    }
}
