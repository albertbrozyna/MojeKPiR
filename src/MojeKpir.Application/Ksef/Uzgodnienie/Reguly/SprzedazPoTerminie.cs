namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Faktura wystawiona offline nie trafiła do KSeF w terminie.</summary>
internal sealed class SprzedazPoTerminie : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_offline_po_terminie";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Sprzedaz.Where(p => p.Stan == StanPrzeslania.PoTerminie)
            .Select(p => RoznicaKsef.Z(p, WagaRoznicy.Blad, WartoscRoznicy.Dzien("termin", p.Offline!.Termin, null)));
    }
}
