using MojeKpir.Domain.Dokumenty;
using MojeKpir.Domain.Kpir;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Zatwierdzony dokument z KSeF, którego automatyczne księgowanie się nie udało i nikt go nie zaksięgował.</summary>
internal sealed class ZakupNiezaksiegowany : IRegulaRoznicyKsef
{
    public string Kod => "zakup_niezaksiegowany";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        foreach (var p in kontekst.Zakupy)
        {
            if (p.Dokument is not { Status: StatusDokumentuZakupu.Zatwierdzony } d || kontekst.Ksiegowania(d.Id.Value).ToList() is not { Count: > 0 } proby
                || proby.Exists(k => k.Status == StatusAutoksiegowania.WpisUtworzony) || proby.Find(k => k.Status == StatusAutoksiegowania.Odrzucony) is not { } odrzucony)
            {
                continue;
            }

            yield return RoznicaKsef.Z(p.Ksef, d, WagaRoznicy.Blad, WartoscRoznicy.Tekst("powod_ksiegowania", odrzucony.KodPowodu, null));
        }
    }
}
