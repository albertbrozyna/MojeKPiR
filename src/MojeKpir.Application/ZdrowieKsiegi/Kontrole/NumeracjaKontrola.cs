using System.Globalization;
using MojeKpir.Application.Dokumenty;
using MojeKpir.Application.Rozrachunki;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>
/// Luki w numeracji: licznik serii wydał numer, którego nie ma żaden dokument. Sprawdza całe okresy liczników (rok albo miesiąc), które zachodzą na wybrany okres. Gdy żaden dokument
/// nie pasuje do obecnego wzorca, seria miała wtedy inny wzorzec i luk nie da się ustalić — kontrola mówi to w uwadze.
/// </summary>
internal sealed class NumeracjaKontrola(
    ISeriaNumeracjiRepository serie, ILicznikNumeracji liczniki, IZdrowieKsiegiOdczyt odczyt, IEnumerable<RodzajPisma> rodzajePism, ITranslator translator) : IKontrolaSpojnosci
{
    private const int MaksNumerowWOpisie = 10;
    private static readonly DateOnly Poczatek = new(1900, 1, 1);

    public string Kod => "numeracja";

    public int Kolejnosc => 10;

    public string WymaganeUprawnienie => "numeracja.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var ustalenia = new List<Ustalenie>();
        var nieustalone = new List<string>();
        foreach (var seria in await serie.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            var pisma = rodzajePism.Where(r => seria.TypyDokumentow.Contains(r.TypDokumentu, StringComparer.OrdinalIgnoreCase)).Select(r => r.Kod).ToList();
            foreach (var (od, doDnia) in Okresy(seria.Reset, kontekst.Od, kontekst.Do))
            {
                var okres = WzorzecNumeru.KluczOkresu(seria.Reset, od);
                var ostatni = await liczniki.OstatniAsync(seria.Id, okres, cancellationToken).ConfigureAwait(false);
                if (ostatni == 0)
                {
                    continue;
                }

                var numery = (await odczyt.NumeryAsync(seria.TypyDokumentow, pisma, od, doDnia, cancellationToken).ConfigureAwait(false))
                    .Select(seria.ParsowanyWzorzec.Odczytaj).OfType<long>().ToHashSet();
                if (numery.Count == 0)
                {
                    nieustalone.Add(seria.Kod);
                    continue;
                }

                var luki = Luki(numery, ostatni);
                if (luki.Count > 0)
                {
                    var opis = string.Join(", ", luki.Take(MaksNumerowWOpisie).Select(l => l.Od == l.Do
                        ? l.Od.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{l.Od}–{l.Do}"))) + (luki.Count > MaksNumerowWOpisie ? "…" : string.Empty);
                    ustalenia.Add(new Ustalenie(
                        $"{seria.Id.Value:N}:{okres}:{opis}", PoziomUstalenia.Blad,
                        seria.Reset == ResetNumeracji.Brak ? translator.T("zdrowie.numeracja.luka_ciagla", seria.Kod, opis) : translator.T("zdrowie.numeracja.luka", seria.Kod, okres, opis),
                        Link: "/ustawienia/numeracja"));
                }
            }
        }

        return new WynikKontroli(ustalenia, nieustalone.Count == 0 ? null : translator.T("zdrowie.numeracja.inny_wzorzec", string.Join(", ", nieustalone.Distinct(StringComparer.Ordinal))));
    }

    /// <summary>Przedziały brakujących numerów z 1…<paramref name="ostatni"/>; przechodzi po posiadanych numerach, więc duży licznik nic nie kosztuje.</summary>
    internal static List<(long Od, long Do)> Luki(IReadOnlySet<long> numery, long ostatni)
    {
        var wynik = new List<(long, long)>();
        var oczekiwany = 1L;
        foreach (var n in numery.Where(n => n >= 1 && n <= ostatni).Order())
        {
            if (n > oczekiwany)
            {
                wynik.Add((oczekiwany, n - 1));
            }

            oczekiwany = n + 1;
        }

        if (oczekiwany <= ostatni)
        {
            wynik.Add((oczekiwany, ostatni));
        }

        return wynik;
    }

    private static IEnumerable<(DateOnly Od, DateOnly Do)> Okresy(ResetNumeracji reset, DateOnly od, DateOnly doDnia)
    {
        if (reset == ResetNumeracji.Brak)
        {
            yield return (Poczatek, DateOnly.MaxValue);
            yield break;
        }

        var miesiecy = reset == ResetNumeracji.Roczny ? 12 : 1;
        for (var d = new DateOnly(od.Year, reset == ResetNumeracji.Roczny ? 1 : od.Month, 1); d <= doDnia; d = d.AddMonths(miesiecy))
        {
            yield return (d, d.AddMonths(miesiecy).AddDays(-1));
        }
    }
}
