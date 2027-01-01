using MojeKpir.Application.Firmy;
using MojeKpir.Application.Kpir;
using MojeKpir.Application.Reguly;
using MojeKpir.Application.Ryczalt;
using MojeKpir.Application.Tlumaczenia;
using MojeKpir.Domain.Kpir;

namespace MojeKpir.Application.Pulpit.Karty;

/// <summary>Przychody i koszty z zaksięgowanych zapisów księgi od początku roku. To nie dochód do opodatkowania: nie ma tu remanentów, składek ani odliczeń.</summary>
internal sealed class KsiegaKarta(IWpisKpirRepository wpisy, IRuleSetResolver reguly, StawkiRyczaltu ryczalt, ITranslator translator) : IKartaPulpitu
{
    public string Kod => "ksiega";

    public int Kolejnosc => 40;

    public string? WymaganeUprawnienie => "kpir.odczyt";

    public async Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var dzis = kontekst.Dzis;
        if (await ryczalt.CzyRyczaltAsync(dzis, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var wzor = await KsiegaKpirSupport.WzorAsync(reguly, dzis, cancellationToken).ConfigureAwait(false);
        if (wzor.IsFailure)
        {
            return null;
        }

        var zapisy = await wpisy.ZaksiegowaneAsync(dzis.Year, dzis.Month, cancellationToken).ConfigureAwait(false);
        if (zapisy.Count == 0)
        {
            return new TrescKarty([], Link: "/kpir");
        }

        return new TrescKarty(
            [
                new PozycjaKarty(translator.T("pulpit.karta.ksiega.przychody"), Kwota: Suma(GrupaPolaKpir.Przychod)),
                new PozycjaKarty(translator.T("pulpit.karta.ksiega.koszty"), Kwota: Suma(GrupaPolaKpir.ZakupTowarow, GrupaPolaKpir.Wydatki)),
            ],
            translator.T("pulpit.karta.zaksiegowane", dzis.Year.ToString(translator.Culture)), "/kpir");

        // Pola z SumaZ są sumami innych kolumn, więc policzyłyby kwotę dwa razy.
        decimal Suma(params GrupaPolaKpir[] grupy)
        {
            var pola = wzor.Value.Pola.Where(p => p.SumaZ is null && p.Grupa is { } g && grupy.Contains(g)).Select(p => p.Kod).ToList();
            return zapisy.Sum(z => pola.Sum(p => z.Kwoty.GetValueOrDefault(p)));
        }
    }
}

/// <summary>Przychód ryczałtowca z zaksięgowanych zapisów ewidencji: bieżący miesiąc i od początku roku.</summary>
internal sealed class EwidencjaKarta(IEwidencjaPrzychodowRepository ewidencja, StawkiRyczaltu ryczalt, ITranslator translator) : IKartaPulpitu
{
    public string Kod => "ewidencja";

    public int Kolejnosc => 41;

    public string? WymaganeUprawnienie => "ryczalt.odczyt";

    public async Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var dzis = kontekst.Dzis;
        if (!await ryczalt.CzyRyczaltAsync(dzis, cancellationToken).ConfigureAwait(false))
        {
            return null;
        }

        var wpisy = await ewidencja.ZaksiegowaneAsync(dzis.Year, cancellationToken).ConfigureAwait(false);
        return wpisy.Count == 0
            ? new TrescKarty([], Link: "/ewidencja-przychodow")
            : new TrescKarty(
                [
                    new PozycjaKarty(translator.T("pulpit.karta.ewidencja.miesiac"), Kwota: wpisy.Where(w => w.Miesiac == dzis.Month).Sum(w => w.Razem)),
                    new PozycjaKarty(translator.T("pulpit.karta.ewidencja.rok"), Kwota: wpisy.Sum(w => w.Razem)),
                ],
                translator.T("pulpit.karta.zaksiegowane", dzis.Year.ToString(translator.Culture)), "/ewidencja-przychodow");
    }
}
