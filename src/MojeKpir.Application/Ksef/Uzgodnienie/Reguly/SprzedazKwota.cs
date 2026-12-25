namespace MojeKpir.Application.Ksef.Uzgodnienie.Reguly;

/// <summary>Inna kwota należności, waluta albo podatek. KSeF podaje podatek zawsze w złotych.</summary>
internal sealed class SprzedazKwota : IRegulaRoznicyKsef
{
    public string Kod => "sprzedaz_kwota";

    public StronaUzgodnienia Strona => StronaUzgodnienia.Sprzedaz;

    public IEnumerable<RoznicaKsef> Sprawdz(KontekstUzgodnienia kontekst)
    {
        ArgumentNullException.ThrowIfNull(kontekst);
        foreach (var p in kontekst.Sprzedaz)
        {
            if (p is not { Faktura: { } f, Ksef: { } k })
            {
                continue;
            }

            List<WartoscRoznicy> wartosci = [];
            if (f.BruttoRazem != k.Brutto)
            {
                wartosci.Add(WartoscRoznicy.Kwota("brutto", f.BruttoRazem, k.Brutto));
            }

            if (f.Waluta != k.Waluta)
            {
                wartosci.Add(WartoscRoznicy.Tekst("waluta", f.Waluta, k.Waluta));
            }

            if (f.PodsumowaniePln?.Sum(s => s.Vat) is { } vat && vat != k.Vat)
            {
                wartosci.Add(WartoscRoznicy.Kwota("vat_pln", vat, k.Vat));
            }

            if (wartosci.Count > 0)
            {
                yield return RoznicaKsef.Z(p, WagaRoznicy.Blad, [.. wartosci]);
            }
        }
    }
}
