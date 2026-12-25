using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Faktura z KSeF nie ma w programie dokumentu ani niczego podobnego.</summary>
internal sealed class ZakupNiezaimportowany : IRegulaRoznicyKsef
{
    public string Kod => "zakup_niezaimportowany";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Zakupy.Where(p => p is { Ksef.Status: StatusFakturyZakupuKsef.Wykryta, Kandydat: null }).Select(p => RoznicaKsef.Z(p.Ksef, null, WagaRoznicy.Blad));
    }
}
