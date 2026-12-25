using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Dokument ma innego dostawcę albo inny numer niż powiązana z nim faktura z KSeF.</summary>
internal sealed class ZakupSprzedawca : IRegulaRoznicyKsef
{
    public string Kod => "zakup_sprzedawca";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Zakupy;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        foreach (var p in kontekst.Zakupy)
        {
            if (p is not { Dokument: { } d, Ksef: var k })
            {
                continue;
            }

            List<WartoscRoznicy> wartosci = [];
            if (d.DostawcaNip != DokumentZakupu.NormalizujNip(k.SprzedawcaNip))
            {
                wartosci.Add(WartoscRoznicy.Tekst("sprzedawca_nip", d.DostawcaNip, k.SprzedawcaNip));
            }

            if (d.NumerNormalny != DokumentZakupu.NormalizujNumer(k.NumerFaktury))
            {
                wartosci.Add(WartoscRoznicy.Tekst("numer", d.NumerObcy, k.NumerFaktury));
            }

            if (wartosci.Count > 0)
            {
                yield return RoznicaKsef.Z(k, d, WagaRoznicy.Blad, [.. wartosci]);
            }
        }
    }
}
