using MojeKpir.Domain.Ksef;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Faktura świadomie pominięta przez użytkownika — dla przypomnienia, z powodem.</summary>
internal sealed class ZakupPominiety : IRegulaRoznicyKsef
{
    public string Kod => "zakup_pominiety";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Zakupy.Where(p => p.Ksef.Status == StatusFakturyZakupuKsef.Pominieta)
            .Select(p => RoznicaKsef.Z(p.Ksef, null, WagaRoznicy.Informacja, WartoscRoznicy.Tekst("powod_pominiecia", p.Ksef.Powod, null)));
    }
}
