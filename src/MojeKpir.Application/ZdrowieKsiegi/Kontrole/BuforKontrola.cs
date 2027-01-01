using MojeKpir.Application.Kpir;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;

namespace MojeKpir.Application.ZdrowieKsiegi.Kontrole;

/// <summary>Zakończone miesiące z zapisami roboczymi: takie zapisy nie wchodzą do księgi ani do zaliczek.</summary>
internal static class Bufor
{
    public static IEnumerable<DateOnly> ZakonczoneMiesiace(KontekstKontroli k)
    {
        for (var m = new DateOnly(k.Od.Year, k.Od.Month, 1); m <= k.Do && m.AddMonths(1) <= k.Dzis; m = m.AddMonths(1))
        {
            yield return m;
        }
    }

    public static Ustalenie Sprawa(ITranslator t, string klucz, DateOnly miesiac, int liczba, string link) => new(
        $"{miesiac:yyyy-MM}", PoziomUstalenia.Ostrzezenie, t.T(klucz, miesiac.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture), liczba), miesiac.AddMonths(1).AddDays(-1), link);
}

internal sealed class BuforKpirKontrola(IWpisKpirRepository wpisy, ITranslator translator) : IKontrolaSpojnosci
{
    public string Kod => "bufor_kpir";

    public int Kolejnosc => 30;

    public string WymaganeUprawnienie => "kpir.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var liczby = await wpisy.LiczbyAsync(kontekst.Od.Year, cancellationToken).ConfigureAwait(false);
        return new WynikKontroli(
        [
            .. Bufor.ZakonczoneMiesiace(kontekst).Select(m => (m, Liczba: liczby.GetValueOrDefault((m.Month, StatusWpisuKpir.Roboczy)))).Where(x => x.Liczba > 0)
                .Select(x => Bufor.Sprawa(translator, "zdrowie.bufor_kpir.miesiac", x.m, x.Liczba, "/kpir/bufor")),
        ]);
    }
}

internal sealed class BuforEwidencjiKontrola(IEwidencjaPrzychodowRepository ewidencja, ITranslator translator) : IKontrolaSpojnosci
{
    public string Kod => "bufor_ewidencji";

    public int Kolejnosc => 40;

    public string WymaganeUprawnienie => "ryczalt.odczyt";

    public async Task<WynikKontroli> SprawdzAsync(KontekstKontroli kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var ustalenia = new List<Ustalenie>();
        foreach (var m in Bufor.ZakonczoneMiesiace(kontekst))
        {
            if ((await ewidencja.RoboczeAsync(m.Year, m.Month, cancellationToken).ConfigureAwait(false)).Count is > 0 and var liczba)
            {
                ustalenia.Add(Bufor.Sprawa(translator, "zdrowie.bufor_ewidencji.miesiac", m, liczba, "/ewidencja-przychodow"));
            }
        }

        return new WynikKontroli(ustalenia);
    }
}
