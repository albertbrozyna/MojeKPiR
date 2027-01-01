using MojeKpir.Application.Kalendarz;

namespace MojeKpir.Application.Pulpit.Karty;

/// <summary>Najbliższe niewykonane terminy. Kwotę i odnośnik widzi tylko osoba z uprawnieniem źródła, a prywatny termin innej osoby nie pojawia się wcale.</summary>
internal sealed class TerminyKarta(KalendarzZbieracz zbieracz) : IKartaPulpitu
{
    private const int Dni = 45;
    private const int Najwyzej = 5;

    public string Kod => "terminy";

    public int Kolejnosc => 10;

    public string? WymaganeUprawnienie => "kalendarz.odczyt";

    public async Task<TrescKarty?> PobierzAsync(KontekstPulpitu kontekst, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        var koniec = kontekst.Dzis.AddDays(Dni);
        var wpisy = (await zbieracz.ZbierzAsync(kontekst.Dzis, koniec, koniec, cancellationToken).ConfigureAwait(false))
            .Where(w => !w.Wpis.Wykonany && (w.Adresat is null || w.Adresat == kontekst.UzytkownikId)).Take(Najwyzej);
        return new TrescKarty(
            [
                .. wpisy.Select(w => w.Uprawnienie is null || kontekst.MaUprawnienie(w.Uprawnienie)
                    ? new PozycjaKarty(w.Wpis.Tytul, w.Wpis.Data, w.Wpis.Kwota, Link: w.Wpis.Link)
                    : new PozycjaKarty(w.Wpis.Tytul, w.Wpis.Data)),
            ],
            Link: "/kalendarz");
    }
}
