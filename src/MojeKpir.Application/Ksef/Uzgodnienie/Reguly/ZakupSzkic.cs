using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Dokument z KSeF jest szkicem, więc nie trafił do ksiąg ani do VAT.</summary>
internal sealed class ZakupSzkic : IRegulaRoznicyKsef
{
    public string Kod => "zakup_szkic";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Zakupy.Where(p => p.Dokument?.Status == StatusDokumentuZakupu.Szkic).Select(p => RoznicaKsef.Z(p.Ksef, p.Dokument, WagaRoznicy.Blad));
    }
}
