using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Dokument powiązany z fakturą z KSeF nie ma jej numeru, więc nie będzie go też w ewidencji VAT i JPK.</summary>
internal sealed class ZakupBezNumeruKsef : IRegulaRoznicyKsef
{
    public string Kod => "zakup_bez_numeru_ksef";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        return kontekst.Produkcja
            ? kontekst.Zakupy.Where(p => p.Dokument is { } d && d.NumerKsef != p.Ksef.NumerKsef)
                .Select(p => RoznicaKsef.Z(p.Ksef, p.Dokument, WagaRoznicy.Ostrzezenie, WartoscRoznicy.Tekst("numer_ksef", p.Dokument!.NumerKsef, p.Ksef.NumerKsef)) with
                {
                    Wariant = p.Dokument!.Status == StatusDokumentuZakupu.Szkic ? "szkic" : null,
                })
            : [];
    }
}
