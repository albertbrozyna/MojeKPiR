using MojeKpir.Domain.Dokumenty;

namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Inna kwota albo waluta dokumentu niż w KSeF. Podatek porównujemy tylko w złotych i tylko, gdy wykazał go dostawca.</summary>
internal sealed class ZakupKwota : IRegulaRoznicyKsef
{
    public string Kod => "zakup_kwota";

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
            if (d.BruttoRazem != k.Brutto)
            {
                wartosci.Add(WartoscRoznicy.Kwota("brutto", d.BruttoRazem, k.Brutto));
            }

            if (d.Waluta != k.Waluta)
            {
                wartosci.Add(WartoscRoznicy.Tekst("waluta", d.Waluta, k.Waluta));
            }

            if (d is { Waluta: Faktura.WalutaKrajowa, RodzajZagraniczny: null } && k.Waluta == d.Waluta && d.VatRazem != 0m && d.VatRazem != k.Vat)
            {
                wartosci.Add(WartoscRoznicy.Kwota("vat_pln", d.VatRazem, k.Vat));
            }

            if (wartosci.Count > 0)
            {
                yield return RoznicaKsef.Z(k, d, WagaRoznicy.Blad, [.. wartosci]);
            }
        }
    }
}
